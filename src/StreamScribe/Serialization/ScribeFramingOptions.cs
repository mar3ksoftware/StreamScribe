using StreamScribe.Stream.Generic;

namespace StreamScribe.Serialization;

/// <summary>
/// Selects the width of a frame's payload-length prefix in
/// <see cref="ScribeFraming"/> and <see cref="ScribePipeFraming"/>.
/// </summary>
/// <remarks>
/// The model encoding inside the frame is identical for every width; only the
/// transport envelope changes. <see cref="U32"/> with
/// <see cref="Endian.Little"/> byte order is the default and produces
/// byte-identical frames to earlier releases.
/// </remarks>
public enum ScribeFrameLengthPrefix
{
    /// <summary>1-byte length, maximum 255 payload bytes.</summary>
    U8 = 0,

    /// <summary>2-byte length in the configured byte order, maximum 65,535 payload bytes.</summary>
    U16 = 1,

    /// <summary>
    /// 4-byte length in the configured byte order. This is the default and the
    /// width used by the frozen framing golden vector.
    /// </summary>
    U32 = 2,
}

/// <summary>
/// Selects optional payload compression for frames in
/// <see cref="ScribeFraming"/> and <see cref="ScribePipeFraming"/>.
/// </summary>
/// <remarks>
/// <see cref="Lz4"/> stores each frame payload as an LZ4 block preceded by
/// VarUInt32 original-length and compressed-length prefixes (the same shape
/// as <see cref="ScribeLz4Converter"/>), then the usual length prefix covers
/// the compressed bytes. Both peers must agree on the setting out-of-band,
/// exactly like the length-prefix width; the model encoding inside the
/// (decompressed) payload is unchanged. <see cref="None"/> is the default
/// and produces byte-identical frames to earlier releases.
/// </remarks>
public enum ScribeFrameCompression
{
    /// <summary>No compression: frame payloads are the model bytes as-is (default).</summary>
    None = 0,

    /// <summary>Each frame payload is LZ4-block-compressed before the length prefix is written.</summary>
    Lz4 = 1,
}

/// <summary>
/// Options for message framing: the width and byte order of the payload-length
/// prefix that precedes each frame payload, and optional payload compression.
/// </summary>
/// <remarks>
/// <para>
/// The default (<see cref="ScribeFrameLengthPrefix.U32"/> little-endian) matches
/// the frame format of earlier releases byte-for-byte. Narrower prefixes exist
/// for byte-oriented transports whose frames carry 1- or 2-byte length fields
/// (serial links, fieldbus and gateway protocols, constrained wireless frames).
/// </para>
/// <para>
/// Writers fail with <see cref="ScribeSerializationException"/> when a payload
/// exceeds the maximum the selected prefix can declare, rather than truncating
/// the length. Readers still cap declared lengths at
/// <see cref="ScribeSerializerOptions.MaxArrayLength"/> as before.
/// </para>
/// <para>
/// Pass an explicit instance per call, or mutate <see cref="Default"/> to change
/// the process-wide behavior for calls that pass <c>null</c>.
/// </para>
/// </remarks>
public sealed class ScribeFramingOptions
{
    /// <summary>
    /// Gets the process-wide default options (U32 little-endian). Mutate its
    /// properties to change the defaults, or pass an explicit instance per call.
    /// </summary>
    public static ScribeFramingOptions Default { get; } = new ScribeFramingOptions();

    /// <summary>
    /// Gets or sets the width of the payload-length prefix. Defaults to
    /// <see cref="ScribeFrameLengthPrefix.U32"/>.
    /// </summary>
    public ScribeFrameLengthPrefix LengthPrefix { get; set; } = ScribeFrameLengthPrefix.U32;

    /// <summary>
    /// Gets or sets the byte order of U16/U32 prefixes (U8 prefixes have no byte
    /// order). Defaults to <see cref="Endian.Little"/>.
    /// </summary>
    public Endian Endian { get; set; } = Endian.Little;

    /// <summary>
    /// Gets or sets optional frame-payload compression. Defaults to
    /// <see cref="ScribeFrameCompression.None"/> (uncompressed, byte-identical
    /// to earlier releases). Both peers must select the same value.
    /// </summary>
    public ScribeFrameCompression Compression { get; set; } = ScribeFrameCompression.None;
}
