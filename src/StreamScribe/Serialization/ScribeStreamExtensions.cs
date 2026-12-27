using StreamScribe.Stream.Generic;

namespace StreamScribe.Serialization;

/// <summary>
/// Fluent <see cref="ScribeSerializer"/> extensions for StreamScribe streams.
/// </summary>
public static class ScribeStreamExtensions
{
    /// <summary>
    /// Serializes a <c>[ScribeSerializable]</c> value into the stream.
    /// </summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The value to serialize. Must not be <c>null</c>.</param>
    /// <returns>The same <paramref name="stream"/> for fluent chaining.</returns>
    /// <exception cref="ScribeSerializationException">
    /// The type is not annotated, the model is invalid, or the value cannot be encoded.
    /// </exception>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <c>null</c>.</exception>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static IWriteContext WriteObject<T>(this IWriteContext stream, T value)
    {
        ScribeSerializer.Serialize(value, stream);
        return stream;
    }

    /// <summary>
    /// Deserializes a <c>[ScribeSerializable]</c> value from the stream using the
    /// default limits (see <see cref="ScribeSerializerOptions.Default"/>).
    /// </summary>
    /// <typeparam name="T">The annotated value type.</typeparam>
    /// <param name="stream">The stream to read from.</param>
    /// <returns>The deserialized value.</returns>
    /// <exception cref="ScribeSerializationException">The type is not annotated, the model is invalid, or a safety limit is exceeded.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <c>null</c>.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the value is complete.</exception>
    /// <exception cref="FormatException">Variable-length data on the stream is malformed.</exception>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static T ReadObject<T>(this IReadContext stream)
    {
        return ScribeSerializer.Deserialize<T>(stream, null);
    }

    /// <summary>
    /// Deserializes a <c>[ScribeSerializable]</c> value from the stream.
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
    public static T ReadObject<T>(this IReadContext stream, ScribeSerializerOptions? options)
    {
        return ScribeSerializer.Deserialize<T>(stream, options);
    }
}
