namespace StreamScribe.Stream.Generic;

/// <summary>
/// Optional fast path for write contexts that can hand out destination spans
/// directly, so payloads (UTF-8 strings) are encoded in place instead of into
/// a temporary buffer. Implementations guarantee at least the requested
/// <c>sizeHint</c> bytes from <see cref="GetSpan"/> (or throw).
/// </summary>
internal interface ISpanWriteTarget
{
    /// <summary>Returns at least <paramref name="sizeHint"/> writable bytes (or throws).</summary>
    Span<byte> GetSpan(int sizeHint);

    /// <summary>Commits <paramref name="count"/> bytes obtained from <see cref="GetSpan"/>.</summary>
    void Advance(int count);
}
