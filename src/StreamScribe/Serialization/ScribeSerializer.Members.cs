using StreamScribe.Stream;
using StreamScribe.Stream.Generic;
using System.Buffers;
using System.Collections;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
namespace StreamScribe.Serialization;

public static partial class ScribeSerializer
{
    private static void WriteMember(IWriteContext stream, object container, ScribeTypePlan plan, int index)
    {
        var member = plan.Members[index];
        var raw = member.GetValue(container);
        if (member.Converter != null)
        {
            member.Converter.Write(stream, raw, member.Attr!, member.Endian);
        }
        else if (member.ConverterName != null)
        {
            ScribeConverters.Resolve(member.ConverterName, member.MemberType, member.Name).Write(stream, raw, member.Attr!, member.Endian);
        }
        else
        {
            switch (member.Kind)
            {
                case ScribeMemberKind.Primitive:
                    WritePrimitiveValue(stream, raw, member.CodecType, member.IsEnum, member.Endian, member.Format, member.Name);
                    break;
                case ScribeMemberKind.String:
                    WriteStringValue(stream, (string?)raw, member, container, plan);
                    break;
                case ScribeMemberKind.Bytes:
                    WriteBytesValue(stream, (byte[]?)raw, member, container, plan);
                    break;
                case ScribeMemberKind.Array:
                case ScribeMemberKind.List:
                    if (!TryWriteBulkCollection(stream, raw, member, container, plan))
                    {
                        WriteCollection(stream, ToElementList(raw), member, container, plan);
                    }

                    break;
                case ScribeMemberKind.Nested:
                    if (raw is null)
                    {
                        throw new ScribeSerializationException(
                            $"Member '{member.Name}' is null. Nested [ScribeSerializable] members must be non-null when serializing.");
                    }

                    WritePlan(stream, raw, member.NestedPlan!);
                    break;
                default:
                    throw new ScribeSerializationException($"Member '{member.Name}' has an unknown member kind.");
            }
        }

        if (member.PadAfter > 0)
        {
            stream.WritePadding(member.PadAfter);
        }
    }

    private static object? ReadMember(
        IReadContext stream,
        ScribeMemberPlan member,
        object?[] values,
        ScribeSerializerOptions options,
        int depth)
    {
        if (member.Converter != null)
        {
            return member.Converter.Read(stream, member.Attr!, member.Endian);
        }

        if (member.ConverterName != null)
        {
            return ScribeConverters.Resolve(member.ConverterName, member.MemberType, member.Name).Read(stream, member.Attr!, member.Endian);
        }

        switch (member.Kind)
        {
            case ScribeMemberKind.Primitive:
                return ReadPrimitiveValue(stream, member.CodecType, member.IsEnum, member.MemberType, member.Endian, member.Format);
            case ScribeMemberKind.String:
                return ReadStringValue(stream, member, values, options);
            case ScribeMemberKind.Bytes:
                return ReadBytesValue(stream, member, values, options);
            case ScribeMemberKind.Array:
                return ReadArray(stream, member, values, options, depth);
            case ScribeMemberKind.List:
                return ReadList(stream, member, values, options, depth);
            case ScribeMemberKind.Nested:
                return ReadPlan(stream, member.NestedPlan!, options, depth + 1);
            default:
                throw new ScribeSerializationException($"Member '{member.Name}' has an unknown member kind.");
        }
    }

    private static int CountFromValue(object? raw, ScribeMemberPlan member)
    {
        if (raw is null)
        {
            throw new ScribeSerializationException(
                $"Member '{member.Name}' count source is null.");
        }

        var codec = member.CountFromCodecType;
        var value = member.CountFromIsEnum ? Convert.ChangeType(raw, codec) : raw;
        if (IsSignedIntegral(codec))
        {
            var signed = Convert.ToInt64(value);
            if (signed < 0 || signed > int.MaxValue)
            {
                throw new ScribeSerializationException(
                    $"Member '{member.Name}' count source value {signed} is outside the valid range [0, {int.MaxValue}].");
            }

            return (int)signed;
        }

        var unsigned = Convert.ToUInt64(value);
        if (unsigned > int.MaxValue)
        {
            throw new ScribeSerializationException(
                $"Member '{member.Name}' count source value {unsigned} exceeds the maximum of {int.MaxValue}.");
        }

        return (int)unsigned;
    }

    private static void CheckLengthLimit(int length, ScribeSerializerOptions options, string label)
    {
        if (length > options.MaxArrayLength)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' declares {length} items, which exceeds the configured maximum of {options.MaxArrayLength}. Pass a larger ScribeSerializerOptions.MaxArrayLength to accept it.");
        }
    }

    private static void CheckWriteFixedLength(int fixedLength, string label)
    {
        if (fixedLength > ScribeSerializerOptions.Default.MaxArrayLength)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' fixed size {fixedLength} exceeds the configured maximum of {ScribeSerializerOptions.Default.MaxArrayLength}.");
        }
    }

    private static List<object?> ToElementList(object? raw)
    {
        var items = new List<object?>();
        if (raw is IEnumerable enumerable)
        {
            foreach (var item in enumerable)
            {
                items.Add(item);
            }
        }

        return items;
    }

    private static void WriteCollection(
        IWriteContext stream,
        List<object?> items,
        ScribeMemberPlan member,
        object container,
        ScribeTypePlan plan)
    {
        WriteCollectionFraming(stream, items.Count, member, container, plan);

        foreach (var item in items)
        {
            WriteElement(stream, item, member);
        }
    }

    private static void WriteCollectionFraming(
        IWriteContext stream,
        int count,
        ScribeMemberPlan member,
        object container,
        ScribeTypePlan plan)
    {
        if (member.FixedLength > 0)
        {
            if (count != member.FixedLength)
            {
                throw new ScribeSerializationException(
                    $"Member '{member.Name}' expects exactly {member.FixedLength} elements but has {count}.");
            }
        }
        else if (member.CountFromIndex >= 0)
        {
            var expected = CountFromValue(plan.Members[member.CountFromIndex].GetValue(container), member);
            if (count != expected)
            {
                throw new ScribeSerializationException(
                    $"Member '{member.Name}' has {count} elements but count source '{plan.Members[member.CountFromIndex].Name}' declares {expected}.");
            }
        }
        else
        {
            WriteCountPrefix(stream, count, member.Prefix, member.Endian, member.Name);
        }
    }

    // Bulk path for concrete primitive arrays/lists (Default format): one span
    // operation for the whole run instead of a boxed List<object?> plus
    // per-element dispatch. Returns false when the member shape does not
    // qualify, leaving the general element loop to handle it.
    private static bool TryWriteBulkCollection(
        IWriteContext stream,
        object? raw,
        ScribeMemberPlan member,
        object container,
        ScribeTypePlan plan)
    {
        if (member.ElementNestedPlan is not null || member.ElementIsEnum || member.Format != ScribeFormat.Default)
        {
            return false;
        }

        switch (raw)
        {
            case int[] a: WriteCollectionFraming(stream, a.Length, member, container, plan); ScribeWire.WriteInt32Array(stream, a, member.Endian); return true;
            case List<int> l: WriteCollectionFraming(stream, l.Count, member, container, plan); ScribeWire.WriteInt32Array(stream, CollectionsMarshal.AsSpan(l), member.Endian); return true;
            case uint[] a: WriteCollectionFraming(stream, a.Length, member, container, plan); ScribeWire.WriteUInt32Array(stream, a, member.Endian); return true;
            case List<uint> l: WriteCollectionFraming(stream, l.Count, member, container, plan); ScribeWire.WriteUInt32Array(stream, CollectionsMarshal.AsSpan(l), member.Endian); return true;
            case long[] a: WriteCollectionFraming(stream, a.Length, member, container, plan); ScribeWire.WriteInt64Array(stream, a, member.Endian); return true;
            case List<long> l: WriteCollectionFraming(stream, l.Count, member, container, plan); ScribeWire.WriteInt64Array(stream, CollectionsMarshal.AsSpan(l), member.Endian); return true;
            case ulong[] a: WriteCollectionFraming(stream, a.Length, member, container, plan); ScribeWire.WriteUInt64Array(stream, a, member.Endian); return true;
            case List<ulong> l: WriteCollectionFraming(stream, l.Count, member, container, plan); ScribeWire.WriteUInt64Array(stream, CollectionsMarshal.AsSpan(l), member.Endian); return true;
            case short[] a: WriteCollectionFraming(stream, a.Length, member, container, plan); ScribeWire.WriteInt16Array(stream, a, member.Endian); return true;
            case List<short> l: WriteCollectionFraming(stream, l.Count, member, container, plan); ScribeWire.WriteInt16Array(stream, CollectionsMarshal.AsSpan(l), member.Endian); return true;
            case ushort[] a: WriteCollectionFraming(stream, a.Length, member, container, plan); ScribeWire.WriteUInt16Array(stream, a, member.Endian); return true;
            case List<ushort> l: WriteCollectionFraming(stream, l.Count, member, container, plan); ScribeWire.WriteUInt16Array(stream, CollectionsMarshal.AsSpan(l), member.Endian); return true;
            case float[] a: WriteCollectionFraming(stream, a.Length, member, container, plan); ScribeWire.WriteSingleArray(stream, a, member.Endian); return true;
            case List<float> l: WriteCollectionFraming(stream, l.Count, member, container, plan); ScribeWire.WriteSingleArray(stream, CollectionsMarshal.AsSpan(l), member.Endian); return true;
            case double[] a: WriteCollectionFraming(stream, a.Length, member, container, plan); ScribeWire.WriteDoubleArray(stream, a, member.Endian); return true;
            case List<double> l: WriteCollectionFraming(stream, l.Count, member, container, plan); ScribeWire.WriteDoubleArray(stream, CollectionsMarshal.AsSpan(l), member.Endian); return true;
            case bool[] a: WriteCollectionFraming(stream, a.Length, member, container, plan); ScribeWire.WriteBooleanArray(stream, a); return true;
            case List<bool> l: WriteCollectionFraming(stream, l.Count, member, container, plan); ScribeWire.WriteBooleanArray(stream, CollectionsMarshal.AsSpan(l)); return true;
            case sbyte[] a: WriteCollectionFraming(stream, a.Length, member, container, plan); ScribeWire.WriteSByteArray(stream, a); return true;
            case List<sbyte> l: WriteCollectionFraming(stream, l.Count, member, container, plan); ScribeWire.WriteSByteArray(stream, CollectionsMarshal.AsSpan(l)); return true;
            case byte[] a: WriteCollectionFraming(stream, a.Length, member, container, plan); ScribeWire.WriteByteElements(stream, a); return true;
            case List<byte> l: WriteCollectionFraming(stream, l.Count, member, container, plan); ScribeWire.WriteByteElements(stream, CollectionsMarshal.AsSpan(l)); return true;
            default: return false;
        }
    }

    private static void WriteElement(IWriteContext stream, object? element, ScribeMemberPlan member)
    {
        if (member.ElementNestedPlan != null)
        {
            if (element is null)
            {
                throw new ScribeSerializationException(
                    $"Member '{member.Name}' contains a null element. Nested elements must be non-null when serializing.");
            }

            WritePlan(stream, element, member.ElementNestedPlan);
            return;
        }

        if (member.ElementType == typeof(string))
        {
            WriteStringElement(stream, (string?)element, member);
            return;
        }

        WritePrimitiveValue(stream, element, member.ElementCodecType, member.ElementIsEnum, member.Endian, member.Format, member.Name);
    }

    private static int ResolveElementCount(
        IReadContext stream,
        ScribeMemberPlan member,
        object?[] values,
        ScribeSerializerOptions options)
    {
        if (member.FixedLength > 0)
        {
            return member.FixedLength;
        }

        if (member.CountFromIndex >= 0)
        {
            var count = CountFromValue(values[member.CountFromIndex], member);
            CheckLengthLimit(count, options, member.Name);
            return count;
        }

        return ReadCountPrefix(stream, member.Prefix, member.Endian, options, member.Name);
    }

    // Bulk read paths for concrete primitive element types (Default format):
    // one span decode for the whole run instead of boxed List<object?> items.
    private static bool TryReadBulkArray(IReadContext stream, ScribeMemberPlan member, int count, out object? result)
    {
        result = null;
        if (member.ElementNestedPlan is not null || member.ElementIsEnum || member.Format != ScribeFormat.Default)
        {
            return false;
        }

        switch (Type.GetTypeCode(member.ElementType))
        {
            case TypeCode.Int32: result = ScribeWire.ReadInt32Array(stream, count, member.Endian); return true;
            case TypeCode.UInt32: result = ScribeWire.ReadUInt32Array(stream, count, member.Endian); return true;
            case TypeCode.Int64: result = ScribeWire.ReadInt64Array(stream, count, member.Endian); return true;
            case TypeCode.UInt64: result = ScribeWire.ReadUInt64Array(stream, count, member.Endian); return true;
            case TypeCode.Int16: result = ScribeWire.ReadInt16Array(stream, count, member.Endian); return true;
            case TypeCode.UInt16: result = ScribeWire.ReadUInt16Array(stream, count, member.Endian); return true;
            case TypeCode.Single: result = ScribeWire.ReadSingleArray(stream, count, member.Endian); return true;
            case TypeCode.Double: result = ScribeWire.ReadDoubleArray(stream, count, member.Endian); return true;
            case TypeCode.Boolean: result = ScribeWire.ReadBooleanArray(stream, count); return true;
            case TypeCode.SByte: result = ScribeWire.ReadSByteArray(stream, count); return true;
            case TypeCode.Byte: result = ScribeWire.ReadByteElements(stream, count); return true;
            default: return false;
        }
    }

    private static bool TryReadBulkList(IReadContext stream, ScribeMemberPlan member, int count, out object? result)
    {
        result = null;
        if (member.ElementNestedPlan is not null || member.ElementIsEnum || member.Format != ScribeFormat.Default)
        {
            return false;
        }

        switch (Type.GetTypeCode(member.ElementType))
        {
            case TypeCode.Int32 when member.MemberType == typeof(List<int>): result = new List<int>(ScribeWire.ReadInt32Array(stream, count, member.Endian)); return true;
            case TypeCode.UInt32 when member.MemberType == typeof(List<uint>): result = new List<uint>(ScribeWire.ReadUInt32Array(stream, count, member.Endian)); return true;
            case TypeCode.Int64 when member.MemberType == typeof(List<long>): result = new List<long>(ScribeWire.ReadInt64Array(stream, count, member.Endian)); return true;
            case TypeCode.UInt64 when member.MemberType == typeof(List<ulong>): result = new List<ulong>(ScribeWire.ReadUInt64Array(stream, count, member.Endian)); return true;
            case TypeCode.Int16 when member.MemberType == typeof(List<short>): result = new List<short>(ScribeWire.ReadInt16Array(stream, count, member.Endian)); return true;
            case TypeCode.UInt16 when member.MemberType == typeof(List<ushort>): result = new List<ushort>(ScribeWire.ReadUInt16Array(stream, count, member.Endian)); return true;
            case TypeCode.Single when member.MemberType == typeof(List<float>): result = new List<float>(ScribeWire.ReadSingleArray(stream, count, member.Endian)); return true;
            case TypeCode.Double when member.MemberType == typeof(List<double>): result = new List<double>(ScribeWire.ReadDoubleArray(stream, count, member.Endian)); return true;
            case TypeCode.Boolean when member.MemberType == typeof(List<bool>): result = new List<bool>(ScribeWire.ReadBooleanArray(stream, count)); return true;
            case TypeCode.SByte when member.MemberType == typeof(List<sbyte>): result = new List<sbyte>(ScribeWire.ReadSByteArray(stream, count)); return true;
            case TypeCode.Byte when member.MemberType == typeof(List<byte>): result = new List<byte>(ScribeWire.ReadByteElements(stream, count)); return true;
            default: return false;
        }
    }

    private static object? ReadArray(
        IReadContext stream,
        ScribeMemberPlan member,
        object?[] values,
        ScribeSerializerOptions options,
        int depth)
    {
        var count = ResolveElementCount(stream, member, values, options);
        EnterDepth(options, depth + 1, member.Name);
        if (TryReadBulkArray(stream, member, count, out var bulkArray))
        {
            return bulkArray;
        }

        var items = new List<object?>();
        for (var i = 0; i < count; i++)
        {
            items.Add(ReadElement(stream, member, options, depth + 1));
        }

        var result = Array.CreateInstance(member.ElementType, items.Count);
        for (var i = 0; i < items.Count; i++)
        {
            result.SetValue(items[i], i);
        }

        return result;
    }

    private static object? ReadList(
        IReadContext stream,
        ScribeMemberPlan member,
        object?[] values,
        ScribeSerializerOptions options,
        int depth)
    {
        var count = ResolveElementCount(stream, member, values, options);
        EnterDepth(options, depth + 1, member.Name);
        if (TryReadBulkList(stream, member, count, out var bulkList))
        {
            return bulkList;
        }

        IList list;
        try
        {
            list = (IList)Activator.CreateInstance(member.MemberType)!;
        }
        catch (Exception ex)
        {
            throw new ScribeSerializationException(
                $"Member '{member.Name}' type '{member.MemberType.FullName}' needs a parameterless constructor for deserialization.", ex);
        }

        for (var i = 0; i < count; i++)
        {
            list.Add(ReadElement(stream, member, options, depth + 1));
        }

        return list;
    }

    private static object? ReadElement(
        IReadContext stream,
        ScribeMemberPlan member,
        ScribeSerializerOptions options,
        int depth)
    {
        if (member.ElementNestedPlan != null)
        {
            return ReadPlan(stream, member.ElementNestedPlan, options, depth + 1);
        }

        if (member.ElementType == typeof(string))
        {
            return ReadStringElement(stream, member, options);
        }

        return ReadPrimitiveValue(stream, member.ElementCodecType, member.ElementIsEnum, member.ElementType, member.Endian, member.Format);
    }
}
