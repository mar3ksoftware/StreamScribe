using StreamScribe.Stream;
using StreamScribe.Stream.Generic;

using System.Buffers;
using System.Collections;
using System.Collections.Concurrent;
using System.Text;

namespace StreamScribe.Serialization;

/// <summary>
/// Attribute-driven binary serialization over StreamScribe streams.
/// </summary>
/// <remarks>
/// <para>
/// Annotate a class or struct with <see cref="ScribeSerializableAttribute"/> and its
/// fields or properties with <see cref="ScribeFieldAttribute"/>, then serialize
/// without touching a stream by hand:
/// </para>
/// <para>
/// Members serialize in ascending <see cref="ScribeFieldAttribute.Order"/> order.
/// Members sharing one <see cref="ScribeFieldAttribute.Order"/> value with
/// <see cref="ScribeFieldAttribute.BitWidth"/> set are packed into a single
/// 8/16/32/64-bit storage unit (see <see cref="ScribeFieldAttribute.BitOffset"/>).
/// Type plans are built once via reflection and cached; this class is thread-safe.
/// </para>
/// <para>
/// Model problems (missing attributes, duplicate orders, unsupported types, null
/// nested objects, fixed-size mismatches) throw
/// <see cref="ScribeSerializationException"/>. Truncated input still throws
/// <see cref="EndOfStreamException"/> and malformed variable-length data throws
/// <see cref="FormatException"/>, matching the underlying streams.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// byte[] bytes = ScribeSerializer.Serialize(state);
/// var copy = ScribeSerializer.Deserialize&lt;PlayerState&gt;(bytes);
/// </code>
/// </example>
public static class ScribeSerializer
{
    private static readonly ConcurrentDictionary<Type, ScribeTypePlan> PlanCache = new();

    /// <summary>Appends ordered wire bytes to a caller-owned buffer writer.</summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="value">The value to serialize. Must not be <c>null</c>.</param>
    /// <param name="destination">The buffer writer to append to.</param>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the model is invalid, or the value cannot be encoded.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is <c>null</c>.</exception>
    /// <remarks>Serialization is staged before the writer is modified; this API is not zero-copy.</remarks>
    public static void SerializeTo<T>(T value, IBufferWriter<byte> destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        destination.Write(Serialize(value).AsSpan());
    }

    /// <summary>
    /// Serializes a <c>[ScribeSerializable]</c> value into the given stream.
    /// </summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="value">The value to serialize. Must not be <c>null</c>.</param>
    /// <param name="stream">The stream to write to.</param>
    /// <exception cref="ScribeSerializationException">
    /// The type is not annotated, the model is invalid, or the value cannot be encoded.
    /// </exception>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <c>null</c>.</exception>
    public static void Serialize<T>(T value, IWriteContext stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (value is null)
        {
            throw new ScribeSerializationException($"Cannot serialize null '{typeof(T).FullName}'.");
        }

        WritePlan(stream, value, GetPlan(typeof(T)));
    }

    /// <summary>
    /// Deserializes a <c>[ScribeSerializable]</c> value from the given stream using
    /// the default limits (see <see cref="ScribeSerializerOptions.Default"/>).
    /// </summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="stream">The stream to read from.</param>
    /// <returns>The deserialized value.</returns>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the model is invalid, or a safety limit is exceeded.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <c>null</c>.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the value is complete.</exception>
    /// <exception cref="FormatException">Variable-length data on the stream is malformed.</exception>
    public static T Deserialize<T>(IReadContext stream)
    {
        return Deserialize<T>(stream, null);
    }

    /// <summary>
    /// Deserializes a <c>[ScribeSerializable]</c> value from the given stream.
    /// </summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="options">Safety limits, or <c>null</c> for <see cref="ScribeSerializerOptions.Default"/>.</param>
    /// <returns>The deserialized value.</returns>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the model is invalid, or a safety limit is exceeded.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <c>null</c>.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the value is complete.</exception>
    /// <exception cref="FormatException">Variable-length data on the stream is malformed.</exception>
    public static T Deserialize<T>(IReadContext stream, ScribeSerializerOptions? options)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return (T)ReadPlan(stream, GetPlan(typeof(T)), options ?? ScribeSerializerOptions.Default, 0);
    }

    /// <summary>
    /// Serializes a <c>[ScribeSerializable]</c> value to a freshly allocated byte array.
    /// </summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="value">The value to serialize. Must not be <c>null</c>.</param>
    /// <returns>The encoded bytes.</returns>
    /// <exception cref="ScribeSerializationException">
    /// The type is not annotated, the model is invalid, or the value cannot be encoded.
    /// </exception>
    public static byte[] Serialize<T>(T value)
    {
        using var stream = StreamBuilder.CreateMutable();
        Serialize(value, stream);
        return stream.ToArraySafe();
    }

    /// <summary>
    /// Deserializes a <c>[ScribeSerializable]</c> value from a byte array using the
    /// default limits (see <see cref="ScribeSerializerOptions.Default"/>).
    /// </summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="data">The encoded bytes.</param>
    /// <returns>The deserialized value.</returns>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the model is invalid, or a safety limit is exceeded.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is <c>null</c>.</exception>
    /// <exception cref="EndOfStreamException">The data ends before the value is complete.</exception>
    /// <exception cref="FormatException">Variable-length data is malformed.</exception>
    public static T Deserialize<T>(byte[] data)
    {
        return Deserialize<T>(data, null);
    }

    /// <summary>
    /// Deserializes a <c>[ScribeSerializable]</c> value from a byte array.
    /// </summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="data">The encoded bytes.</param>
    /// <param name="options">Safety limits, or <c>null</c> for <see cref="ScribeSerializerOptions.Default"/>.</param>
    /// <returns>The deserialized value.</returns>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the model is invalid, or a safety limit is exceeded.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is <c>null</c>.</exception>
    /// <exception cref="EndOfStreamException">The data ends before the value is complete.</exception>
    /// <exception cref="FormatException">Variable-length data is malformed.</exception>
    public static T Deserialize<T>(byte[] data, ScribeSerializerOptions? options)
    {
        ArgumentNullException.ThrowIfNull(data);
        using var stream = StreamBuilder.CreateImmutable(data);
        return Deserialize<T>(stream, options);
    }

    /// <summary>
    /// Deserializes a <c>[ScribeSerializable]</c> value from read-only memory using the
    /// default limits (see <see cref="ScribeSerializerOptions.Default"/>).
    /// </summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="data">The encoded bytes.</param>
    /// <returns>The deserialized value.</returns>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the model is invalid, or a safety limit is exceeded.</exception>
    /// <exception cref="EndOfStreamException">The data ends before the value is complete.</exception>
    /// <exception cref="FormatException">Variable-length data is malformed.</exception>
    public static T Deserialize<T>(ReadOnlyMemory<byte> data)
    {
        return Deserialize<T>(data, null);
    }

    /// <summary>
    /// Deserializes a <c>[ScribeSerializable]</c> value from read-only memory.
    /// </summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="data">The encoded bytes.</param>
    /// <param name="options">Safety limits, or <c>null</c> for <see cref="ScribeSerializerOptions.Default"/>.</param>
    /// <returns>The deserialized value.</returns>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the model is invalid, or a safety limit is exceeded.</exception>
    /// <exception cref="EndOfStreamException">The data ends before the value is complete.</exception>
    /// <exception cref="FormatException">Variable-length data is malformed.</exception>
    public static T Deserialize<T>(ReadOnlyMemory<byte> data, ScribeSerializerOptions? options)
    {
        using var stream = StreamBuilder.CreateImmutable(data);
        return Deserialize<T>(stream, options);
    }

    /// <summary>
    /// Clears the cached type plans. Intended for tests; production code never needs this.
    /// </summary>
    public static void ClearCache()
    {
        PlanCache.Clear();
    }

    /// <summary>
    /// Gets (building and caching on first use) the serialization plan for a type.
    /// </summary>
    /// <param name="type">The annotated type.</param>
    /// <returns>The cached plan.</returns>
    /// <exception cref="ScribeSerializationException">The type is not usable for serialization.</exception>
    internal static ScribeTypePlan GetPlan(Type type)
    {
        return PlanCache.GetOrAdd(type, static t => ScribeTypePlan.Build(t, new HashSet<Type>()));
    }

    private static void WritePlan(IWriteContext stream, object value, ScribeTypePlan plan)
    {
        if (plan.IsUnion)
        {
            WriteUnion(stream, value, plan);
            return;
        }

        for (var i = 0; i < plan.Members.Length; i++)
        {
            var member = plan.Members[i];
            if (member.IsBitField)
            {
                var group = plan.BitGroups[member.Order];
                WriteBitGroup(stream, value, group);
                while (i + 1 < plan.Members.Length && plan.Members[i + 1].Order == member.Order)
                {
                    i++;
                }
            }
            else if (IsEnabled(value, plan, i))
            {
                WriteMember(stream, value, plan, i);
            }
        }
    }

    private static void WriteUnion(IWriteContext stream, object value, ScribeTypePlan plan)
    {
        // Exact runtime-type match: subclasses of a case are not silently folded
        // into their parent case. Serialize through the case type for those.
        var runtime = value.GetType();
        foreach (var c in plan.UnionCases)
        {
            if (c.CaseType == runtime)
            {
                stream.WriteVarUInt32((uint)c.Tag);
                WritePlan(stream, value, c.CasePlan);
                return;
            }
        }

        throw new ScribeSerializationException(
            $"Cannot serialize '{runtime.FullName}' as union '{plan.Type.FullName}': no [ScribeUnionCase] matches this runtime type. Serialize the exact case type.");
    }

    private static bool IsEnabled(object container, ScribeTypePlan plan, int index)
    {
        var member = plan.Members[index];
        if (member.WhenSourceIndex < 0)
        {
            return true;
        }

        return member.EvaluateWhen(plan.Members[member.WhenSourceIndex].GetValue(container));
    }

    private static object ReadPlan(IReadContext stream, ScribeTypePlan plan, ScribeSerializerOptions options, int depth)
    {
        EnterDepth(options, depth, plan.Type.FullName ?? plan.Type.Name);
        if (plan.IsUnion)
        {
            return ReadUnion(stream, plan, options, depth);
        }

        var instance = CreateInstance(plan.Type);
        var values = new object?[plan.Members.Length];
        for (var i = 0; i < plan.Members.Length; i++)
        {
            var member = plan.Members[i];
            if (member.IsBitField)
            {
                var group = plan.BitGroups[member.Order];
                ReadBitGroup(stream, instance, values, i, group);
                while (i + 1 < plan.Members.Length && plan.Members[i + 1].Order == member.Order)
                {
                    i++;
                }
            }
            else
            {
                if (member.IsOptional && IsAtEnd(stream))
                {
                    break;
                }

                if (member.WhenSourceIndex >= 0 && !member.EvaluateWhen(values[member.WhenSourceIndex]))
                {
                    // Absent conditional members read as the CLR default, even when
                    // a property initializer ran during construction (mirrors the
                    // `default!` branch the source generator emits).
                    member.SetValue(ref instance, member.MemberType.IsValueType ? Activator.CreateInstance(member.MemberType) : null);
                    continue;
                }

                var value = ReadMember(stream, member, values, options, depth);
                values[i] = value;
                member.SetValue(ref instance, value);
                if (member.PadAfter > 0)
                {
                    stream.SkipBytes(member.PadAfter);
                }
            }
        }

        return instance;
    }

    private static object ReadUnion(IReadContext stream, ScribeTypePlan plan, ScribeSerializerOptions options, int depth)
    {
        var tag = (int)stream.ReadVarUInt32();
        foreach (var c in plan.UnionCases)
        {
            if (c.Tag == tag)
            {
                return ReadPlan(stream, c.CasePlan, options, depth + 1);
            }
        }

        throw new ScribeSerializationException(
            $"Unknown union tag {tag} for '{plan.Type.FullName}'. The peer speaks a newer protocol version; update this end.");
    }

    private static object CreateInstance(Type type)
    {
        if (type.IsValueType)
        {
            return Activator.CreateInstance(type)!;
        }

        try
        {
            return Activator.CreateInstance(type, nonPublic: true)!;
        }
        catch (Exception ex)
        {
            throw new ScribeSerializationException(
                $"Type '{type.FullName}' needs a parameterless constructor (it may be private) for deserialization.", ex);
        }
    }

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
                    WriteCollection(stream, ToElementList(raw), member, container, plan);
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
        if (member.FixedLength > 0)
        {
            if (items.Count != member.FixedLength)
            {
                throw new ScribeSerializationException(
                    $"Member '{member.Name}' expects exactly {member.FixedLength} elements but has {items.Count}.");
            }
        }
        else if (member.CountFromIndex >= 0)
        {
            var expected = CountFromValue(plan.Members[member.CountFromIndex].GetValue(container), member);
            if (items.Count != expected)
            {
                throw new ScribeSerializationException(
                    $"Member '{member.Name}' has {items.Count} elements but count source '{plan.Members[member.CountFromIndex].Name}' declares {expected}.");
            }
        }
        else
        {
            WriteCountPrefix(stream, items.Count, member.Prefix, member.Endian, member.Name);
        }

        foreach (var item in items)
        {
            WriteElement(stream, item, member);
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

    private static object? ReadArray(
        IReadContext stream,
        ScribeMemberPlan member,
        object?[] values,
        ScribeSerializerOptions options,
        int depth)
    {
        var count = ResolveElementCount(stream, member, values, options);
        EnterDepth(options, depth + 1, member.Name);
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

    private static void WriteBitGroup(IWriteContext stream, object container, ScribeBitGroupPlan group)
    {
        var packed = 0UL;
        foreach (var member in group.Members)
        {
            packed |= EncodeBitField(member.GetValue(container), member) << member.BitOffset;
        }

        WriteBitUnit(stream, packed, group.StorageBits, group.Endian);
    }

    private static void ReadBitGroup(
        IReadContext stream,
        object instance,
        object?[] values,
        int startIndex,
        ScribeBitGroupPlan group)
    {
        var packed = ReadBitUnit(stream, group.StorageBits, group.Endian);
        for (var k = 0; k < group.Members.Length; k++)
        {
            var value = DecodeBitField(packed, group.Members[k]);
            values[startIndex + k] = value;
            group.Members[k].SetValue(ref instance, value);
        }
    }

    private static bool IsAtEnd(IReadContext stream)
    {
        return stream is IStreamContext context && context.Remaining == 0;
    }

    private static void EnterDepth(ScribeSerializerOptions options, int depth, string label)
    {
        if (depth > options.MaxDepth)
        {
            throw new ScribeSerializationException(
                $"Maximum deserialization depth {options.MaxDepth} exceeded at '{label}'. The data is nested deeper than allowed.");
        }
    }

    private static ulong EncodeBitField(object? raw, ScribeMemberPlan member)
    {
        if (raw is null)
        {
            throw new ScribeSerializationException($"Member '{member.Name}' is null.");
        }

        if (member.IsEnum)
        {
            raw = Convert.ChangeType(raw, member.CodecType);
        }

        var mask = BitPack.MaskUInt64(member.BitWidth);

        if (member.CodecType == typeof(bool))
        {
            return (bool)raw ? 1UL : 0UL;
        }

        if (IsSignedIntegral(member.CodecType))
        {
            var value = Convert.ToInt64(raw);
            if (member.BitWidth < 64)
            {
                var min = -(1L << (member.BitWidth - 1));
                var max = (1L << (member.BitWidth - 1)) - 1;
                if (value < min || value > max)
                {
                    throw new ScribeSerializationException(
                        $"Member '{member.Name}' value {value} does not fit in the signed {member.BitWidth}-bit field range [{min}, {max}].");
                }
            }

            return ((ulong)value) & mask;
        }
        else
        {
            var value = Convert.ToUInt64(raw);
            if ((value & ~mask) != 0)
            {
                throw new ScribeSerializationException(
                    $"Member '{member.Name}' value {value} does not fit in the {member.BitWidth}-bit field.");
            }

            return value;
        }
    }

    private static object? DecodeBitField(ulong packed, ScribeMemberPlan member)
    {
        var mask = BitPack.MaskUInt64(member.BitWidth);
        var field = (packed >> member.BitOffset) & mask;

        if (member.CodecType == typeof(bool))
        {
            return field != 0;
        }

        if (IsSignedIntegral(member.CodecType))
        {
            long value;
            if (member.BitWidth < 64 && (field & ((ulong)1 << (member.BitWidth - 1))) != 0)
            {
                value = (long)(field | ~mask);
            }
            else
            {
                value = (long)field;
            }

            if (member.IsEnum)
            {
                return EnumFromSigned(member.MemberType, member.CodecType, value);
            }

            return Convert.ChangeType(value, member.MemberType);
        }
        else
        {
            if (member.IsEnum)
            {
                return EnumFromUnsigned(member.MemberType, member.CodecType, field);
            }

            return Convert.ChangeType(field, member.MemberType);
        }
    }

    private static bool IsSignedIntegral(Type codecType)
    {
        return codecType == typeof(sbyte) || codecType == typeof(short) ||
               codecType == typeof(int) || codecType == typeof(long);
    }

    private static object EnumFromSigned(Type enumType, Type codecType, long value)
    {
        return Type.GetTypeCode(codecType) switch
        {
            TypeCode.SByte => Enum.ToObject(enumType, (sbyte)value),
            TypeCode.Int16 => Enum.ToObject(enumType, (short)value),
            TypeCode.Int32 => Enum.ToObject(enumType, (int)value),
            TypeCode.Int64 => Enum.ToObject(enumType, value),
            _ => throw new ScribeSerializationException($"Unsupported enum underlying type '{codecType.FullName}'."),
        };
    }

    private static object EnumFromUnsigned(Type enumType, Type codecType, ulong value)
    {
        return Type.GetTypeCode(codecType) switch
        {
            TypeCode.Byte => Enum.ToObject(enumType, (byte)value),
            TypeCode.UInt16 => Enum.ToObject(enumType, (ushort)value),
            TypeCode.UInt32 => Enum.ToObject(enumType, (uint)value),
            TypeCode.UInt64 => Enum.ToObject(enumType, value),
            _ => throw new ScribeSerializationException($"Unsupported enum underlying type '{codecType.FullName}'."),
        };
    }

    private static ulong ReadBitUnit(IReadContext stream, int storageBits, Endian endian)
    {
        return storageBits switch
        {
            8 => stream.ReadUInt8(),
            16 => stream.ReadUInt16(endian),
            32 => stream.ReadUInt32(endian),
            64 => stream.ReadUInt64(endian),
            _ => throw new ScribeSerializationException($"Unknown bit storage size {storageBits}."),
        };
    }

    private static void WriteBitUnit(IWriteContext stream, ulong value, int storageBits, Endian endian)
    {
        switch (storageBits)
        {
            case 8:
                stream.WriteUInt8((byte)value);
                break;
            case 16:
                stream.WriteUInt16((ushort)value, endian);
                break;
            case 32:
                stream.WriteUInt32((uint)value, endian);
                break;
            case 64:
                stream.WriteUInt64(value, endian);
                break;
            default:
                throw new ScribeSerializationException($"Unknown bit storage size {storageBits}.");
        }
    }

    private static void WritePrimitiveValue(
        IWriteContext stream,
        object? raw,
        Type codecType,
        bool isEnum,
        Endian endian,
        ScribeFormat format,
        string label)
    {
        if (raw is null)
        {
            throw new ScribeSerializationException($"Member '{label}' is null.");
        }

        if (isEnum)
        {
            raw = Convert.ChangeType(raw, codecType);
        }

        if (codecType == typeof(Half))
        {
            RequireDefaultFormat(format, label, codecType);
            stream.WriteHalf((Half)raw, endian);
            return;
        }

        if (codecType == typeof(Guid))
        {
            RequireDefaultFormat(format, label, codecType);
            stream.WriteGuid((Guid)raw);
            return;
        }

        if (codecType == typeof(DateTime))
        {
            RequireDefaultFormat(format, label, codecType);
            stream.WriteDateTimeUtc((DateTime)raw, endian);
            return;
        }

        if (codecType == typeof(TimeSpan))
        {
            RequireDefaultFormat(format, label, codecType);
            stream.WriteInt64(((TimeSpan)raw).Ticks, endian);
            return;
        }

        if (codecType == typeof(DateTimeOffset))
        {
            RequireDefaultFormat(format, label, codecType);
            var offset = (DateTimeOffset)raw;
            var minutes = (int)(offset.Offset.Ticks / TimeSpan.TicksPerMinute);
            stream.WriteInt64(offset.UtcTicks, endian);
            stream.WriteInt16((short)minutes, endian);
            return;
        }

        if (codecType == typeof(decimal))
        {
            RequireDefaultFormat(format, label, codecType);
            foreach (var bits in decimal.GetBits((decimal)raw))
            {
                stream.WriteInt32(bits, endian);
            }

            return;
        }

        switch (Type.GetTypeCode(codecType))
        {
            case TypeCode.Byte:
                RequireDefaultFormat(format, label, codecType);
                stream.WriteUInt8((byte)raw);
                break;
            case TypeCode.SByte:
                RequireDefaultFormat(format, label, codecType);
                stream.WriteInt8((sbyte)raw);
                break;
            case TypeCode.Boolean:
                RequireDefaultFormat(format, label, codecType);
                stream.WriteBoolean((bool)raw);
                break;
            case TypeCode.Char:
                RequireDefaultFormat(format, label, codecType);
                stream.WriteUInt16((ushort)(char)raw, endian);
                break;
            case TypeCode.Int16:
                RequireDefaultFormat(format, label, codecType);
                stream.WriteInt16((short)raw, endian);
                break;
            case TypeCode.UInt16:
                RequireDefaultFormat(format, label, codecType);
                stream.WriteUInt16((ushort)raw, endian);
                break;
            case TypeCode.Int32:
                WriteInt32Value(stream, (int)raw, endian, format, label);
                break;
            case TypeCode.UInt32:
                WriteUInt32Value(stream, (uint)raw, endian, format, label);
                break;
            case TypeCode.Int64:
                WriteInt64Value(stream, (long)raw, endian, format, label);
                break;
            case TypeCode.UInt64:
                WriteUInt64Value(stream, (ulong)raw, endian, format, label);
                break;
            case TypeCode.Single:
                RequireDefaultFormat(format, label, codecType);
                stream.WriteSingle((float)raw, endian);
                break;
            case TypeCode.Double:
                RequireDefaultFormat(format, label, codecType);
                stream.WriteDouble((double)raw, endian);
                break;
            default:
                throw new ScribeSerializationException($"Member '{label}' has unsupported type '{codecType.FullName}'.");
        }
    }

    internal static object? ReadPrimitiveValue(
        IReadContext stream,
        Type codecType,
        bool isEnum,
        Type enumType,
        Endian endian,
        ScribeFormat format)
    {
        if (codecType == typeof(Half))
        {
            return stream.ReadHalf(endian);
        }

        if (codecType == typeof(Guid))
        {
            return stream.ReadGuid();
        }

        if (codecType == typeof(DateTime))
        {
            return stream.ReadDateTimeUtc(endian);
        }

        if (codecType == typeof(TimeSpan))
        {
            return new TimeSpan(stream.ReadInt64(endian));
        }

        if (codecType == typeof(DateTimeOffset))
        {
            return ReadDateTimeOffset(stream, endian);
        }

        if (codecType == typeof(decimal))
        {
            return ReadDecimal(stream, endian);
        }

        object? value = Type.GetTypeCode(codecType) switch
        {
            TypeCode.Byte => stream.ReadUInt8(),
            TypeCode.SByte => stream.ReadInt8(),
            TypeCode.Boolean => stream.ReadBoolean(),
            TypeCode.Char => (char)stream.ReadUInt16(endian),
            TypeCode.Int16 => stream.ReadInt16(endian),
            TypeCode.UInt16 => stream.ReadUInt16(endian),
            TypeCode.Int32 => ReadInt32Value(stream, endian, format),
            TypeCode.UInt32 => ReadUInt32Value(stream, endian, format),
            TypeCode.Int64 => ReadInt64Value(stream, endian, format),
            TypeCode.UInt64 => ReadUInt64Value(stream, endian, format),
            TypeCode.Single => stream.ReadSingle(endian),
            TypeCode.Double => stream.ReadDouble(endian),
            _ => throw new ScribeSerializationException($"Unsupported type '{codecType.FullName}'."),
        };

        if (!isEnum)
        {
            return value;
        }

        // Enum.ToObject has one overload per underlying type, so dispatch explicitly.
        return Type.GetTypeCode(codecType) switch
        {
            TypeCode.Byte => Enum.ToObject(enumType, (byte)value),
            TypeCode.SByte => Enum.ToObject(enumType, (sbyte)value),
            TypeCode.Int16 => Enum.ToObject(enumType, (short)value),
            TypeCode.UInt16 => Enum.ToObject(enumType, (ushort)value),
            TypeCode.Int32 => Enum.ToObject(enumType, (int)value),
            TypeCode.UInt32 => Enum.ToObject(enumType, (uint)value),
            TypeCode.Int64 => Enum.ToObject(enumType, (long)value),
            TypeCode.UInt64 => Enum.ToObject(enumType, (ulong)value),
            _ => throw new ScribeSerializationException($"Unsupported enum underlying type '{codecType.FullName}'."),
        };
    }

    private static DateTimeOffset ReadDateTimeOffset(IReadContext stream, Endian endian)
    {
        var utcTicks = stream.ReadInt64(endian);
        var minutes = stream.ReadInt16(endian);
        try
        {
            var offset = TimeSpan.FromMinutes(minutes);
            return new DateTimeOffset(utcTicks + offset.Ticks, offset);
        }
        catch (ArgumentOutOfRangeException ex)
        {
            throw new ScribeSerializationException("DateTimeOffset data is out of range.", ex);
        }
    }

    private static decimal ReadDecimal(IReadContext stream, Endian endian)
    {
        var bits = new int[4];
        for (var i = 0; i < bits.Length; i++)
        {
            bits[i] = stream.ReadInt32(endian);
        }

        try
        {
            return new decimal(bits);
        }
        catch (ArgumentException ex)
        {
            throw new ScribeSerializationException("Decimal data is malformed.", ex);
        }
    }

    private static void RequireDefaultFormat(ScribeFormat format, string label, Type codecType)
    {
        if (format != ScribeFormat.Default)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' uses Format.{format}, which is not valid for '{codecType.Name}'.");
        }
    }

    private static void CheckRange(long value, long min, long max, string label)
    {
        if (value < min || value > max)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' value {value} is outside the valid range [{min}, {max}].");
        }
    }

    private static void WriteInt32Value(IWriteContext stream, int value, Endian endian, ScribeFormat format, string label)
    {
        switch (format)
        {
            case ScribeFormat.Default:
                stream.WriteInt32(value, endian);
                break;
            case ScribeFormat.Int24:
                CheckRange(value, -0x800000, 0x7FFFFF, label);
                stream.WriteInt24(value, endian);
                break;
            case ScribeFormat.UInt24:
                CheckRange(value, 0, 0xFFFFFF, label);
                stream.WriteUInt24((uint)value, endian);
                break;
            case ScribeFormat.Int48:
                stream.WriteInt48(value, endian);
                break;
            case ScribeFormat.UInt48:
                CheckRange(value, 0, 0xFFFFFFFFFFFFL, label);
                stream.WriteUInt48((ulong)value, endian);
                break;
            case ScribeFormat.VarInt32:
                stream.WriteVarInt32(value);
                break;
            case ScribeFormat.VarUInt32:
                CheckRange(value, 0, int.MaxValue, label);
                stream.WriteVarUInt32((uint)value);
                break;
            case ScribeFormat.SevenBit:
                stream.Write7BitEncodedInt(value);
                break;
            default:
                throw new ScribeSerializationException($"Member '{label}' uses unknown Format.{format}.");
        }
    }

    private static void WriteUInt32Value(IWriteContext stream, uint value, Endian endian, ScribeFormat format, string label)
    {
        switch (format)
        {
            case ScribeFormat.Default:
                stream.WriteUInt32(value, endian);
                break;
            case ScribeFormat.UInt24:
                CheckRange(value, 0, 0xFFFFFF, label);
                stream.WriteUInt24(value, endian);
                break;
            case ScribeFormat.UInt48:
                stream.WriteUInt48(value, endian);
                break;
            case ScribeFormat.Int48:
                stream.WriteInt48(value, endian);
                break;
            case ScribeFormat.VarUInt32:
                stream.WriteVarUInt32(value);
                break;
            default:
                throw new ScribeSerializationException($"Member '{label}' uses Format.{format}, which is not valid for 'UInt32'.");
        }
    }

    private static void WriteInt64Value(IWriteContext stream, long value, Endian endian, ScribeFormat format, string label)
    {
        switch (format)
        {
            case ScribeFormat.Default:
                stream.WriteInt64(value, endian);
                break;
            case ScribeFormat.Int48:
                CheckRange(value, -0x800000000000L, 0x7FFFFFFFFFFFL, label);
                stream.WriteInt48(value, endian);
                break;
            case ScribeFormat.UInt48:
                CheckRange(value, 0, 0xFFFFFFFFFFFFL, label);
                stream.WriteUInt48((ulong)value, endian);
                break;
            default:
                throw new ScribeSerializationException($"Member '{label}' uses Format.{format}, which is not valid for 'Int64'.");
        }
    }

    private static void WriteUInt64Value(IWriteContext stream, ulong value, Endian endian, ScribeFormat format, string label)
    {
        switch (format)
        {
            case ScribeFormat.Default:
                stream.WriteUInt64(value, endian);
                break;
            case ScribeFormat.UInt48:
                if (value > 0xFFFFFFFFFFFFUL)
                {
                    throw new ScribeSerializationException(
                        $"Member '{label}' value {value} is outside the valid range [0, {0xFFFFFFFFFFFFUL}].");
                }

                stream.WriteUInt48(value, endian);
                break;
            default:
                throw new ScribeSerializationException($"Member '{label}' uses Format.{format}, which is not valid for 'UInt64'.");
        }
    }

    private static int ReadInt32Value(IReadContext stream, Endian endian, ScribeFormat format)
    {
        return format switch
        {
            ScribeFormat.Default => stream.ReadInt32(endian),
            ScribeFormat.Int24 => stream.ReadInt24(endian),
            ScribeFormat.UInt24 => (int)stream.ReadUInt24(endian),
            ScribeFormat.Int48 => (int)stream.ReadInt48(endian),
            ScribeFormat.UInt48 => (int)stream.ReadUInt48(endian),
            ScribeFormat.VarInt32 => stream.ReadVarInt32(),
            ScribeFormat.VarUInt32 => (int)stream.ReadVarUInt32(),
            _ => throw new ScribeSerializationException($"Unknown Format.{format}."),
        };
    }

    private static uint ReadUInt32Value(IReadContext stream, Endian endian, ScribeFormat format)
    {
        return format switch
        {
            ScribeFormat.Default => stream.ReadUInt32(endian),
            ScribeFormat.UInt24 => stream.ReadUInt24(endian),
            ScribeFormat.UInt48 => (uint)stream.ReadUInt48(endian),
            ScribeFormat.Int48 => (uint)stream.ReadInt48(endian),
            ScribeFormat.VarUInt32 => stream.ReadVarUInt32(),
            _ => throw new ScribeSerializationException($"Unknown Format.{format}."),
        };
    }

    private static long ReadInt64Value(IReadContext stream, Endian endian, ScribeFormat format)
    {
        return format switch
        {
            ScribeFormat.Default => stream.ReadInt64(endian),
            ScribeFormat.Int48 => stream.ReadInt48(endian),
            ScribeFormat.UInt48 => (long)stream.ReadUInt48(endian),
            _ => throw new ScribeSerializationException($"Unknown Format.{format}."),
        };
    }

    private static ulong ReadUInt64Value(IReadContext stream, Endian endian, ScribeFormat format)
    {
        return format switch
        {
            ScribeFormat.Default => stream.ReadUInt64(endian),
            ScribeFormat.UInt48 => stream.ReadUInt48(endian),
            _ => throw new ScribeSerializationException($"Unknown Format.{format}."),
        };
    }

    private static void WriteCountPrefix(IWriteContext stream, int count, ScribeLengthPrefix prefix, Endian endian, string label)
    {
        switch (prefix)
        {
            case ScribeLengthPrefix.U8:
                if ((uint)count > byte.MaxValue)
                {
                    throw new ScribeSerializationException(
                        $"Member '{label}' has {count} items, which exceeds the U8 length prefix maximum of {byte.MaxValue}.");
                }

                stream.WriteUInt8((byte)count);
                break;
            case ScribeLengthPrefix.U16:
                if ((uint)count > ushort.MaxValue)
                {
                    throw new ScribeSerializationException(
                        $"Member '{label}' has {count} items, which exceeds the U16 length prefix maximum of {ushort.MaxValue}.");
                }

                stream.WriteUInt16((ushort)count, endian);
                break;
            case ScribeLengthPrefix.U32:
                stream.WriteUInt32((uint)count, endian);
                break;
            case ScribeLengthPrefix.VarUInt32:
                stream.WriteVarUInt32((uint)count);
                break;
            default:
                throw new ScribeSerializationException(
                    $"Member '{label}' has no length prefix and no fixed size, so its length cannot be framed.");
        }
    }

    private static int ReadCountPrefix(
        IReadContext stream,
        ScribeLengthPrefix prefix,
        Endian endian,
        ScribeSerializerOptions options,
        string label)
    {
        var count = prefix switch
        {
            ScribeLengthPrefix.U8 => (uint)stream.ReadUInt8(),
            ScribeLengthPrefix.U16 => stream.ReadUInt16(endian),
            ScribeLengthPrefix.U32 => stream.ReadUInt32(endian),
            ScribeLengthPrefix.VarUInt32 => stream.ReadVarUInt32(),
            _ => throw new ScribeSerializationException(
                $"Member '{label}' has no length prefix and no fixed size, so its length cannot be determined."),
        };

        if (count > int.MaxValue)
        {
            throw new ScribeSerializationException(
                $"Member '{label}' declares {count} items, which exceeds the maximum of {int.MaxValue}.");
        }

        CheckLengthLimit((int)count, options, label);
        return (int)count;
    }

    private static Encoding ResolveTextEncoding(ScribeMemberPlan member)
    {
        return member.TextEncoding switch
        {
            ScribeTextEncoding.Utf8 => Encoding.UTF8,
            ScribeTextEncoding.Ascii => Encoding.ASCII,
            ScribeTextEncoding.Latin1 => Encoding.Latin1,
            ScribeTextEncoding.Utf16 => member.Endian == Endian.Big ? Encoding.BigEndianUnicode : Encoding.Unicode,
            _ => throw new ScribeSerializationException($"Member '{member.Name}' uses unknown TextEncoding.{member.TextEncoding}."),
        };
    }

    private static void WriteStringValue(
        IWriteContext stream,
        string? value,
        ScribeMemberPlan member,
        object container,
        ScribeTypePlan plan)
    {
        value ??= string.Empty;
        var encoding = ResolveTextEncoding(member);

        if (member.FixedLength > 0)
        {
            CheckWriteFixedLength(member.FixedLength, member.Name);
            WriteFixedBytes(stream, encoding.GetBytes(value), member.FixedLength);
            return;
        }

        var payload = encoding.GetBytes(value);
        if (member.CountFromIndex >= 0)
        {
            var expected = CountFromValue(plan.Members[member.CountFromIndex].GetValue(container), member);
            if (payload.Length != expected)
            {
                throw new ScribeSerializationException(
                    $"Member '{member.Name}' has {payload.Length} encoded bytes but count source '{plan.Members[member.CountFromIndex].Name}' declares {expected}.");
            }

            if (payload.Length > 0)
            {
                stream.WriteBytes(payload.AsSpan());
            }

            return;
        }

        WriteLengthPrefixedBytes(stream, payload, member);
    }

    private static void WriteStringElement(IWriteContext stream, string? value, ScribeMemberPlan member)
    {
        value ??= string.Empty;
        var payload = ResolveTextEncoding(member).GetBytes(value);
        WriteLengthPrefixedBytes(stream, payload, member);
    }

    private static void WriteLengthPrefixedBytes(IWriteContext stream, byte[] payload, ScribeMemberPlan member)
    {
        switch (member.Prefix)
        {
            case ScribeLengthPrefix.U8:
                if (payload.Length > byte.MaxValue)
                {
                    throw new ScribeSerializationException(
                        $"Member '{member.Name}' payload of {payload.Length} bytes exceeds the U8 length prefix maximum of {byte.MaxValue} bytes.");
                }

                stream.WriteUInt8((byte)payload.Length);
                break;
            case ScribeLengthPrefix.U16:
                if (payload.Length > ushort.MaxValue)
                {
                    throw new ScribeSerializationException(
                        $"Member '{member.Name}' payload of {payload.Length} bytes exceeds the U16 length prefix maximum of {ushort.MaxValue} bytes.");
                }

                stream.WriteUInt16((ushort)payload.Length, member.Endian);
                break;
            case ScribeLengthPrefix.U32:
                stream.WriteUInt32((uint)payload.Length, member.Endian);
                break;
            case ScribeLengthPrefix.VarUInt32:
                stream.WriteVarUInt32((uint)payload.Length);
                break;
            default:
                throw new ScribeSerializationException(
                    $"Member '{member.Name}' has no length prefix and no fixed size, so it cannot be framed.");
        }

        if (payload.Length > 0)
        {
            stream.WriteBytes(payload.AsSpan());
        }
    }

    private static void WriteFixedBytes(IWriteContext stream, byte[] payload, int fixedLength)
    {
        if (payload.Length > fixedLength)
        {
            // Byte-exact truncation (never splits framing: fixed fields are raw bytes).
            Array.Resize(ref payload, fixedLength);
        }
        else if (payload.Length < fixedLength)
        {
            var padded = new byte[fixedLength];
            Buffer.BlockCopy(payload, 0, padded, 0, payload.Length);
            payload = padded;
        }

        if (payload.Length > 0)
        {
            stream.WriteBytes(payload.AsSpan());
        }
    }

    private static string ReadStringValue(
        IReadContext stream,
        ScribeMemberPlan member,
        object?[] values,
        ScribeSerializerOptions options)
    {
        var encoding = ResolveTextEncoding(member);
        if (member.FixedLength > 0)
        {
            CheckLengthLimit(member.FixedLength, options, member.Name);
            return DecodeFixedString(stream.ReadBytes(member.FixedLength).ToArray(), member, encoding);
        }

        int length;
        if (member.CountFromIndex >= 0)
        {
            length = CountFromValue(values[member.CountFromIndex], member);
            CheckLengthLimit(length, options, member.Name);
        }
        else
        {
            length = ReadCountPrefix(stream, member.Prefix, member.Endian, options, member.Name);
        }

        if (length == 0)
        {
            return string.Empty;
        }

        return encoding.GetString(stream.ReadBytes(length).ToArray());
    }

    private static string ReadStringElement(
        IReadContext stream,
        ScribeMemberPlan member,
        ScribeSerializerOptions options)
    {
        var length = ReadCountPrefix(stream, member.Prefix, member.Endian, options, member.Name);
        if (length == 0)
        {
            return string.Empty;
        }

        return ResolveTextEncoding(member).GetString(stream.ReadBytes(length).ToArray());
    }

    private static string DecodeFixedString(byte[] bytes, ScribeMemberPlan member, Encoding encoding)
    {
        if (member.TextEncoding == ScribeTextEncoding.Utf16)
        {
            // Cut at the first zero code unit (even index); a lone trailing byte is ignored.
            var end = bytes.Length & ~1;
            for (var i = 0; i + 1 < bytes.Length; i += 2)
            {
                if (bytes[i] == 0 && bytes[i + 1] == 0)
                {
                    end = i;
                    break;
                }
            }

            return end == 0 ? string.Empty : encoding.GetString(bytes, 0, end);
        }

        // 0x00 never appears inside a multi-byte UTF-8 sequence, so the first
        // zero byte safely marks the end of a zero-padded fixed field.
        var cut = Array.IndexOf(bytes, (byte)0);
        if (cut < 0)
        {
            cut = bytes.Length;
        }

        return cut == 0 ? string.Empty : encoding.GetString(bytes, 0, cut);
    }

    private static void WriteBytesValue(
        IWriteContext stream,
        byte[]? value,
        ScribeMemberPlan member,
        object container,
        ScribeTypePlan plan)
    {
        value ??= Array.Empty<byte>();

        if (member.FixedLength > 0)
        {
            CheckWriteFixedLength(member.FixedLength, member.Name);
            WriteFixedBytes(stream, value, member.FixedLength);
            return;
        }

        if (member.CountFromIndex >= 0)
        {
            var expected = CountFromValue(plan.Members[member.CountFromIndex].GetValue(container), member);
            if (value.Length != expected)
            {
                throw new ScribeSerializationException(
                    $"Member '{member.Name}' has {value.Length} bytes but count source '{plan.Members[member.CountFromIndex].Name}' declares {expected}.");
            }

            if (value.Length > 0)
            {
                stream.WriteBytes(value.AsSpan());
            }

            return;
        }

        WriteCountPrefix(stream, value.Length, member.Prefix, member.Endian, member.Name);
        if (value.Length > 0)
        {
            stream.WriteBytes(value.AsSpan());
        }
    }

    private static byte[] ReadBytesValue(
        IReadContext stream,
        ScribeMemberPlan member,
        object?[] values,
        ScribeSerializerOptions options)
    {
        int length;
        if (member.FixedLength > 0)
        {
            length = member.FixedLength;
            CheckLengthLimit(length, options, member.Name);
        }
        else if (member.CountFromIndex >= 0)
        {
            length = CountFromValue(values[member.CountFromIndex], member);
            CheckLengthLimit(length, options, member.Name);
        }
        else
        {
            length = ReadCountPrefix(stream, member.Prefix, member.Endian, options, member.Name);
        }

        if (length == 0)
        {
            return Array.Empty<byte>();
        }

        return stream.ReadBytes(length).ToArray();
    }
}
