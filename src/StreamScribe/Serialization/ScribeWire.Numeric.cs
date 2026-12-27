using StreamScribe.Stream;
using StreamScribe.Stream.Generic;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
namespace StreamScribe.Serialization;

public static partial class ScribeWire
{
    /// <summary>
    /// Writes an <c>int</c> member honoring <see cref="ScribeFormat"/>.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="endian">The byte order.</param>
    /// <param name="format">The integer packing.</param>
    /// <param name="label">The member being written, used in error messages.</param>
    /// <exception cref="ScribeSerializationException">The value does not fit the packing, or the packing is invalid for <c>int</c>.</exception>
    public static void WriteInt32(IWriteContext stream, int value, Endian endian, ScribeFormat format, string label)
    {
        switch (format)
        {
            case ScribeFormat.Default:
                stream.WriteInt32(value, endian);
                break;
            case ScribeFormat.Int24:
                CheckRange(value, -0x800000, 0x7FFFFF, label);
                stream.WriteInt24(value, endian);
                break;
            case ScribeFormat.UInt24:
                CheckRange(value, 0, 0xFFFFFF, label);
                stream.WriteUInt24((uint)value, endian);
                break;
            case ScribeFormat.Int48:
                stream.WriteInt48(value, endian);
                break;
            case ScribeFormat.UInt48:
                CheckRange(value, 0, 0xFFFFFFFFFFFFL, label);
                stream.WriteUInt48((ulong)value, endian);
                break;
            case ScribeFormat.VarInt32:
                stream.WriteVarInt32(value);
                break;
            case ScribeFormat.VarUInt32:
                CheckRange(value, 0, int.MaxValue, label);
                stream.WriteVarUInt32((uint)value);
                break;
            case ScribeFormat.SevenBit:
                stream.Write7BitEncodedInt(value);
                break;
            default:
                throw new ScribeSerializationException($"Member '{label}' uses unknown Format.{format}.");
        }
    }

    /// <summary>
    /// Reads an <c>int</c> member honoring <see cref="ScribeFormat"/>.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="endian">The byte order.</param>
    /// <param name="format">The integer packing.</param>
    /// <returns>The decoded value.</returns>
    /// <exception cref="ScribeSerializationException">The packing is unknown.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the value is complete.</exception>
    /// <exception cref="FormatException">Variable-length data is malformed.</exception>
    public static int ReadInt32(IReadContext stream, Endian endian, ScribeFormat format)
    {
        return format switch
        {
            ScribeFormat.Default => stream.ReadInt32(endian),
            ScribeFormat.Int24 => stream.ReadInt24(endian),
            ScribeFormat.UInt24 => (int)stream.ReadUInt24(endian),
            ScribeFormat.Int48 => (int)stream.ReadInt48(endian),
            ScribeFormat.UInt48 => (int)stream.ReadUInt48(endian),
            ScribeFormat.VarInt32 => stream.ReadVarInt32(),
            ScribeFormat.VarUInt32 => (int)stream.ReadVarUInt32(),
            ScribeFormat.SevenBit => stream.Read7BitEncodedInt(),
            _ => throw new ScribeSerializationException($"Unknown Format.{format}."),
        };
    }

    /// <summary>
    /// Writes a <c>uint</c> member honoring <see cref="ScribeFormat"/>.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="endian">The byte order.</param>
    /// <param name="format">The integer packing.</param>
    /// <param name="label">The member being written, used in error messages.</param>
    /// <exception cref="ScribeSerializationException">The value does not fit the packing, or the packing is invalid for <c>uint</c>.</exception>
    public static void WriteUInt32(IWriteContext stream, uint value, Endian endian, ScribeFormat format, string label)
    {
        switch (format)
        {
            case ScribeFormat.Default:
                stream.WriteUInt32(value, endian);
                break;
            case ScribeFormat.UInt24:
                CheckRange(value, 0, 0xFFFFFF, label);
                stream.WriteUInt24(value, endian);
                break;
            case ScribeFormat.UInt48:
                stream.WriteUInt48(value, endian);
                break;
            case ScribeFormat.Int48:
                stream.WriteInt48(value, endian);
                break;
            case ScribeFormat.VarUInt32:
                stream.WriteVarUInt32(value);
                break;
            default:
                throw new ScribeSerializationException($"Member '{label}' uses Format.{format}, which is not valid for 'UInt32'.");
        }
    }

    /// <summary>
    /// Reads a <c>uint</c> member honoring <see cref="ScribeFormat"/>.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="endian">The byte order.</param>
    /// <param name="format">The integer packing.</param>
    /// <returns>The decoded value.</returns>
    /// <exception cref="ScribeSerializationException">The packing is unknown or invalid for <c>uint</c>.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the value is complete.</exception>
    /// <exception cref="FormatException">Variable-length data is malformed.</exception>
    public static uint ReadUInt32(IReadContext stream, Endian endian, ScribeFormat format)
    {
        return format switch
        {
            ScribeFormat.Default => stream.ReadUInt32(endian),
            ScribeFormat.UInt24 => stream.ReadUInt24(endian),
            ScribeFormat.UInt48 => (uint)stream.ReadUInt48(endian),
            ScribeFormat.Int48 => (uint)stream.ReadInt48(endian),
            ScribeFormat.VarUInt32 => stream.ReadVarUInt32(),
            _ => throw new ScribeSerializationException($"Unknown Format.{format}."),
        };
    }

    /// <summary>
    /// Writes a <c>long</c> member honoring <see cref="ScribeFormat"/>.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="endian">The byte order.</param>
    /// <param name="format">The integer packing.</param>
    /// <param name="label">The member being written, used in error messages.</param>
    /// <exception cref="ScribeSerializationException">The value does not fit the packing, or the packing is invalid for <c>long</c>.</exception>
    public static void WriteInt64(IWriteContext stream, long value, Endian endian, ScribeFormat format, string label)
    {
        switch (format)
        {
            case ScribeFormat.Default:
                stream.WriteInt64(value, endian);
                break;
            case ScribeFormat.Int48:
                CheckRange(value, -0x800000000000L, 0x7FFFFFFFFFFFL, label);
                stream.WriteInt48(value, endian);
                break;
            case ScribeFormat.UInt48:
                CheckRange(value, 0, 0xFFFFFFFFFFFFL, label);
                stream.WriteUInt48((ulong)value, endian);
                break;
            default:
                throw new ScribeSerializationException($"Member '{label}' uses Format.{format}, which is not valid for 'Int64'.");
        }
    }

    /// <summary>
    /// Reads a <c>long</c> member honoring <see cref="ScribeFormat"/>.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="endian">The byte order.</param>
    /// <param name="format">The integer packing.</param>
    /// <returns>The decoded value.</returns>
    /// <exception cref="ScribeSerializationException">The packing is unknown or invalid for <c>long</c>.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the value is complete.</exception>
    public static long ReadInt64(IReadContext stream, Endian endian, ScribeFormat format)
    {
        return format switch
        {
            ScribeFormat.Default => stream.ReadInt64(endian),
            ScribeFormat.Int48 => stream.ReadInt48(endian),
            ScribeFormat.UInt48 => (long)stream.ReadUInt48(endian),
            _ => throw new ScribeSerializationException($"Unknown Format.{format}."),
        };
    }

    /// <summary>
    /// Writes a <c>ulong</c> member honoring <see cref="ScribeFormat"/>.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="endian">The byte order.</param>
    /// <param name="format">The integer packing.</param>
    /// <param name="label">The member being written, used in error messages.</param>
    /// <exception cref="ScribeSerializationException">The value does not fit the packing, or the packing is invalid for <c>ulong</c>.</exception>
    public static void WriteUInt64(IWriteContext stream, ulong value, Endian endian, ScribeFormat format, string label)
    {
        switch (format)
        {
            case ScribeFormat.Default:
                stream.WriteUInt64(value, endian);
                break;
            case ScribeFormat.UInt48:
                if (value > 0xFFFFFFFFFFFFUL)
                {
                    throw new ScribeSerializationException(
                        $"Member '{label}' value {value} is outside the valid range [0, {0xFFFFFFFFFFFFUL}].");
                }

                stream.WriteUInt48(value, endian);
                break;
            default:
                throw new ScribeSerializationException($"Member '{label}' uses Format.{format}, which is not valid for 'UInt64'.");
        }
    }

    /// <summary>
    /// Reads a <c>ulong</c> member honoring <see cref="ScribeFormat"/>.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="endian">The byte order.</param>
    /// <param name="format">The integer packing.</param>
    /// <returns>The decoded value.</returns>
    /// <exception cref="ScribeSerializationException">The packing is unknown or invalid for <c>ulong</c>.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the value is complete.</exception>
    public static ulong ReadUInt64(IReadContext stream, Endian endian, ScribeFormat format)
    {
        return format switch
        {
            ScribeFormat.Default => stream.ReadUInt64(endian),
            ScribeFormat.UInt48 => stream.ReadUInt48(endian),
            _ => throw new ScribeSerializationException($"Unknown Format.{format}."),
        };
    }

    /// <summary>
    /// Writes a <c>DateTimeOffset</c> member as UTC ticks plus offset minutes.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="endian">The byte order.</param>
    public static void WriteDateTimeOffset(IWriteContext stream, DateTimeOffset value, Endian endian)
    {
        var minutes = (int)(value.Offset.Ticks / TimeSpan.TicksPerMinute);
        stream.WriteInt64(value.UtcTicks, endian);
        stream.WriteInt16((short)minutes, endian);
    }

    /// <summary>
    /// Reads a <c>DateTimeOffset</c> member written by <see cref="WriteDateTimeOffset(IWriteContext, DateTimeOffset, Endian)"/>.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The decoded value.</returns>
    /// <exception cref="ScribeSerializationException">The data is out of range.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the value is complete.</exception>
    public static DateTimeOffset ReadDateTimeOffset(IReadContext stream, Endian endian)
    {
        var utcTicks = stream.ReadInt64(endian);
        var minutes = stream.ReadInt16(endian);
        try
        {
            var offset = TimeSpan.FromMinutes(minutes);
            return new DateTimeOffset(utcTicks + offset.Ticks, offset);
        }
        catch (ArgumentOutOfRangeException ex)
        {
            throw new ScribeSerializationException("DateTimeOffset data is out of range.", ex);
        }
    }

    /// <summary>
    /// Writes a <c>decimal</c> member as four 32-bit words.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="endian">The byte order.</param>
    public static void WriteDecimal(IWriteContext stream, decimal value, Endian endian)
    {
        foreach (var bits in decimal.GetBits(value))
        {
            stream.WriteInt32(bits, endian);
        }
    }

    /// <summary>
    /// Reads a <c>decimal</c> member written by <see cref="WriteDecimal(IWriteContext, decimal, Endian)"/>.
    /// </summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The decoded value.</returns>
    /// <exception cref="ScribeSerializationException">The data is malformed.</exception>
    /// <exception cref="EndOfStreamException">The stream ends before the value is complete.</exception>
    public static decimal ReadDecimal(IReadContext stream, Endian endian)
    {
        var bits = new int[4];
        for (var i = 0; i < bits.Length; i++)
        {
            bits[i] = stream.ReadInt32(endian);
        }

        try
        {
            return new decimal(bits);
        }
        catch (ArgumentException ex)
        {
            throw new ScribeSerializationException("Decimal data is malformed.", ex);
        }
    }
}
