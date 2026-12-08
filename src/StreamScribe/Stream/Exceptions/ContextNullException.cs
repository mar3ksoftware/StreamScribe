namespace StreamScribe.Stream.Exceptions;

/// <summary>
/// Exception thrown when the context is null.
/// </summary>
public sealed class ContextNullException : Exception
{
    internal ContextNullException()
    {
    }

    internal ContextNullException(string? message) : base(message)
    {
    }

    internal ContextNullException(string? message, Exception? innerException) : base(message, innerException)
    {
    }
}
