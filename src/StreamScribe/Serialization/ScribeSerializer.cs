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
public static partial class ScribeSerializer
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
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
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
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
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
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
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
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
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
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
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
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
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
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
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
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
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
}
