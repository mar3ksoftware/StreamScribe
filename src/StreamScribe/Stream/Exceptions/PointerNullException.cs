namespace StreamScribe.Stream.Exceptions;

/// <summary>
/// Exception thrown when the context is null.
/// </summary>
public sealed class PointerNullException : Exception
{
    internal PointerNullException()
    {
    }

    internal PointerNullException(string? message) : base(message)
    {
    }

    internal PointerNullException(string? message, Exception? innerException) : base(message, innerException)
    {
    }
}
