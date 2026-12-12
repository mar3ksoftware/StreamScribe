namespace StreamScribe.Serialization;

/// <summary>
/// The exception thrown when attribute-driven serialization or deserialization fails
/// because of the data model (missing attributes, invalid options, unsupported types,
/// null nested objects, fixed-size mismatches) or an inconsistent serialization state.
/// </summary>
/// <remarks>
/// Truncated input still surfaces <see cref="EndOfStreamException"/> and malformed
/// variable-length data surfaces <see cref="FormatException"/>, matching the
/// behavior of the underlying streams.
/// </remarks>
public sealed class ScribeSerializationException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ScribeSerializationException"/>
    /// class with the specified error message.
    /// </summary>
    /// <param name="message">The message describing the failure.</param>
    public ScribeSerializationException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ScribeSerializationException"/>
    /// class with the specified error message and inner exception.
    /// </summary>
    /// <param name="message">The message describing the failure.</param>
    /// <param name="innerException">The exception that caused this failure.</param>
    public ScribeSerializationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
