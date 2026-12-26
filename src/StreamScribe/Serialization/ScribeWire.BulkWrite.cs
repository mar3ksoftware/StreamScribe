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
    /// <summary>Writes <see cref="uint"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="values">The elements to write.</param>
    /// <param name="endian">The byte order.</param>
    public static void WriteUInt32Array(IWriteContext stream, ReadOnlySpan<uint> values, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (values.IsEmpty) return;
        if (stream is ISpanWriteTarget target)
        {
            var destination = target.GetSpan(values.Length * sizeof(uint));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(i * sizeof(uint)), values[i]);
            }
            else
            {
                for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteUInt32BigEndian(destination.Slice(i * sizeof(uint)), values[i]);
            }

            target.Advance(values.Length * sizeof(uint));
            return;
        }

        foreach (var value in values) stream.WriteUInt32(value, endian);
    }

    /// <summary>Writes <see cref="long"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="values">The elements to write.</param>
    /// <param name="endian">The byte order.</param>
    public static void WriteInt64Array(IWriteContext stream, ReadOnlySpan<long> values, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (values.IsEmpty) return;
        if (stream is ISpanWriteTarget target)
        {
            var destination = target.GetSpan(values.Length * sizeof(long));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteInt64LittleEndian(destination.Slice(i * sizeof(long)), values[i]);
            }
            else
            {
                for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteInt64BigEndian(destination.Slice(i * sizeof(long)), values[i]);
            }

            target.Advance(values.Length * sizeof(long));
            return;
        }

        foreach (var value in values) stream.WriteInt64(value, endian);
    }

    /// <summary>Writes <see cref="ulong"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="values">The elements to write.</param>
    /// <param name="endian">The byte order.</param>
    public static void WriteUInt64Array(IWriteContext stream, ReadOnlySpan<ulong> values, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (values.IsEmpty) return;
        if (stream is ISpanWriteTarget target)
        {
            var destination = target.GetSpan(values.Length * sizeof(ulong));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteUInt64LittleEndian(destination.Slice(i * sizeof(ulong)), values[i]);
            }
            else
            {
                for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteUInt64BigEndian(destination.Slice(i * sizeof(ulong)), values[i]);
            }

            target.Advance(values.Length * sizeof(ulong));
            return;
        }

        foreach (var value in values) stream.WriteUInt64(value, endian);
    }

    /// <summary>Writes <see cref="short"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="values">The elements to write.</param>
    /// <param name="endian">The byte order.</param>
    public static void WriteInt16Array(IWriteContext stream, ReadOnlySpan<short> values, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (values.IsEmpty) return;
        if (stream is ISpanWriteTarget target)
        {
            var destination = target.GetSpan(values.Length * sizeof(short));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteInt16LittleEndian(destination.Slice(i * sizeof(short)), values[i]);
            }
            else
            {
                for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteInt16BigEndian(destination.Slice(i * sizeof(short)), values[i]);
            }

            target.Advance(values.Length * sizeof(short));
            return;
        }

        foreach (var value in values) stream.WriteInt16(value, endian);
    }

    /// <summary>Writes <see cref="ushort"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="values">The elements to write.</param>
    /// <param name="endian">The byte order.</param>
    public static void WriteUInt16Array(IWriteContext stream, ReadOnlySpan<ushort> values, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (values.IsEmpty) return;
        if (stream is ISpanWriteTarget target)
        {
            var destination = target.GetSpan(values.Length * sizeof(ushort));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteUInt16LittleEndian(destination.Slice(i * sizeof(ushort)), values[i]);
            }
            else
            {
                for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteUInt16BigEndian(destination.Slice(i * sizeof(ushort)), values[i]);
            }

            target.Advance(values.Length * sizeof(ushort));
            return;
        }

        foreach (var value in values) stream.WriteUInt16(value, endian);
    }

    /// <summary>Writes <see cref="float"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="values">The elements to write.</param>
    /// <param name="endian">The byte order.</param>
    public static void WriteSingleArray(IWriteContext stream, ReadOnlySpan<float> values, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (values.IsEmpty) return;
        if (stream is ISpanWriteTarget target)
        {
            var destination = target.GetSpan(values.Length * sizeof(float));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < values.Length; i++) ScribeFloatPrimitives.WriteSingleLittleEndian(destination.Slice(i * sizeof(float)), values[i]);
            }
            else
            {
                for (var i = 0; i < values.Length; i++) ScribeFloatPrimitives.WriteSingleBigEndian(destination.Slice(i * sizeof(float)), values[i]);
            }

            target.Advance(values.Length * sizeof(float));
            return;
        }

        foreach (var value in values) stream.WriteSingle(value, endian);
    }

    /// <summary>Writes <see cref="double"/> elements (fixed-size, Default format) with no per-element framing.</summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="values">The elements to write.</param>
    /// <param name="endian">The byte order.</param>
    public static void WriteDoubleArray(IWriteContext stream, ReadOnlySpan<double> values, Endian endian)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (values.IsEmpty) return;
        if (stream is ISpanWriteTarget target)
        {
            var destination = target.GetSpan(values.Length * sizeof(double));
            if (endian == Endian.Little)
            {
                for (var i = 0; i < values.Length; i++) ScribeFloatPrimitives.WriteDoubleLittleEndian(destination.Slice(i * sizeof(double)), values[i]);
            }
            else
            {
                for (var i = 0; i < values.Length; i++) ScribeFloatPrimitives.WriteDoubleBigEndian(destination.Slice(i * sizeof(double)), values[i]);
            }

            target.Advance(values.Length * sizeof(double));
            return;
        }

        foreach (var value in values) stream.WriteDouble(value, endian);
    }

    /// <summary>Writes <see cref="bool"/> elements (one byte each) with no per-element framing.</summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="values">The elements to write.</param>
    public static void WriteBooleanArray(IWriteContext stream, ReadOnlySpan<bool> values)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (values.IsEmpty) return;
        if (stream is ISpanWriteTarget target)
        {
            var destination = target.GetSpan(values.Length);
            for (var i = 0; i < values.Length; i++) destination[i] = values[i] ? (byte)1 : (byte)0;
            target.Advance(values.Length);
            return;
        }

        foreach (var value in values) stream.WriteBoolean(value);
    }

    /// <summary>Writes <see cref="sbyte"/> elements (one byte each) with no per-element framing.</summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="values">The elements to write.</param>
    public static void WriteSByteArray(IWriteContext stream, ReadOnlySpan<sbyte> values)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (values.IsEmpty) return;
        if (stream is ISpanWriteTarget target)
        {
            var destination = target.GetSpan(values.Length);
            MemoryMarshal.AsBytes(values).CopyTo(destination);
            target.Advance(values.Length);
            return;
        }

        foreach (var value in values) stream.WriteInt8(value);
    }

    /// <summary>Writes <see cref="byte"/> elements with no per-element framing.</summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="values">The elements to write.</param>
    public static void WriteByteElements(IWriteContext stream, ReadOnlySpan<byte> values)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (values.IsEmpty) return;
        if (stream is ISpanWriteTarget target)
        {
            var destination = target.GetSpan(values.Length);
            values.CopyTo(destination);
            target.Advance(values.Length);
            return;
        }

        foreach (var value in values) stream.WriteUInt8(value);
    }
}
