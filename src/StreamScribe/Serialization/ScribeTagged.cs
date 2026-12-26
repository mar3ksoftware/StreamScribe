using System.Buffers;
using System.Buffers.Binary;

namespace StreamScribe.Serialization;

/// <summary>One field of a tagged message (positive tag plus payload bytes).</summary>
/// <remarks>Returned by <see cref="ScribeTagged.ReadAllFields"/> with payloads copied out of the message; pass instances to <see cref="ScribeTagged.WriteAllFields"/> to re-emit a message — the building block for preserving unknown fields across a decode/rewrite round-trip.</remarks>
public sealed class ScribeTaggedField
{
    /// <summary>Gets the field's positive tag.</summary>
    public uint Tag { get; init; }

    /// <summary>Gets the field's payload bytes.</summary>
    public byte[] Payload { get; init; } = [];
}

/// <summary>Encodes opt-in tagged envelopes with independent length-delimited field payloads.</summary>
/// <remarks>This is a distinct wire contract, not an alternate interpretation of an ordered model.</remarks>
public static class ScribeTagged
{
    /// <summary>Writes positive tags in strictly increasing order, followed by a length and payload for each tag.</summary>
    /// <remarks>Tags and lengths are unsigned 32-bit little-endian integers. The enclosing message supplies the boundary.</remarks>
    public static void Write(IBufferWriter<byte> destination, IReadOnlyDictionary<uint, ReadOnlyMemory<byte>> fields)
    {
        WriteCore(destination, fields, reservedTags: null);
    }

    /// <summary>Writes tagged fields like <see cref="Write(IBufferWriter{byte}, IReadOnlyDictionary{uint, ReadOnlyMemory{byte}})"/>, refusing any retired (reserved) tag.</summary>
    /// <remarks>Reserved tags name fields removed from earlier protocol versions. Passing them here turns "tag reused by mistake" into an <see cref="ArgumentException"/> at write time instead of a silent wire collision with peers that still honour the old meaning.</remarks>
    /// <param name="destination">The buffer writer to append to.</param>
    /// <param name="fields">The tagged payloads to write.</param>
    /// <param name="reservedTags">Retired tags that must not appear in <paramref name="fields"/>.</param>
    /// <exception cref="ArgumentException">A field uses tag zero or a reserved tag.</exception>
    public static void Write(IBufferWriter<byte> destination, IReadOnlyDictionary<uint, ReadOnlyMemory<byte>> fields, IReadOnlyCollection<uint> reservedTags)
    {
        ArgumentNullException.ThrowIfNull(reservedTags);
        WriteCore(destination, fields, reservedTags);
    }

    private static void WriteCore(IBufferWriter<byte> destination, IReadOnlyDictionary<uint, ReadOnlyMemory<byte>> fields, IReadOnlyCollection<uint>? reservedTags)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(fields);
        var ordered = fields.OrderBy(field => field.Key).ToArray();
        if (ordered.Length != 0 && ordered[0].Key == 0)
        {
            throw new ArgumentException("Tag zero is reserved.", nameof(fields));
        }

        if (reservedTags is not null)
        {
            foreach (var (tag, _) in ordered)
            {
                if (TagSetContains(reservedTags, tag))
                {
                    throw new ArgumentException($"Tag {tag} is reserved and must not be written.", nameof(fields));
                }
            }
        }

        foreach (var (tag, payload) in ordered)
        {
            var header = destination.GetSpan(8);
            BinaryPrimitives.WriteUInt32LittleEndian(header, tag);
            BinaryPrimitives.WriteUInt32LittleEndian(header[4..], (uint)payload.Length);
            destination.Advance(8);
            destination.Write(payload.Span);
        }
    }

    /// <summary>Returns borrowed payload slices for the requested tags, ignoring and validating unknown entries.</summary>
    /// <remarks>The caller retains ownership of the input bytes and validates protocol-specific required tags.</remarks>
    public static IReadOnlyDictionary<uint, ReadOnlyMemory<byte>> Read(ReadOnlyMemory<byte> message,
        IReadOnlyCollection<uint> knownTags, ScribeSerializerOptions? options = null)
    {
        return ReadCore(message, knownTags, reservedTags: null, options);
    }

    /// <summary>Reads tagged fields like <see cref="Read(ReadOnlyMemory{byte}, IReadOnlyCollection{uint}, ScribeSerializerOptions)"/>, with an explicit retired-tag set.</summary>
    /// <remarks>Reserved tags found in a message are skipped exactly like unknown tags, so peers running an older protocol that still writes them keep working. The reservation is enforced where it can be: the two sets must not overlap, and <see cref="Write(IBufferWriter{byte}, IReadOnlyDictionary{uint, ReadOnlyMemory{byte}}, IReadOnlyCollection{uint})"/> refuses to emit reserved tags at all.</remarks>
    /// <param name="message">The complete tagged message.</param>
    /// <param name="knownTags">Tags whose payloads are returned.</param>
    /// <param name="reservedTags">Retired tags; must be disjoint from <paramref name="knownTags"/>.</param>
    /// <param name="options">Safety limits, defaults when <c>null</c>.</param>
    /// <returns>Borrowed payload slices for the known tags present.</returns>
    /// <exception cref="ArgumentException">A tag is both known and reserved.</exception>
    public static IReadOnlyDictionary<uint, ReadOnlyMemory<byte>> Read(ReadOnlyMemory<byte> message,
        IReadOnlyCollection<uint> knownTags, IReadOnlyCollection<uint> reservedTags, ScribeSerializerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(reservedTags);
        return ReadCore(message, knownTags, reservedTags, options);
    }

    private static IReadOnlyDictionary<uint, ReadOnlyMemory<byte>> ReadCore(ReadOnlyMemory<byte> message,
        IReadOnlyCollection<uint> knownTags, IReadOnlyCollection<uint>? reservedTags, ScribeSerializerOptions? options)
    {
        ArgumentNullException.ThrowIfNull(knownTags);
        if (reservedTags is not null && TagSetsOverlap(knownTags, reservedTags))
        {
            throw new ArgumentException("A tag cannot be both known and reserved.", nameof(knownTags));
        }

        var limits = options ?? ScribeSerializerOptions.Default;
        if (message.Length > limits.MaxArrayLength)
        {
            throw new ScribeSerializationException("Tagged message exceeds MaxArrayLength.");
        }

        var result = new Dictionary<uint, ReadOnlyMemory<byte>>();
        uint previous = 0;
        while (!message.IsEmpty)
        {
            if (message.Length < 8)
            {
                throw new EndOfStreamException("Truncated tagged field header.");
            }

            var tag = BinaryPrimitives.ReadUInt32LittleEndian(message.Span);
            var length = BinaryPrimitives.ReadUInt32LittleEndian(message.Span[4..]);
            message = message[8..];
            if (tag <= previous)
            {
                throw new FormatException("Tagged fields must use positive, strictly increasing tags.");
            }
            if (length > (uint)message.Length)
            {
                throw new EndOfStreamException("Truncated tagged field payload.");
            }

            if (TagSetContains(knownTags, tag))
            {
                result.Add(tag, message[..(int)length]);
            }
            message = message[(int)length..];
            previous = tag;
        }
        return result;
    }

    /// <summary>Reads every field of a tagged message in wire order, copying payloads out of the message.</summary>
    /// <remarks>
    /// Unlike <see cref="Read(ReadOnlyMemory{byte}, IReadOnlyCollection{uint}, ScribeSerializerOptions)"/>, which returns only known tags,
    /// this returns all fields — including tags this peer does not understand — so a caller can
    /// <see cref="WriteAllFields"/> the message back with unknown fields preserved (the standard
    /// forward-compatibility pattern for tagged envelopes). Validation mirrors <c>Read</c>:
    /// strictly increasing positive tags, truncation and the <c>MaxArrayLength</c> message-size cap throw.
    /// </remarks>
    /// <param name="message">The complete tagged message.</param>
    /// <param name="options">Safety limits, defaults when <c>null</c>.</param>
    /// <returns>All fields in wire order, payloads copied.</returns>
    /// <exception cref="ScribeSerializationException">The message exceeds <c>MaxArrayLength</c>.</exception>
    /// <exception cref="EndOfStreamException">A field header or payload is truncated.</exception>
    /// <exception cref="FormatException">Tags are not positive and strictly increasing.</exception>
    public static List<ScribeTaggedField> ReadAllFields(ReadOnlyMemory<byte> message, ScribeSerializerOptions? options = null)
    {
        var limits = options ?? ScribeSerializerOptions.Default;
        if (message.Length > limits.MaxArrayLength)
        {
            throw new ScribeSerializationException("Tagged message exceeds MaxArrayLength.");
        }

        var result = new List<ScribeTaggedField>();
        uint previous = 0;
        while (!message.IsEmpty)
        {
            if (message.Length < 8)
            {
                throw new EndOfStreamException("Truncated tagged field header.");
            }

            var tag = BinaryPrimitives.ReadUInt32LittleEndian(message.Span);
            var length = BinaryPrimitives.ReadUInt32LittleEndian(message.Span[4..]);
            message = message[8..];
            if (tag <= previous)
            {
                throw new FormatException("Tagged fields must use positive, strictly increasing tags.");
            }

            if (length > (uint)message.Length)
            {
                throw new EndOfStreamException("Truncated tagged field payload.");
            }

            result.Add(new ScribeTaggedField { Tag = tag, Payload = message[..(int)length].ToArray() });
            message = message[(int)length..];
            previous = tag;
        }

        return result;
    }

    /// <summary>Writes tagged fields in the given order, which must be strictly increasing by tag.</summary>
    /// <remarks>
    /// Companion to <see cref="ReadAllFields"/>: unlike <see cref="Write(IBufferWriter{byte}, IReadOnlyDictionary{uint, ReadOnlyMemory{byte}})"/>,
    /// which sorts a dictionary by tag, this emits the list exactly as provided (after validating the order),
    /// so unknown fields survive a decode/modify/rewrite round-trip in their original positions.
    /// Tag zero and reserved tags are refused, with the same exceptions as <c>Write</c>.
    /// </remarks>
    /// <param name="destination">The buffer writer to append to.</param>
    /// <param name="fields">The fields to write, in strictly increasing tag order.</param>
    /// <param name="reservedTags">Retired tags that must not appear in <paramref name="fields"/>.</param>
    /// <exception cref="ArgumentException">A field uses tag zero, a reserved tag, a null payload, or tags are not strictly increasing.</exception>
    public static void WriteAllFields(IBufferWriter<byte> destination, IReadOnlyList<ScribeTaggedField> fields, IReadOnlyCollection<uint>? reservedTags = null)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(fields);
        uint previous = 0;
        foreach (var field in fields)
        {
            if (field is null)
            {
                throw new ArgumentException("Tagged field entries must not be null.", nameof(fields));
            }

            if (field.Tag == 0)
            {
                throw new ArgumentException("Tag zero is reserved.", nameof(fields));
            }

            if (field.Tag <= previous)
            {
                throw new ArgumentException("Tagged fields must use positive, strictly increasing tags.", nameof(fields));
            }

            if (reservedTags is not null && TagSetContains(reservedTags, field.Tag))
            {
                throw new ArgumentException($"Tag {field.Tag} is reserved and must not be written.", nameof(fields));
            }

            if (field.Payload is null)
            {
                throw new ArgumentException($"Tagged field {field.Tag} payload must not be null.", nameof(fields));
            }

            var header = destination.GetSpan(8);
            BinaryPrimitives.WriteUInt32LittleEndian(header, field.Tag);
            BinaryPrimitives.WriteUInt32LittleEndian(header[4..], (uint)field.Payload.Length);
            destination.Advance(8);
            destination.Write(field.Payload);
            previous = field.Tag;
        }
    }

    /// <summary>Scans one tagged message and reports where each field starts, without decoding payloads.</summary>
    /// <remarks>
    /// Diagnostic counterpart of <c>ScribeTagged.Read</c>:
    /// it never throws on malformed input. Scanning stops after the first
    /// truncated field (<see cref="ScribeTaggedFieldInfo.IsTruncated"/>) or
    /// out-of-order tag (<see cref="ScribeTaggedFieldInfo.IsOutOfOrder"/>);
    /// an empty message yields an empty list.
    /// </remarks>
    /// <param name="message">The complete tagged message to scan.</param>
    /// <returns>The fields found, in order.</returns>
    public static IReadOnlyList<ScribeTaggedFieldInfo> ScanFields(ReadOnlyMemory<byte> message)
    {
        var result = new List<ScribeTaggedFieldInfo>();
        var span = message.Span;
        var offset = 0;
        uint previous = 0;
        while (offset < span.Length)
        {
            var remaining = span.Length - offset;
            if (remaining < 8)
            {
                result.Add(new ScribeTaggedFieldInfo { Index = result.Count, Tag = 0, Offset = offset, HeaderLength = remaining, DeclaredLength = 0, IsTruncated = true, IsOutOfOrder = false });
                break;
            }

            var tag = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(offset, 4));
            var length = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(offset + 4, 4));
            if (tag <= previous)
            {
                result.Add(new ScribeTaggedFieldInfo { Index = result.Count, Tag = tag, Offset = offset, HeaderLength = 8, DeclaredLength = length, IsTruncated = false, IsOutOfOrder = true });
                break;
            }

            if (length > (uint)(remaining - 8))
            {
                result.Add(new ScribeTaggedFieldInfo { Index = result.Count, Tag = tag, Offset = offset, HeaderLength = 8, DeclaredLength = length, IsTruncated = true, IsOutOfOrder = false });
                break;
            }

            result.Add(new ScribeTaggedFieldInfo { Index = result.Count, Tag = tag, Offset = offset, HeaderLength = 8, DeclaredLength = length, IsTruncated = false, IsOutOfOrder = false });
            offset += 8 + (int)length;
            previous = tag;
        }

        return result;
    }

    private static bool TagSetContains(IReadOnlyCollection<uint> tags, uint tag)
        => tags is HashSet<uint> hashSet ? hashSet.Contains(tag) : tags.Contains(tag);

    private static bool TagSetsOverlap(IReadOnlyCollection<uint> first, IReadOnlyCollection<uint> second)
    {
        var lookup = second is HashSet<uint> hashSet ? hashSet : new HashSet<uint>(second);
        foreach (var tag in first)
        {
            if (lookup.Contains(tag))
            {
                return true;
            }
        }

        return false;
    }
}
