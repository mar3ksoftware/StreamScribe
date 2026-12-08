namespace StreamScribe.Pointer.Exceptions;

/// <summary>
///     Exception thrown when a pointer operation exceeds the bounds of the underlying memory.
/// </summary>
public sealed class PointerOverflowException : Exception
{
    internal PointerOverflowException()
    {
    }

    internal PointerOverflowException(string? message) : base(message)
    {
    }

    internal PointerOverflowException(string? message, Exception? innerException) : base(message, innerException)
    {
    }
}
