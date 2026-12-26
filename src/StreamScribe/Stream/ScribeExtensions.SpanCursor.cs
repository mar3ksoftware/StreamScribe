using StreamScribe.Serialization;
using StreamScribe.Stream.Generic;
using System.Buffers.Binary;

namespace StreamScribe.Stream;

/// <summary>
/// Span-cursor overloads of the primitive <see cref="ScribeExtensions"/>
/// operations used by source-generated code: fixed-size endian primitives
/// are encoded directly on the cursor; the remaining operations (half,
/// guid, UTC timestamps, padding, skipping) adapt through the existing
/// context-based implementations over the remaining span.
/// </summary>
public static partial class ScribeExtensions
{
    /// <summary>Span-cursor variant of <see cref="WriteBoolean(IWriteContext, bool)"/>.</summary>
    public static void WriteBoolean(ref ScribeSpanWriter writer, bool value)
        => writer.WriteUInt8(value ? (byte)1 : (byte)0);

    /// <summary>Span-cursor variant of <see cref="ReadBoolean(IReadContext)"/>.</summary>
    public static bool ReadBoolean(ref ScribeSpanReader reader)
        => reader.ReadUInt8() != 0;

    /// <summary>Span-cursor variant of <see cref="WriteInt16(IWriteContext, short, Endian)"/>.</summary>
    public static void WriteInt16(ref ScribeSpanWriter writer, short value, Endian endian)
    {
        var span = writer.WritableSlice(sizeof(short));
        if (endian == Endian.Big)
        {
            BinaryPrimitives.WriteInt16BigEndian(span, value);
        }
        else
        {
            BinaryPrimitives.WriteInt16LittleEndian(span, value);
        }
    }

    /// <summary>Span-cursor variant of <see cref="ReadInt16(IReadContext, Endian)"/>.</summary>
    public static short ReadInt16(ref ScribeSpanReader reader, Endian endian)
    {
        var span = reader.ReadSlice(sizeof(short));
        return endian == Endian.Big
            ? BinaryPrimitives.ReadInt16BigEndian(span)
            : BinaryPrimitives.ReadInt16LittleEndian(span);
    }

    /// <summary>Span-cursor variant of <see cref="WriteUInt16(IWriteContext, ushort, Endian)"/>.</summary>
    public static void WriteUInt16(ref ScribeSpanWriter writer, ushort value, Endian endian)
    {
        var span = writer.WritableSlice(sizeof(ushort));
        if (endian == Endian.Big)
        {
            BinaryPrimitives.WriteUInt16BigEndian(span, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt16LittleEndian(span, value);
        }
    }

    /// <summary>Span-cursor variant of <see cref="ReadUInt16(IReadContext, Endian)"/>.</summary>
    public static ushort ReadUInt16(ref ScribeSpanReader reader, Endian endian)
    {
        var span = reader.ReadSlice(sizeof(ushort));
        return endian == Endian.Big
            ? BinaryPrimitives.ReadUInt16BigEndian(span)
            : BinaryPrimitives.ReadUInt16LittleEndian(span);
    }

    /// <summary>Span-cursor variant of <see cref="WriteInt32(IWriteContext, int, Endian)"/>.</summary>
    public static void WriteInt32(ref ScribeSpanWriter writer, int value, Endian endian)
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

    /// <summary>Span-cursor variant of <see cref="ReadInt32(IReadContext, Endian)"/>.</summary>
    public static int ReadInt32(ref ScribeSpanReader reader, Endian endian)
    {
        var span = reader.ReadSlice(sizeof(int));
        return endian == Endian.Big
            ? BinaryPrimitives.ReadInt32BigEndian(span)
            : BinaryPrimitives.ReadInt32LittleEndian(span);
    }

    /// <summary>Span-cursor variant of <see cref="WriteInt64(IWriteContext, long, Endian)"/>.</summary>
    public static void WriteInt64(ref ScribeSpanWriter writer, long value, Endian endian)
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

    /// <summary>Span-cursor variant of <see cref="ReadInt64(IReadContext, Endian)"/>.</summary>
    public static long ReadInt64(ref ScribeSpanReader reader, Endian endian)
    {
        var span = reader.ReadSlice(sizeof(long));
        return endian == Endian.Big
            ? BinaryPrimitives.ReadInt64BigEndian(span)
            : BinaryPrimitives.ReadInt64LittleEndian(span);
    }

    /// <summary>Span-cursor variant of <see cref="WriteSingle(IWriteContext, float, Endian)"/>.</summary>
    public static void WriteSingle(ref ScribeSpanWriter writer, float value, Endian endian)
    {
        var span = writer.WritableSlice(sizeof(float));
        if (endian == Endian.Big)
        {
            ScribeFloatPrimitives.WriteSingleBigEndian(span, value);
        }
        else
        {
            ScribeFloatPrimitives.WriteSingleLittleEndian(span, value);
        }
    }

    /// <summary>Span-cursor variant of <see cref="ReadSingle(IReadContext, Endian)"/>.</summary>
    public static float ReadSingle(ref ScribeSpanReader reader, Endian endian)
    {
        var span = reader.ReadSlice(sizeof(float));
        return endian == Endian.Big
            ? ScribeFloatPrimitives.ReadSingleBigEndian(span)
            : ScribeFloatPrimitives.ReadSingleLittleEndian(span);
    }

    /// <summary>Span-cursor variant of <see cref="WriteDouble(IWriteContext, double, Endian)"/>.</summary>
    public static void WriteDouble(ref ScribeSpanWriter writer, double value, Endian endian)
    {
        var span = writer.WritableSlice(sizeof(double));
        if (endian == Endian.Big)
        {
            ScribeFloatPrimitives.WriteDoubleBigEndian(span, value);
        }
        else
        {
            ScribeFloatPrimitives.WriteDoubleLittleEndian(span, value);
        }
    }

    /// <summary>Span-cursor variant of <see cref="ReadDouble(IReadContext, Endian)"/>.</summary>
    public static double ReadDouble(ref ScribeSpanReader reader, Endian endian)
    {
        var span = reader.ReadSlice(sizeof(double));
        return endian == Endian.Big
            ? ScribeFloatPrimitives.ReadDoubleBigEndian(span)
            : ScribeFloatPrimitives.ReadDoubleLittleEndian(span);
    }

#if !STREAMSCRIBE_NETSTANDARD21
    /// <summary>Span-cursor variant of <see cref="WriteHalf(IWriteContext, Half, Endian)"/>.</summary>
    public static void WriteHalf(ref ScribeSpanWriter writer, Half value, Endian endian = Endian.Little)
        => ScribeSpanCursorIO.WithWriter(ref writer, ctx => WriteHalf(ctx, value, endian));

    /// <summary>Span-cursor variant of <see cref="ReadHalf(IReadContext, Endian)"/>.</summary>
    public static Half ReadHalf(ref ScribeSpanReader reader, Endian endian = Endian.Little)
        => ScribeSpanCursorIO.WithReader(ref reader, ctx => ReadHalf(ctx, endian));
#endif

    /// <summary>Span-cursor variant of <see cref="WriteGuid(IWriteContext, Guid)"/>.</summary>
    public static void WriteGuid(ref ScribeSpanWriter writer, Guid value)
        => ScribeSpanCursorIO.WithWriter(ref writer, ctx => WriteGuid(ctx, value));

    /// <summary>Span-cursor variant of <see cref="ReadGuid(IReadContext)"/>.</summary>
    public static Guid ReadGuid(ref ScribeSpanReader reader)
        => ScribeSpanCursorIO.WithReader(ref reader, ctx => ReadGuid(ctx));

    /// <summary>Span-cursor variant of <see cref="WriteDateTimeUtc(IWriteContext, DateTime, Endian)"/>.</summary>
    public static void WriteDateTimeUtc(ref ScribeSpanWriter writer, DateTime value, Endian endian = Endian.Little)
        => ScribeSpanCursorIO.WithWriter(ref writer, ctx => WriteDateTimeUtc(ctx, value, endian));

    /// <summary>Span-cursor variant of <see cref="ReadDateTimeUtc(IReadContext, Endian)"/>.</summary>
    public static DateTime ReadDateTimeUtc(ref ScribeSpanReader reader, Endian endian = Endian.Little)
        => ScribeSpanCursorIO.WithReader(ref reader, ctx => ReadDateTimeUtc(ctx, endian));

    /// <summary>Span-cursor variant of <see cref="WritePadding(IWriteContext, int, byte)"/>.</summary>
    public static void WritePadding(ref ScribeSpanWriter writer, int count, byte fill = 0x00)
        => ScribeSpanCursorIO.WithWriter(ref writer, ctx => WritePadding(ctx, count, fill));

    /// <summary>Span-cursor variant of <see cref="SkipBytes(IReadContext, int)"/>.</summary>
    public static void SkipBytes(ref ScribeSpanReader reader, int count)
        => ScribeSpanCursorIO.WithReader(ref reader, ctx => SkipBytes(ctx, count));
}
