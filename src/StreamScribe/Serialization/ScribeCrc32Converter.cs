using StreamScribe.Stream;
using StreamScribe.Stream.Generic;

namespace StreamScribe.Serialization;

/// <summary>
/// Built-in converter for a CRC32 (IEEE) checksum field covering all stream bytes
/// written before the field.
/// </summary>
/// <remarks>
/// <para>
/// Attach to a <c>uint</c> member placed after the data it protects. On write the
/// member value is ignored and the computed checksum is stored; on read a mismatch
/// throws <see cref="ScribeSerializationException"/>.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// [ScribeField(0)] public uint Length { get; set; }
/// [ScribeField(1, CountFrom = nameof(Length))] public byte[] Data { get; set; } = ...;
/// [ScribeField(2)]
/// [ScribeConverter(typeof(ScribeCrc32Converter))]
/// public uint Checksum { get; set; }
/// </code>
/// </example>
public sealed class ScribeCrc32Converter : ScribeConverter<uint>
{
    /// <summary>
    /// Writes the CRC32 of all bytes currently in the stream, ignoring the member value.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The member value (ignored; the computed checksum is stored).</param>
    /// <param name="field">The member's attribute options.</param>
    /// <param name="endian">The member's resolved endianness.</param>
    /// <exception cref="ScribeSerializationException">The stream does not expose its bytes.</exception>
    protected override void WriteTyped(IWriteContext stream, uint value, ScribeFieldAttribute field, Endian endian)
    {
        if (stream is not IStreamContext context)
        {
            throw new ScribeSerializationException(
                "ScribeCrc32Converter requires a stream that exposes its bytes (IStreamContext).");
        }

        stream.WriteUInt32(context.Crc32(), endian);
    }

    /// <summary>
    /// Reads the checksum and validates it against the bytes preceding the field.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="field">The member's attribute options.</param>
    /// <param name="endian">The member's resolved endianness.</param>
    /// <returns>The validated checksum.</returns>
    /// <exception cref="ScribeSerializationException">The checksum mismatches or the stream does not expose its bytes.</exception>
    protected override uint ReadTyped(IReadContext stream, ScribeFieldAttribute field, Endian endian)
    {
        if (stream is not IStreamContext context)
        {
            throw new ScribeSerializationException(
                "ScribeCrc32Converter requires a stream that exposes its bytes (IStreamContext).");
        }

        var position = context.Position;
        var expected = stream.ReadUInt32(endian);
        var actual = ScribeExtensions.Crc32Range(context.ToArraySafe(), 0, position);
        if (expected != actual)
        {
            throw new ScribeSerializationException(
                $"CRC32 mismatch at position {position}: stored 0x{expected:X8}, computed 0x{actual:X8}.");
        }

        return expected;
    }
}
