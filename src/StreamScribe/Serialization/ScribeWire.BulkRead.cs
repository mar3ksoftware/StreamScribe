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
    /// <summary>Reads <see cref="int"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="count">The element count.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The decoded elements.</returns>
    public static int[] ReadInt32Array(IReadContext stream, int count, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        var result = new int[count];
        if (count == 0) return result;
        if (stream is MemoryReadContext memory)
        {
            var span = memory.ReadSpanExact(count * sizeof(int));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(i * sizeof(int)));
            }
            else
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadInt32BigEndian(span.Slice(i * sizeof(int)));
            }

            return result;
        }

        for (var i = 0; i < count; i++) result[i] = stream.ReadInt32(endian);
        return result;
    }

    /// <summary>Reads <see cref="uint"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="count">The element count.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The decoded elements.</returns>
    public static uint[] ReadUInt32Array(IReadContext stream, int count, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        var result = new uint[count];
        if (count == 0) return result;
        if (stream is MemoryReadContext memory)
        {
            var span = memory.ReadSpanExact(count * sizeof(uint));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(i * sizeof(uint)));
            }
            else
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(i * sizeof(uint)));
            }

            return result;
        }

        for (var i = 0; i < count; i++) result[i] = stream.ReadUInt32(endian);
        return result;
    }

    /// <summary>Reads <see cref="long"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="count">The element count.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The decoded elements.</returns>
    public static long[] ReadInt64Array(IReadContext stream, int count, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        var result = new long[count];
        if (count == 0) return result;
        if (stream is MemoryReadContext memory)
        {
            var span = memory.ReadSpanExact(count * sizeof(long));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadInt64LittleEndian(span.Slice(i * sizeof(long)));
            }
            else
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadInt64BigEndian(span.Slice(i * sizeof(long)));
            }

            return result;
        }

        for (var i = 0; i < count; i++) result[i] = stream.ReadInt64(endian);
        return result;
    }

    /// <summary>Reads <see cref="ulong"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="count">The element count.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The decoded elements.</returns>
    public static ulong[] ReadUInt64Array(IReadContext stream, int count, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        var result = new ulong[count];
        if (count == 0) return result;
        if (stream is MemoryReadContext memory)
        {
            var span = memory.ReadSpanExact(count * sizeof(ulong));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadUInt64LittleEndian(span.Slice(i * sizeof(ulong)));
            }
            else
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadUInt64BigEndian(span.Slice(i * sizeof(ulong)));
            }

            return result;
        }

        for (var i = 0; i < count; i++) result[i] = stream.ReadUInt64(endian);
        return result;
    }

    /// <summary>Reads <see cref="short"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="count">The element count.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The decoded elements.</returns>
    public static short[] ReadInt16Array(IReadContext stream, int count, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        var result = new short[count];
        if (count == 0) return result;
        if (stream is MemoryReadContext memory)
        {
            var span = memory.ReadSpanExact(count * sizeof(short));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadInt16LittleEndian(span.Slice(i * sizeof(short)));
            }
            else
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadInt16BigEndian(span.Slice(i * sizeof(short)));
            }

            return result;
        }

        for (var i = 0; i < count; i++) result[i] = stream.ReadInt16(endian);
        return result;
    }

    /// <summary>Reads <see cref="ushort"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="count">The element count.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The decoded elements.</returns>
    public static ushort[] ReadUInt16Array(IReadContext stream, int count, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        var result = new ushort[count];
        if (count == 0) return result;
        if (stream is MemoryReadContext memory)
        {
            var span = memory.ReadSpanExact(count * sizeof(ushort));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(i * sizeof(ushort)));
            }
            else
            {
                for (var i = 0; i < count; i++) result[i] = BinaryPrimitives.ReadUInt16BigEndian(span.Slice(i * sizeof(ushort)));
            }

            return result;
        }

        for (var i = 0; i < count; i++) result[i] = stream.ReadUInt16(endian);
        return result;
    }

    /// <summary>Reads <see cref="float"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="count">The element count.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The decoded elements.</returns>
    public static float[] ReadSingleArray(IReadContext stream, int count, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        var result = new float[count];
        if (count == 0) return result;
        if (stream is MemoryReadContext memory)
        {
            var span = memory.ReadSpanExact(count * sizeof(float));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < count; i++) result[i] = ScribeFloatPrimitives.ReadSingleLittleEndian(span.Slice(i * sizeof(float)));
            }
            else
            {
                for (var i = 0; i < count; i++) result[i] = ScribeFloatPrimitives.ReadSingleBigEndian(span.Slice(i * sizeof(float)));
            }

            return result;
        }

        for (var i = 0; i < count; i++) result[i] = stream.ReadSingle(endian);
        return result;
    }

    /// <summary>Reads <see cref="double"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="count">The element count.</param>
    /// <param name="endian">The byte order.</param>
    /// <returns>The decoded elements.</returns>
    public static double[] ReadDoubleArray(IReadContext stream, int count, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        var result = new double[count];
        if (count == 0) return result;
        if (stream is MemoryReadContext memory)
        {
            var span = memory.ReadSpanExact(count * sizeof(double));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < count; i++) result[i] = ScribeFloatPrimitives.ReadDoubleLittleEndian(span.Slice(i * sizeof(double)));
            }
            else
            {
                for (var i = 0; i < count; i++) result[i] = ScribeFloatPrimitives.ReadDoubleBigEndian(span.Slice(i * sizeof(double)));
            }

            return result;
        }

        for (var i = 0; i < count; i++) result[i] = stream.ReadDouble(endian);
        return result;
    }

    /// <summary>Reads <see cref="bool"/> elements (one byte each) with no per-element framing.</summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="count">The element count.</param>
    /// <returns>The decoded elements.</returns>
    public static bool[] ReadBooleanArray(IReadContext stream, int count)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        var result = new bool[count];
        if (count == 0) return result;
        if (stream is MemoryReadContext memory)
        {
            var span = memory.ReadSpanExact(count);
            for (var i = 0; i < count; i++) result[i] = span[i] != 0;
            return result;
        }

        for (var i = 0; i < count; i++) result[i] = stream.ReadBoolean();
        return result;
    }

    /// <summary>Reads <see cref="sbyte"/> elements (one byte each) with no per-element framing.</summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="count">The element count.</param>
    /// <returns>The decoded elements.</returns>
    public static sbyte[] ReadSByteArray(IReadContext stream, int count)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        if (count == 0) return [];
        if (stream is MemoryReadContext memory)
        {
            return MemoryMarshal.Cast<byte, sbyte>(memory.ReadSpanExact(count)).ToArray();
        }

        var result = new sbyte[count];
        for (var i = 0; i < count; i++) result[i] = stream.ReadInt8();
        return result;
    }

    /// <summary>Reads <see cref="byte"/> elements with no per-element framing.</summary>
    /// <param name="stream">The stream to read from.</param>
    /// <param name="count">The element count.</param>
    /// <returns>The decoded elements.</returns>
    public static byte[] ReadByteElements(IReadContext stream, int count)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        if (count == 0) return [];
        if (stream is MemoryReadContext memory)
        {
            return memory.ReadSpanExact(count).ToArray();
        }

        return stream.ReadBytes(count).ToArray();
    }
}
