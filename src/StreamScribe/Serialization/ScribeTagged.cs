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
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(fields);
        var ordered = fields.OrderBy(field => field.Key).ToArray();
        if (ordered.Length != 0 && ordered[0].Key == 0)
        {
            throw new ArgumentException("Tag zero is reserved.", nameof(fields));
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
        ArgumentNullException.ThrowIfNull(knownTags);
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
}
