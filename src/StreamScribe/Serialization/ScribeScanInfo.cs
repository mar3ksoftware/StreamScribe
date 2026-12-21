namespace StreamScribe.Serialization;

/// <summary>
/// One frame found by <see cref="ScribeFraming.ScanFrames(ReadOnlySpan{byte}, ScribeFramingOptions?)"/>:
/// where a length-prefixed frame starts in the scanned buffer, what its header
/// declares, and whether the buffer actually contains the whole frame.
/// </summary>
/// <remarks>
/// Scanning is diagnostic: it never throws on malformed or truncated input and
/// applies no length cap. A truncated final entry (incomplete header, or a
/// declared payload that runs past the end of the buffer) is reported with
/// <see cref="IsTruncated"/> set and ends the scan — bytes after a truncation
/// boundary cannot be trusted to align with frames.
/// </remarks>
public sealed class ScribeFrameInfo
{
    /// <summary>Gets the zero-based position of this frame in the scan.</summary>
    public int Index { get; init; }

    /// <summary>Gets the byte offset where this frame's length prefix starts.</summary>
    public int Offset { get; init; }

    /// <summary>
    /// Gets the actual header size (1, 2, or 4 bytes per the framing options).
    /// For a truncated header this is the number of header bytes present.
    /// </summary>
    public int HeaderLength { get; init; }

    /// <summary>Gets the byte offset where this frame's payload starts.</summary>
    public int PayloadOffset => Offset + HeaderLength;

    /// <summary>
    /// Gets the payload length declared in the frame header. Zero when the
    /// header itself is truncated (nothing could be declared).
    /// </summary>
    public uint DeclaredLength { get; init; }

    /// <summary>
    /// Gets the total frame length in bytes (header plus declared payload).
    /// For truncated frames this is what the header promised, not what the
    /// buffer contains — use <see cref="IsTruncated"/> to tell the cases apart.
    /// </summary>
    public long TotalLength => HeaderLength + (long)DeclaredLength;

    /// <summary>
    /// Gets a value indicating whether the buffer ends inside this frame
    /// (truncated header or payload). A truncated entry is always the last
    /// one in a scan.
    /// </summary>
    public bool IsTruncated { get; init; }
}

/// <summary>
/// One field found by <see cref="ScribeTagged.ScanFields(ReadOnlyMemory{byte})"/>:
/// where a tagged field starts in the message, its tag, what its header
/// declares, and whether the message actually contains the whole field.
/// </summary>
/// <remarks>
/// Scanning is diagnostic: it never throws on malformed or truncated input.
/// The scan stops at the first truncated or out-of-order field; bytes after
/// such an entry cannot be trusted to align with fields.
/// </remarks>
public sealed class ScribeTaggedFieldInfo
{
    /// <summary>Gets the zero-based position of this field in the scan.</summary>
    public int Index { get; init; }

    /// <summary>
    /// Gets the field tag read from the header, or 0 when the header is
    /// truncated (no complete tag could be read; 0 is never a valid tag).
    /// </summary>
    public uint Tag { get; init; }

    /// <summary>Gets the byte offset where this field's header starts.</summary>
    public int Offset { get; init; }

    /// <summary>
    /// Gets the actual header size (8 bytes for a complete header; fewer when
    /// the message ends inside the header).
    /// </summary>
    public int HeaderLength { get; init; }

    /// <summary>Gets the byte offset where this field's payload starts.</summary>
    public int PayloadOffset => Offset + HeaderLength;

    /// <summary>
    /// Gets the payload length declared in the field header. Zero when the
    /// header itself is truncated.
    /// </summary>
    public uint DeclaredLength { get; init; }

    /// <summary>
    /// Gets a value indicating whether the message ends inside this field
    /// (truncated header or payload). A truncated entry is always the last
    /// one in a scan.
    /// </summary>
    public bool IsTruncated { get; init; }

    /// <summary>
    /// Gets a value indicating whether the tag violates the strictly
    /// increasing, positive order (tag zero, or not greater than the previous
    /// field's tag). Such an entry is always the last one in a scan.
    /// </summary>
    public bool IsOutOfOrder { get; init; }
}
