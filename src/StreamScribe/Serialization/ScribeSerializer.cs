using StreamScribe.Stream;
using StreamScribe.Stream.Generic;

using System.Buffers;
using System.Collections;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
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
    /// <remarks>
    /// Serialization runs span-first into a pooled staging buffer and is copied to
    /// <paramref name="destination"/> only on success, so the destination is untouched
    /// when serialization fails.
    /// </remarks>
    public static void SerializeTo<T>(T value, IBufferWriter<byte> destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (value is null)
        {
            throw new ScribeSerializationException($"Cannot serialize null '{typeof(T).FullName}'.");
        }

        SerializeToStaged(value, destination, GetPlan(typeof(T)));
    }

    private static void SerializeToStaged(object value, IBufferWriter<byte> destination, ScribeTypePlan plan)
    {
        using var pooled = new PooledBufferWriter();
        WritePlan(new BufferWriteContext(pooled), value, plan);
        destination.Write(pooled.WrittenSpan);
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
        if (value is null)
        {
            throw new ScribeSerializationException($"Cannot serialize null '{typeof(T).FullName}'.");
        }

        using var pooled = new PooledBufferWriter();
        WritePlan(new BufferWriteContext(pooled), value, GetPlan(typeof(T)));
        return pooled.WrittenSpan.ToArray();
    }

    // Span entry points for source-generated ScribeWriteTo/ScribeReadFrom
    // methods (emitted by StreamScribe.Generators): generated code runs over
    // the pooled span contexts instead of caller-built stream contexts.

    /// <summary>Serializes a generated value to a byte array over the span contexts (support API for source-generated code).</summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="value">The value to serialize.</param>
    /// <param name="write">The generated writer.</param>
    /// <returns>The encoded bytes.</returns>
    public static byte[] SerializeGenerated<T>(T value, Action<IWriteContext, T> write)
    {
        if (value is null)
        {
            throw new ArgumentNullException(nameof(value));
        }

        using var pooled = new PooledBufferWriter();
        write(new BufferWriteContext(pooled), value);
        return pooled.WrittenSpan.ToArray();
    }

    /// <summary>Appends a generated value's wire bytes to a buffer writer over the span contexts (support API for source-generated code).</summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="value">The value to serialize.</param>
    /// <param name="destination">The buffer writer to append to.</param>
    /// <param name="write">The generated writer.</param>
    public static void SerializeGeneratedTo<T>(T value, IBufferWriter<byte> destination, Action<IWriteContext, T> write)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (value is null)
        {
            throw new ArgumentNullException(nameof(value));
        }

        using var pooled = new PooledBufferWriter();
        write(new BufferWriteContext(pooled), value);
        destination.Write(pooled.WrittenSpan);
    }

    /// <summary>Serializes a generated value directly into a destination span (support API for source-generated code).</summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="value">The value to serialize.</param>
    /// <param name="destination">The destination span. Must be large enough for the encoded form.</param>
    /// <param name="write">The generated writer.</param>
    /// <returns>The number of bytes written.</returns>
    /// <exception cref="ArgumentException">The destination span is too small.</exception>
    public static unsafe int SerializeGeneratedToSpan<T>(T value, Span<byte> destination, Action<IWriteContext, T> write)
    {
        if (value is null)
        {
            throw new ArgumentNullException(nameof(value));
        }

        ArgumentNullException.ThrowIfNull(write);
        try
        {
            fixed (byte* p = destination)
            {
                using var context = new PointerWriteContext(p, destination.Length);
                write(context, value);
                return context.WrittenCount;
            }
        }
        catch (DestinationTooSmallException)
        {
            throw new ArgumentException("Destination span is too small for the serialized form.", nameof(destination));
        }
    }

    /// <summary>Deserializes a generated value from a byte array over the span contexts (support API for source-generated code).</summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="data">The encoded bytes.</param>
    /// <param name="options">Safety limits, or <c>null</c> for the defaults.</param>
    /// <param name="read">The generated reader.</param>
    /// <returns>The decoded value.</returns>
    public static T DeserializeGenerated<T>(byte[] data, ScribeSerializerOptions? options, Func<IReadContext, ScribeSerializerOptions?, T> read)
    {
        ArgumentNullException.ThrowIfNull(data);
        return read(new MemoryReadContext(data), options);
    }

    /// <summary>Deserializes a generated value from read-only memory over the span contexts (support API for source-generated code).</summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="data">The encoded bytes.</param>
    /// <param name="options">Safety limits, or <c>null</c> for the defaults.</param>
    /// <param name="read">The generated reader.</param>
    /// <returns>The decoded value.</returns>
    public static T DeserializeGeneratedMemory<T>(ReadOnlyMemory<byte> data, ScribeSerializerOptions? options, Func<IReadContext, ScribeSerializerOptions?, T> read)
    {
        return read(new MemoryReadContext(data), options);
    }

    /// <summary>Deserializes a generated value from a span over the span contexts (support API for source-generated code).</summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="data">The encoded bytes.</param>
    /// <param name="options">Safety limits, or <c>null</c> for the defaults.</param>
    /// <param name="read">The generated reader.</param>
    /// <returns>The decoded value.</returns>
    public static unsafe T DeserializeGeneratedSpan<T>(ReadOnlySpan<byte> data, ScribeSerializerOptions? options, Func<IReadContext, ScribeSerializerOptions?, T> read)
    {
        fixed (byte* p = data)
        {
            return read(new MemoryReadContext(p, data.Length), options);
        }
    }

    /// <summary>
    /// Serializes a value directly into a caller-provided span in a single pass
    /// (no staging buffer, no intermediate array) and returns the bytes written.
    /// </summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="value">The value to serialize. Must not be <c>null</c>.</param>
    /// <param name="destination">The destination span. Must be large enough for the encoded form.</param>
    /// <returns>The number of bytes written.</returns>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the model is invalid, or the value cannot be encoded.</exception>
    /// <exception cref="ArgumentException">The destination span is too small. Use <see cref="GetSerializedSize{T}"/> to query the required length.</exception>
    public static int SerializeToSpan<T>(T value, Span<byte> destination)
    {
        if (value is null)
        {
            throw new ScribeSerializationException($"Cannot serialize null '{typeof(T).FullName}'.");
        }

        try
        {
            return SerializeToSpanCore(value, destination, GetPlan(typeof(T)));
        }
        catch (DestinationTooSmallException)
        {
            throw new ArgumentException("Destination span is too small for the serialized form. Use GetSerializedSize to query the required length.", nameof(destination));
        }
    }

    /// <summary>
    /// Attempts to serialize a value directly into a caller-provided span in a
    /// single pass, reporting <c>false</c> (and writing nothing meaningful) when
    /// the span is too small.
    /// </summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="value">The value to serialize. Must not be <c>null</c>.</param>
    /// <param name="destination">The destination span. Must be large enough for the encoded form.</param>
    /// <param name="bytesWritten">The number of bytes written on success; 0 on failure.</param>
    /// <returns><c>true</c> when the value fit and was written; otherwise <c>false</c>.</returns>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the model is invalid, or the value cannot be encoded.</exception>
    public static bool TrySerializeToSpan<T>(T value, Span<byte> destination, out int bytesWritten)
    {
        if (value is null)
        {
            throw new ScribeSerializationException($"Cannot serialize null '{typeof(T).FullName}'.");
        }

        try
        {
            bytesWritten = SerializeToSpanCore(value, destination, GetPlan(typeof(T)));
            return true;
        }
        catch (DestinationTooSmallException)
        {
            bytesWritten = 0;
            return false;
        }
    }

    private static unsafe int SerializeToSpanCore<T>(T value, Span<byte> destination, ScribeTypePlan plan)
    {
        fixed (byte* p = destination)
        {
            using var context = new PointerWriteContext(p, destination.Length);
            WritePlan(context, value!, plan);
            return context.WrittenCount;
        }
    }

    /// <summary>
    /// Measures the exact encoded length of a value with a counting pass (no
    /// bytes are materialized). Note the member values are read once for the
    /// measurement; pair with <see cref="SerializeToSpan{T}"/> when sizing a
    /// destination span up front.
    /// </summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="value">The value to measure. Must not be <c>null</c>.</param>
    /// <returns>The exact encoded length in bytes.</returns>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the model is invalid, or the value cannot be encoded.</exception>
    /// <exception cref="InvalidOperationException">A converter reads back already-written bytes (for example CRC32), so the size cannot be measured without writing.</exception>
    public static int GetSerializedSize<T>(T value)
    {
        if (value is null)
        {
            throw new ScribeSerializationException($"Cannot serialize null '{typeof(T).FullName}'.");
        }

        try
        {
            using var measuring = new MeasuringWriteContext();
            WritePlan(measuring, value, GetPlan(typeof(T)));
            return measuring.Count;
        }
        catch (MeasureFallbackException)
        {
            throw new InvalidOperationException(
                "The serialized size cannot be measured without writing because a converter reads back already-written bytes (for example CRC32). Serialize to a buffer instead.");
        }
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
        return Deserialize<T>(new MemoryReadContext(data), options);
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
        return Deserialize<T>(new MemoryReadContext(data), options);
    }

    /// <summary>
    /// Deserializes a <c>[ScribeSerializable]</c> value from a span using the
    /// default limits (see <see cref="ScribeSerializerOptions.Default"/>), or the
    /// given <paramref name="options"/>.
    /// </summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="data">The encoded bytes.</param>
    /// <param name="options">Safety limits, or <c>null</c> for <see cref="ScribeSerializerOptions.Default"/>.</param>
    /// <returns>The deserialized value.</returns>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the model is invalid, or a safety limit is exceeded.</exception>
    /// <exception cref="EndOfStreamException">The data ends before the value is complete.</exception>
    /// <exception cref="FormatException">Variable-length data is malformed.</exception>
    public static unsafe T Deserialize<T>(ReadOnlySpan<byte> data, ScribeSerializerOptions? options = null)
    {
        fixed (byte* p = data)
        {
            return Deserialize<T>(new MemoryReadContext(p, data.Length), options);
        }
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
