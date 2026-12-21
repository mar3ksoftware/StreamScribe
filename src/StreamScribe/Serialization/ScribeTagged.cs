using System.Buffers;
using System.Buffers.Binary;

namespace StreamScribe.Serialization;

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
    public static void Write(IBufferWriter<byte> destination, IReadOnlyDictionary<uint, ReadOnlyMemory<byte>> fields, IReadOnlySet<uint> reservedTags)
    {
        ArgumentNullException.ThrowIfNull(reservedTags);
        WriteCore(destination, fields, reservedTags);
    }

    private static void WriteCore(IBufferWriter<byte> destination, IReadOnlyDictionary<uint, ReadOnlyMemory<byte>> fields, IReadOnlySet<uint>? reservedTags)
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
                if (reservedTags.Contains(tag))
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
        IReadOnlySet<uint> knownTags, ScribeSerializerOptions? options = null)
    {
        return ReadCore(message, knownTags, reservedTags: null, options);
    }

    /// <summary>Reads tagged fields like <see cref="Read(ReadOnlyMemory{byte}, IReadOnlySet{uint}, ScribeSerializerOptions)"/>, with an explicit retired-tag set.</summary>
    /// <remarks>Reserved tags found in a message are skipped exactly like unknown tags, so peers running an older protocol that still writes them keep working. The reservation is enforced where it can be: the two sets must not overlap, and <see cref="Write(IBufferWriter{byte}, IReadOnlyDictionary{uint, ReadOnlyMemory{byte}}, IReadOnlySet{uint})"/> refuses to emit reserved tags at all.</remarks>
    /// <param name="message">The complete tagged message.</param>
    /// <param name="knownTags">Tags whose payloads are returned.</param>
    /// <param name="reservedTags">Retired tags; must be disjoint from <paramref name="knownTags"/>.</param>
    /// <param name="options">Safety limits, defaults when <c>null</c>.</param>
    /// <returns>Borrowed payload slices for the known tags present.</returns>
    /// <exception cref="ArgumentException">A tag is both known and reserved.</exception>
    public static IReadOnlyDictionary<uint, ReadOnlyMemory<byte>> Read(ReadOnlyMemory<byte> message,
        IReadOnlySet<uint> knownTags, IReadOnlySet<uint> reservedTags, ScribeSerializerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(reservedTags);
        return ReadCore(message, knownTags, reservedTags, options);
    }

    private static IReadOnlyDictionary<uint, ReadOnlyMemory<byte>> ReadCore(ReadOnlyMemory<byte> message,
        IReadOnlySet<uint> knownTags, IReadOnlySet<uint>? reservedTags, ScribeSerializerOptions? options)
    {
        ArgumentNullException.ThrowIfNull(knownTags);
        if (reservedTags is not null && knownTags.Overlaps(reservedTags))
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

            if (knownTags.Contains(tag))
            {
                result.Add(tag, message[..(int)length]);
            }
            message = message[(int)length..];
            previous = tag;
        }
        return result;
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
}
