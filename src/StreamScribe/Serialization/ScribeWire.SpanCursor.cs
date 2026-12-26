using StreamScribe.Stream;
using StreamScribe.Stream.Generic;
using System.Buffers.Binary;

namespace StreamScribe.Serialization;

/// <summary>
/// Span-cursor overloads of the <see cref="ScribeWire"/> operations: same
/// signatures with <c>ref <see cref="ScribeSpanWriter"/></c> /
/// <c>ref <see cref="ScribeSpanReader"/></c> instead of the context
/// interfaces. Default-format fixed-size primitives are encoded directly on
/// the cursor; every other format and operation adapts through the existing
/// context-based implementation over the remaining span, so bytes and error
/// behavior are identical by construction.
/// </summary>
public static partial class ScribeWire
{
    /// <summary>Span-cursor variant of <see cref="WriteInt32(IWriteContext, int, Endian, ScribeFormat, string)"/>.</summary>
    public static void WriteInt32(ref ScribeSpanWriter writer, int value, Endian endian, ScribeFormat format, string label)
    {
        if (format == ScribeFormat.Default)
        {
            var span = writer.WritableSlice(sizeof(int));
            if (endian == Endian.Big)
            {
                BinaryPrimitives.WriteInt32BigEndian(span, value);
            }
            else
            {
                BinaryPrimitives.WriteInt32LittleEndian(span, value);
            }
        }
        else
        {
            ScribeSpanCursorIO.WithWriter(ref writer, ctx => WriteInt32(ctx, value, endian, format, label));
        }
    }

    /// <summary>Span-cursor variant of <see cref="ReadInt32(IReadContext, Endian, ScribeFormat)"/>.</summary>
    public static int ReadInt32(ref ScribeSpanReader reader, Endian endian, ScribeFormat format)
    {
        if (format == ScribeFormat.Default)
        {
            var span = reader.ReadSlice(sizeof(int));
            return endian == Endian.Big
                ? BinaryPrimitives.ReadInt32BigEndian(span)
                : BinaryPrimitives.ReadInt32LittleEndian(span);
        }

        return ScribeSpanCursorIO.WithReader(ref reader, ctx => ReadInt32(ctx, endian, format));
    }

    /// <summary>Span-cursor variant of <see cref="WriteUInt32(IWriteContext, uint, Endian, ScribeFormat, string)"/>.</summary>
    public static void WriteUInt32(ref ScribeSpanWriter writer, uint value, Endian endian, ScribeFormat format, string label)
    {
        if (format == ScribeFormat.Default)
        {
            var span = writer.WritableSlice(sizeof(uint));
            if (endian == Endian.Big)
            {
                BinaryPrimitives.WriteUInt32BigEndian(span, value);
            }
            else
            {
                BinaryPrimitives.WriteUInt32LittleEndian(span, value);
            }
        }
        else
        {
            ScribeSpanCursorIO.WithWriter(ref writer, ctx => WriteUInt32(ctx, value, endian, format, label));
        }
    }

    /// <summary>Span-cursor variant of <see cref="ReadUInt32(IReadContext, Endian, ScribeFormat)"/>.</summary>
    public static uint ReadUInt32(ref ScribeSpanReader reader, Endian endian, ScribeFormat format)
    {
        if (format == ScribeFormat.Default)
        {
            var span = reader.ReadSlice(sizeof(uint));
            return endian == Endian.Big
                ? BinaryPrimitives.ReadUInt32BigEndian(span)
                : BinaryPrimitives.ReadUInt32LittleEndian(span);
        }

        return ScribeSpanCursorIO.WithReader(ref reader, ctx => ReadUInt32(ctx, endian, format));
    }

    /// <summary>Span-cursor variant of <see cref="WriteInt64(IWriteContext, long, Endian, ScribeFormat, string)"/>.</summary>
    public static void WriteInt64(ref ScribeSpanWriter writer, long value, Endian endian, ScribeFormat format, string label)
    {
        if (format == ScribeFormat.Default)
        {
            var span = writer.WritableSlice(sizeof(long));
            if (endian == Endian.Big)
            {
                BinaryPrimitives.WriteInt64BigEndian(span, value);
            }
            else
            {
                BinaryPrimitives.WriteInt64LittleEndian(span, value);
            }
        }
        else
        {
            ScribeSpanCursorIO.WithWriter(ref writer, ctx => WriteInt64(ctx, value, endian, format, label));
        }
    }

    /// <summary>Span-cursor variant of <see cref="ReadInt64(IReadContext, Endian, ScribeFormat)"/>.</summary>
    public static long ReadInt64(ref ScribeSpanReader reader, Endian endian, ScribeFormat format)
    {
        if (format == ScribeFormat.Default)
        {
            var span = reader.ReadSlice(sizeof(long));
            return endian == Endian.Big
                ? BinaryPrimitives.ReadInt64BigEndian(span)
                : BinaryPrimitives.ReadInt64LittleEndian(span);
        }

        return ScribeSpanCursorIO.WithReader(ref reader, ctx => ReadInt64(ctx, endian, format));
    }

    /// <summary>Span-cursor variant of <see cref="WriteUInt64(IWriteContext, ulong, Endian, ScribeFormat, string)"/>.</summary>
    public static void WriteUInt64(ref ScribeSpanWriter writer, ulong value, Endian endian, ScribeFormat format, string label)
    {
        if (format == ScribeFormat.Default)
        {
            var span = writer.WritableSlice(sizeof(ulong));
            if (endian == Endian.Big)
            {
                BinaryPrimitives.WriteUInt64BigEndian(span, value);
            }
            else
            {
                BinaryPrimitives.WriteUInt64LittleEndian(span, value);
            }
        }
        else
        {
            ScribeSpanCursorIO.WithWriter(ref writer, ctx => WriteUInt64(ctx, value, endian, format, label));
        }
    }

    /// <summary>Span-cursor variant of <see cref="ReadUInt64(IReadContext, Endian, ScribeFormat)"/>.</summary>
    public static ulong ReadUInt64(ref ScribeSpanReader reader, Endian endian, ScribeFormat format)
    {
        if (format == ScribeFormat.Default)
        {
            var span = reader.ReadSlice(sizeof(ulong));
            return endian == Endian.Big
                ? BinaryPrimitives.ReadUInt64BigEndian(span)
                : BinaryPrimitives.ReadUInt64LittleEndian(span);
        }

        return ScribeSpanCursorIO.WithReader(ref reader, ctx => ReadUInt64(ctx, endian, format));
    }

    /// <summary>Span-cursor variant of <see cref="WriteDateTimeOffset(IWriteContext, DateTimeOffset, Endian)"/>.</summary>
    public static void WriteDateTimeOffset(ref ScribeSpanWriter writer, DateTimeOffset value, Endian endian)
    {
        var minutes = (int)(value.Offset.Ticks / TimeSpan.TicksPerMinute);
        ScribeExtensions.WriteInt64(ref writer, value.UtcTicks, endian);
        ScribeExtensions.WriteInt16(ref writer, (short)minutes, endian);
    }

    /// <summary>Span-cursor variant of <see cref="ReadDateTimeOffset(IReadContext, Endian)"/>.</summary>
    public static DateTimeOffset ReadDateTimeOffset(ref ScribeSpanReader reader, Endian endian)
    {
        var utcTicks = ScribeExtensions.ReadInt64(ref reader, endian);
        var minutes = ScribeExtensions.ReadInt16(ref reader, endian);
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

    /// <summary>Span-cursor variant of <see cref="WriteDecimal(IWriteContext, decimal, Endian)"/>.</summary>
    public static void WriteDecimal(ref ScribeSpanWriter writer, decimal value, Endian endian)
    {
        foreach (var bits in decimal.GetBits(value))
        {
            ScribeExtensions.WriteInt32(ref writer, bits, endian);
        }
    }

    /// <summary>Span-cursor variant of <see cref="ReadDecimal(IReadContext, Endian)"/>.</summary>
    public static decimal ReadDecimal(ref ScribeSpanReader reader, Endian endian)
    {
        var bits = new int[4];
        for (var i = 0; i < bits.Length; i++)
        {
            bits[i] = ScribeExtensions.ReadInt32(ref reader, endian);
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

    /// <summary>Span-cursor variant of <see cref="WriteString(IWriteContext, string, Endian, ScribeLengthPrefix, int, ScribeTextEncoding, int, string)"/>.</summary>
    public static void WriteString(ref ScribeSpanWriter writer, string? value, Endian endian, ScribeLengthPrefix prefix, int fixedLength, ScribeTextEncoding encoding, int expectedCount, string label)
        => ScribeSpanCursorIO.WithWriter(ref writer, ctx => WriteString(ctx, value, endian, prefix, fixedLength, encoding, expectedCount, label));

    /// <summary>Span-cursor variant of <see cref="ReadString(IReadContext, Endian, ScribeLengthPrefix, int, ScribeTextEncoding, ScribeSerializerOptions, int, string)"/>.</summary>
    public static string ReadString(ref ScribeSpanReader reader, Endian endian, ScribeLengthPrefix prefix, int fixedLength, ScribeTextEncoding encoding, ScribeSerializerOptions? options, int countFrom, string label)
        => ScribeSpanCursorIO.WithReader(ref reader, ctx => ReadString(ctx, endian, prefix, fixedLength, encoding, options, countFrom, label));

    /// <summary>Span-cursor variant of <see cref="WriteStringElement(IWriteContext, string, Endian, ScribeLengthPrefix, ScribeTextEncoding, string)"/>.</summary>
    public static void WriteStringElement(ref ScribeSpanWriter writer, string? value, Endian endian, ScribeLengthPrefix prefix, ScribeTextEncoding encoding, string label)
        => ScribeSpanCursorIO.WithWriter(ref writer, ctx => WriteStringElement(ctx, value, endian, prefix, encoding, label));

    /// <summary>Span-cursor variant of <see cref="ReadStringElement(IReadContext, Endian, ScribeLengthPrefix, ScribeTextEncoding, ScribeSerializerOptions, string)"/>.</summary>
    public static string ReadStringElement(ref ScribeSpanReader reader, Endian endian, ScribeLengthPrefix prefix, ScribeTextEncoding encoding, ScribeSerializerOptions? options, string label)
        => ScribeSpanCursorIO.WithReader(ref reader, ctx => ReadStringElement(ctx, endian, prefix, encoding, options, label));

    /// <summary>Span-cursor variant of <see cref="WriteBytes(IWriteContext, byte[], Endian, ScribeLengthPrefix, int, int, string)"/>.</summary>
    public static void WriteBytes(ref ScribeSpanWriter writer, byte[]? value, Endian endian, ScribeLengthPrefix prefix, int fixedLength, int expectedCount, string label)
        => ScribeSpanCursorIO.WithWriter(ref writer, ctx => WriteBytes(ctx, value, endian, prefix, fixedLength, expectedCount, label));

    /// <summary>Span-cursor variant of <see cref="ReadBytes(IReadContext, Endian, ScribeLengthPrefix, int, ScribeSerializerOptions, int, string)"/>.</summary>
    public static byte[] ReadBytes(ref ScribeSpanReader reader, Endian endian, ScribeLengthPrefix prefix, int fixedLength, ScribeSerializerOptions? options, int countFrom, string label)
        => ScribeSpanCursorIO.WithReader(ref reader, ctx => ReadBytes(ctx, endian, prefix, fixedLength, options, countFrom, label));

    /// <summary>Span-cursor variant of <see cref="WriteCountPrefix(IWriteContext, int, ScribeLengthPrefix, Endian, string)"/>.</summary>
    public static void WriteCountPrefix(ref ScribeSpanWriter writer, int count, ScribeLengthPrefix prefix, Endian endian, string label)
        => ScribeSpanCursorIO.WithWriter(ref writer, ctx => WriteCountPrefix(ctx, count, prefix, endian, label));

    /// <summary>Span-cursor variant of <see cref="ReadCountPrefix(IReadContext, ScribeLengthPrefix, Endian, ScribeSerializerOptions, string)"/>.</summary>
    public static int ReadCountPrefix(ref ScribeSpanReader reader, ScribeLengthPrefix prefix, Endian endian, ScribeSerializerOptions? options, string label)
        => ScribeSpanCursorIO.WithReader(ref reader, ctx => ReadCountPrefix(ctx, prefix, endian, options, label));

    /// <summary>Span-cursor variant of <see cref="WriteConverted(IWriteContext, object, Endian, Type, Type, string)"/>.</summary>
    public static void WriteConverted(ref ScribeSpanWriter writer, object? value, Endian endian, Type converterType, Type memberType, string label)
        => ScribeSpanCursorIO.WithWriter(ref writer, ctx => WriteConverted(ctx, value, endian, converterType, memberType, label));

    /// <summary>Span-cursor variant of <see cref="ReadConverted(IReadContext, Endian, Type, Type, string)"/>.</summary>
    public static object? ReadConverted(ref ScribeSpanReader reader, Endian endian, Type converterType, Type memberType, string label)
        => ScribeSpanCursorIO.WithReader(ref reader, ctx => ReadConverted(ctx, endian, converterType, memberType, label));

    /// <summary>Span-cursor variant of <see cref="WriteConvertedNamed(IWriteContext, object, Endian, string, Type, string, ScribeFieldAttribute)"/>.</summary>
    public static void WriteConvertedNamed(ref ScribeSpanWriter writer, object? value, Endian endian, string converterName, Type memberType, string label, ScribeFieldAttribute field)
        => ScribeSpanCursorIO.WithWriter(ref writer, ctx => WriteConvertedNamed(ctx, value, endian, converterName, memberType, label, field));

    /// <summary>Span-cursor variant of <see cref="ReadConvertedNamed(IReadContext, Endian, string, Type, string, ScribeFieldAttribute)"/>.</summary>
    public static object? ReadConvertedNamed(ref ScribeSpanReader reader, Endian endian, string converterName, Type memberType, string label, ScribeFieldAttribute field)
        => ScribeSpanCursorIO.WithReader(ref reader, ctx => ReadConvertedNamed(ctx, endian, converterName, memberType, label, field));

    /// <summary>Span-cursor variant of <see cref="WriteBitUnit(IWriteContext, ulong, int, Endian)"/>.</summary>
    public static void WriteBitUnit(ref ScribeSpanWriter writer, ulong value, int storageBits, Endian endian)
        => ScribeSpanCursorIO.WithWriter(ref writer, ctx => WriteBitUnit(ctx, value, storageBits, endian));

    /// <summary>Span-cursor variant of <see cref="ReadBitUnit(IReadContext, int, Endian)"/>.</summary>
    public static ulong ReadBitUnit(ref ScribeSpanReader reader, int storageBits, Endian endian)
        => ScribeSpanCursorIO.WithReader(ref reader, ctx => ReadBitUnit(ctx, storageBits, endian));

    /// <summary>Span-cursor variant of <see cref="WriteInt32Array(IWriteContext, ReadOnlySpan{int}, Endian)"/>.</summary>
    public static void WriteInt32Array(ref ScribeSpanWriter writer, ReadOnlySpan<int> values, Endian endian)
    {
        var copy = values.ToArray();
        ScribeSpanCursorIO.WithWriter(ref writer, ctx => WriteInt32Array(ctx, copy, endian));
    }

    /// <summary>Span-cursor variant of <see cref="WriteUInt32Array(IWriteContext, ReadOnlySpan{uint}, Endian)"/>.</summary>
    public static void WriteUInt32Array(ref ScribeSpanWriter writer, ReadOnlySpan<uint> values, Endian endian)
    {
        var copy = values.ToArray();
        ScribeSpanCursorIO.WithWriter(ref writer, ctx => WriteUInt32Array(ctx, copy, endian));
    }

    /// <summary>Span-cursor variant of <see cref="WriteInt64Array(IWriteContext, ReadOnlySpan{long}, Endian)"/>.</summary>
    public static void WriteInt64Array(ref ScribeSpanWriter writer, ReadOnlySpan<long> values, Endian endian)
    {
        var copy = values.ToArray();
        ScribeSpanCursorIO.WithWriter(ref writer, ctx => WriteInt64Array(ctx, copy, endian));
    }

    /// <summary>Span-cursor variant of <see cref="WriteUInt64Array(IWriteContext, ReadOnlySpan{ulong}, Endian)"/>.</summary>
    public static void WriteUInt64Array(ref ScribeSpanWriter writer, ReadOnlySpan<ulong> values, Endian endian)
    {
        var copy = values.ToArray();
        ScribeSpanCursorIO.WithWriter(ref writer, ctx => WriteUInt64Array(ctx, copy, endian));
    }

    /// <summary>Span-cursor variant of <see cref="WriteInt16Array(IWriteContext, ReadOnlySpan{short}, Endian)"/>.</summary>
    public static void WriteInt16Array(ref ScribeSpanWriter writer, ReadOnlySpan<short> values, Endian endian)
    {
        var copy = values.ToArray();
        ScribeSpanCursorIO.WithWriter(ref writer, ctx => WriteInt16Array(ctx, copy, endian));
    }

    /// <summary>Span-cursor variant of <see cref="WriteUInt16Array(IWriteContext, ReadOnlySpan{ushort}, Endian)"/>.</summary>
    public static void WriteUInt16Array(ref ScribeSpanWriter writer, ReadOnlySpan<ushort> values, Endian endian)
    {
        var copy = values.ToArray();
        ScribeSpanCursorIO.WithWriter(ref writer, ctx => WriteUInt16Array(ctx, copy, endian));
    }

    /// <summary>Span-cursor variant of <see cref="WriteSingleArray(IWriteContext, ReadOnlySpan{float}, Endian)"/>.</summary>
    public static void WriteSingleArray(ref ScribeSpanWriter writer, ReadOnlySpan<float> values, Endian endian)
    {
        var copy = values.ToArray();
        ScribeSpanCursorIO.WithWriter(ref writer, ctx => WriteSingleArray(ctx, copy, endian));
    }

    /// <summary>Span-cursor variant of <see cref="WriteDoubleArray(IWriteContext, ReadOnlySpan{double}, Endian)"/>.</summary>
    public static void WriteDoubleArray(ref ScribeSpanWriter writer, ReadOnlySpan<double> values, Endian endian)
    {
        var copy = values.ToArray();
        ScribeSpanCursorIO.WithWriter(ref writer, ctx => WriteDoubleArray(ctx, copy, endian));
    }

    /// <summary>Span-cursor variant of <see cref="WriteBooleanArray(IWriteContext, ReadOnlySpan{bool})"/>.</summary>
    public static void WriteBooleanArray(ref ScribeSpanWriter writer, ReadOnlySpan<bool> values)
    {
        var copy = values.ToArray();
        ScribeSpanCursorIO.WithWriter(ref writer, ctx => WriteBooleanArray(ctx, copy));
    }

    /// <summary>Span-cursor variant of <see cref="WriteSByteArray(IWriteContext, ReadOnlySpan{sbyte})"/>.</summary>
    public static void WriteSByteArray(ref ScribeSpanWriter writer, ReadOnlySpan<sbyte> values)
    {
        var copy = values.ToArray();
        ScribeSpanCursorIO.WithWriter(ref writer, ctx => WriteSByteArray(ctx, copy));
    }

    /// <summary>Span-cursor variant of <see cref="WriteByteElements(IWriteContext, ReadOnlySpan{byte})"/>.</summary>
    public static void WriteByteElements(ref ScribeSpanWriter writer, ReadOnlySpan<byte> values)
    {
        var copy = values.ToArray();
        ScribeSpanCursorIO.WithWriter(ref writer, ctx => WriteByteElements(ctx, copy));
    }

    /// <summary>Span-cursor variant of <see cref="ReadInt32Array(IReadContext, int, Endian)"/>.</summary>
    public static int[] ReadInt32Array(ref ScribeSpanReader reader, int count, Endian endian)
        => ScribeSpanCursorIO.WithReader(ref reader, ctx => ReadInt32Array(ctx, count, endian));

    /// <summary>Span-cursor variant of <see cref="ReadUInt32Array(IReadContext, int, Endian)"/>.</summary>
    public static uint[] ReadUInt32Array(ref ScribeSpanReader reader, int count, Endian endian)
        => ScribeSpanCursorIO.WithReader(ref reader, ctx => ReadUInt32Array(ctx, count, endian));

    /// <summary>Span-cursor variant of <see cref="ReadInt64Array(IReadContext, int, Endian)"/>.</summary>
    public static long[] ReadInt64Array(ref ScribeSpanReader reader, int count, Endian endian)
        => ScribeSpanCursorIO.WithReader(ref reader, ctx => ReadInt64Array(ctx, count, endian));

    /// <summary>Span-cursor variant of <see cref="ReadUInt64Array(IReadContext, int, Endian)"/>.</summary>
    public static ulong[] ReadUInt64Array(ref ScribeSpanReader reader, int count, Endian endian)
        => ScribeSpanCursorIO.WithReader(ref reader, ctx => ReadUInt64Array(ctx, count, endian));

    /// <summary>Span-cursor variant of <see cref="ReadInt16Array(IReadContext, int, Endian)"/>.</summary>
    public static short[] ReadInt16Array(ref ScribeSpanReader reader, int count, Endian endian)
        => ScribeSpanCursorIO.WithReader(ref reader, ctx => ReadInt16Array(ctx, count, endian));

    /// <summary>Span-cursor variant of <see cref="ReadUInt16Array(IReadContext, int, Endian)"/>.</summary>
    public static ushort[] ReadUInt16Array(ref ScribeSpanReader reader, int count, Endian endian)
        => ScribeSpanCursorIO.WithReader(ref reader, ctx => ReadUInt16Array(ctx, count, endian));

    /// <summary>Span-cursor variant of <see cref="ReadSingleArray(IReadContext, int, Endian)"/>.</summary>
    public static float[] ReadSingleArray(ref ScribeSpanReader reader, int count, Endian endian)
        => ScribeSpanCursorIO.WithReader(ref reader, ctx => ReadSingleArray(ctx, count, endian));

    /// <summary>Span-cursor variant of <see cref="ReadDoubleArray(IReadContext, int, Endian)"/>.</summary>
    public static double[] ReadDoubleArray(ref ScribeSpanReader reader, int count, Endian endian)
        => ScribeSpanCursorIO.WithReader(ref reader, ctx => ReadDoubleArray(ctx, count, endian));

    /// <summary>Span-cursor variant of <see cref="ReadBooleanArray(IReadContext, int)"/>.</summary>
    public static bool[] ReadBooleanArray(ref ScribeSpanReader reader, int count)
        => ScribeSpanCursorIO.WithReader(ref reader, ctx => ReadBooleanArray(ctx, count));

    /// <summary>Span-cursor variant of <see cref="ReadSByteArray(IReadContext, int)"/>.</summary>
    public static sbyte[] ReadSByteArray(ref ScribeSpanReader reader, int count)
        => ScribeSpanCursorIO.WithReader(ref reader, ctx => ReadSByteArray(ctx, count));

    /// <summary>Span-cursor variant of <see cref="ReadByteElements(IReadContext, int)"/>.</summary>
    public static byte[] ReadByteElements(ref ScribeSpanReader reader, int count)
        => ScribeSpanCursorIO.WithReader(ref reader, ctx => ReadByteElements(ctx, count));
}
