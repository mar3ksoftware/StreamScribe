namespace StreamScribe.Serialization;

/// <summary>
/// One structured row of an inspect walk: a decoded member (or a marker for
/// absent/truncated data) with its byte span in the inspected buffer.
/// </summary>
/// <remarks>
/// Produced by <see cref="ScribeDebug.InspectEntries{T}(byte[])"/> and its
/// overloads — the data behind <see cref="ScribeDebug.Inspect{T}(byte[])"/>'s
/// text dump, for callers that render, filter, or navigate the decode
/// themselves (hex viewers, debuggers, tests). Spans are half-open
/// [<see cref="Offset"/>, <see cref="EndOffset"/>) ranges into the inspected
/// bytes; nested members repeat the parent span or their own sub-range
/// exactly as the text dump reports them.
/// </remarks>
public sealed class ScribeInspectEntry
{
    /// <summary>
    /// Gets the byte offset where this entry starts, or -1 for markers
    /// (<see cref="IsMarker"/>), which consume no bytes and have no span.
    /// </summary>
    public int Offset { get; init; }

    /// <summary>
    /// Gets the end offset (exclusive) of this entry, or -1 for markers.
    /// </summary>
    public int EndOffset { get; init; }

    /// <summary>
    /// Gets the dotted member path (for example <c>MyApp.Packet.Nested.X</c>
    /// or <c>MyApp.Packet.Scores[2]</c>). Empty only for the
    /// too-many-entries cap marker.
    /// </summary>
    public string Path { get; init; } = string.Empty;

    /// <summary>
    /// Gets the encoding description (for example <c>Int32 (Little)</c>,
    /// <c>string (Utf8, prefix VarUInt32)</c>, <c>union tag</c>). For markers
    /// this is the marker note without the surrounding angle brackets (for
    /// example <c>absent: end of input</c> or <c>truncated: ...</c>).
    /// </summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>
    /// Gets the decoded-value preview exactly as the text dump renders it
    /// (for example <c>42</c>, <c>"hi"</c>, <c>byte[3] 010203</c>), or
    /// <c>null</c> when the entry carries no value (collection headers,
    /// nested member introductions, padding, markers).
    /// </summary>
    public string? Preview { get; init; }

    /// <summary>
    /// Gets a value indicating whether this entry is a marker (absent
    /// optional/when member, truncated or malformed tail, too-many-entries
    /// cap) rather than a decoded member. Markers have
    /// <see cref="Offset"/> and <see cref="EndOffset"/> of -1.
    /// </summary>
    public bool IsMarker { get; init; }
}

public static partial class ScribeDebug
{
    /// <summary>
    /// Decodes <paramref name="data"/> as <typeparamref name="T"/> and returns
    /// the structured equivalent of <see cref="Inspect{T}(byte[])"/>: one
    /// <see cref="ScribeInspectEntry"/> per member, in stream order.
    /// </summary>
    /// <typeparam name="T">The annotated type the bytes were written as.</typeparam>
    /// <param name="data">The encoded bytes.</param>
    /// <returns>The structured inspect entries (at most 20,000 plus markers).</returns>
    /// <exception cref="ScribeSerializationException">The type is not usable for serialization, or the data violates it.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is <c>null</c>.</exception>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static IReadOnlyList<ScribeInspectEntry> InspectEntries<T>(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return InspectEntries(typeof(T), (ReadOnlyMemory<byte>)data);
    }

    /// <summary>
    /// Decodes <paramref name="data"/> as <paramref name="type"/> and returns
    /// the structured equivalent of <see cref="Inspect{T}(byte[])"/>. See
    /// <see cref="InspectEntries{T}(byte[])"/>.
    /// </summary>
    /// <param name="type">The annotated type the bytes were written as.</param>
    /// <param name="data">The encoded bytes.</param>
    /// <returns>The structured inspect entries.</returns>
    /// <exception cref="ScribeSerializationException">The type is not usable for serialization, or the data violates it.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is <c>null</c>.</exception>
    public static IReadOnlyList<ScribeInspectEntry> InspectEntries(Type type, byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return InspectEntries(type, (ReadOnlyMemory<byte>)data);
    }

    /// <summary>
    /// Decodes <paramref name="data"/> as <typeparamref name="T"/> and returns
    /// the structured equivalent of <see cref="Inspect{T}(byte[])"/>. See
    /// <see cref="InspectEntries{T}(byte[])"/>.
    /// </summary>
    /// <typeparam name="T">The annotated type the bytes were written as.</typeparam>
    /// <param name="data">The encoded bytes.</param>
    /// <returns>The structured inspect entries.</returns>
    /// <exception cref="ScribeSerializationException">The type is not usable for serialization, or the data violates it.</exception>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static IReadOnlyList<ScribeInspectEntry> InspectEntries<T>(ReadOnlyMemory<byte> data)
    {
        return InspectEntries(typeof(T), data);
    }

    /// <summary>
    /// Decodes <paramref name="data"/> as <paramref name="type"/> and returns
    /// the structured equivalent of <see cref="Inspect{T}(byte[])"/>. See
    /// <see cref="InspectEntries{T}(byte[])"/>.
    /// </summary>
    /// <param name="type">The annotated type the bytes were written as.</param>
    /// <param name="data">The encoded bytes.</param>
    /// <returns>The structured inspect entries.</returns>
    /// <exception cref="ScribeSerializationException">The type is not usable for serialization, or the data violates it.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <c>null</c>.</exception>
    public static IReadOnlyList<ScribeInspectEntry> InspectEntries(Type type, ReadOnlyMemory<byte> data)
    {
        ArgumentNullException.ThrowIfNull(type);
        var entries = new List<ScribeInspectEntry>();
        InspectCore(type, data, entries);
        return entries;
    }
}
