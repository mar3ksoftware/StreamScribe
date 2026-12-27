using StreamScribe.Stream.Generic;

namespace StreamScribe.Serialization;

/// <summary>
/// Span-cursor entry points: generated-code support APIs mirroring
/// <see cref="SerializeGeneratedToSpan{T}"/>/<see cref="DeserializeGeneratedSpan{T}"/>,
/// plus cursor overloads of the reflection serializer used as the fallback
/// for nested types that have no generated code.
/// </summary>
public static partial class ScribeSerializer
{
    /// <summary>Serializes a generated value directly into a destination span via its span-cursor writer (support API for source-generated code).</summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="value">The value to serialize.</param>
    /// <param name="destination">The destination span. Must be large enough for the encoded form.</param>
    /// <param name="write">The generated span-cursor writer.</param>
    /// <returns>The number of bytes written.</returns>
    /// <exception cref="ArgumentException">The destination span is too small.</exception>
    public static int SerializeGeneratedToSpanCursor<T>(T value, Span<byte> destination, ScribeSpanWriteAction<T> write)
    {
        if (value is null)
        {
            throw new ArgumentNullException(nameof(value));
        }

        ArgumentNullException.ThrowIfNull(write);
        try
        {
            var cursor = new ScribeSpanWriter(destination);
            write(value, ref cursor);
            return cursor.Position;
        }
        catch (DestinationTooSmallException)
        {
            throw new ArgumentException("Destination span is too small for the serialized form.", nameof(destination));
        }
    }

    /// <summary>Deserializes a generated value from a span via its span-cursor reader (support API for source-generated code).</summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="data">The encoded bytes.</param>
    /// <param name="options">Safety limits, or <c>null</c> for the defaults.</param>
    /// <param name="read">The generated span-cursor reader.</param>
    /// <returns>The decoded value.</returns>
    public static T DeserializeGeneratedSpanCursor<T>(ReadOnlySpan<byte> data, ScribeSerializerOptions? options, ScribeSpanReadFunc<T> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        var cursor = new ScribeSpanReader(data);
        return read(ref cursor, options);
    }

    /// <summary>
    /// Serializes a value by advancing a span cursor (fallback path used by
    /// generated span-cursor code for nested types without generated code).
    /// </summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="value">The value to serialize.</param>
    /// <param name="writer">The span cursor to advance.</param>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static void Serialize<T>(T value, ref ScribeSpanWriter writer)
        => ScribeSpanCursorIO.WithWriter(ref writer, ctx => Serialize(value, ctx));

    /// <summary>
    /// Deserializes a value by advancing a span cursor (fallback path used
    /// by generated span-cursor code for nested types without generated code).
    /// </summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="reader">The span cursor to advance.</param>
    /// <param name="options">Safety limits, or <c>null</c> for the defaults.</param>
    /// <returns>The decoded value.</returns>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static T Deserialize<T>(ref ScribeSpanReader reader, ScribeSerializerOptions? options)
        => ScribeSpanCursorIO.WithReader(ref reader, ctx => Deserialize<T>(ctx, options));
}
