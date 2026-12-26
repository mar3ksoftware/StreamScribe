using StreamScribe.Stream.Generic;

namespace StreamScribe.Serialization;

/// <summary>
/// A forward-only cursor over a destination span: the write-side half of the
/// span-cursor paths used by source-generated serializers. The position
/// advances as values are written; running out of room throws an internal
/// signal that the span entry points translate to <see cref="ArgumentException"/>.
/// </summary>
public ref struct ScribeSpanWriter
{
    private Span<byte> _destination;
    private int _position;

    internal ScribeSpanWriter(Span<byte> destination)
    {
        _destination = destination;
        _position = 0;
    }

    /// <summary>Bytes written so far.</summary>
    public int Position => _position;

    internal int RemainingLength => _destination.Length - _position;

    internal Span<byte> RemainingSpan => _destination.Slice(_position);

    internal Span<byte> WritableSlice(int size)
    {
        EnsureAvailable(size);
        var slice = _destination.Slice(_position, size);
        _position += size;
        return slice;
    }

    internal void Advance(int count) => _position += count;

    internal void EnsureAvailable(int size)
    {
        if (size > RemainingLength)
        {
            throw new DestinationTooSmallException();
        }
    }

    /// <summary>Writes one byte.</summary>
    /// <param name="value">The byte to write.</param>
    public void WriteUInt8(byte value)
    {
        EnsureAvailable(1);
        _destination[_position++] = value;
    }

    /// <summary>Writes one signed byte.</summary>
    /// <param name="value">The byte to write.</param>
    public void WriteInt8(sbyte value) => WriteUInt8((byte)value);
}

/// <summary>
/// A forward-only cursor over a source span: the read-side half of the
/// span-cursor paths used by source-generated deserializers. Reading past
/// the end throws <see cref="EndOfStreamException"/>.
/// </summary>
public ref struct ScribeSpanReader
{
    private ReadOnlySpan<byte> _source;
    private int _position;

    internal ScribeSpanReader(ReadOnlySpan<byte> source)
    {
        _source = source;
        _position = 0;
    }

    /// <summary>Bytes consumed so far.</summary>
    public int Position => _position;

    /// <summary>Bytes remaining unread.</summary>
    public int Remaining => _source.Length - _position;

    internal int RemainingLength => Remaining;

    internal ReadOnlySpan<byte> RemainingSpan => _source.Slice(_position);

    internal void Advance(int count) => _position += count;

    internal ReadOnlySpan<byte> ReadSlice(int size)
    {
        if (size > Remaining)
        {
            throw new EndOfStreamException(
                $"Unexpected end of span at position {_position}: need {size} byte(s), {Remaining} remain.");
        }

        var slice = _source.Slice(_position, size);
        _position += size;
        return slice;
    }

    /// <summary>Reads one byte.</summary>
    /// <returns>The byte read.</returns>
    public byte ReadUInt8() => ReadSlice(1)[0];

    /// <summary>Reads one signed byte.</summary>
    /// <returns>The byte read.</returns>
    public sbyte ReadInt8() => (sbyte)ReadUInt8();
}

/// <summary>
/// The generated writer signature for span-cursor serialization: writes
/// <paramref name="value"/> into the cursor.
/// </summary>
/// <typeparam name="T">The annotated value type.</typeparam>
/// <param name="value">The value to write.</param>
/// <param name="writer">The span cursor to advance.</param>
public delegate void ScribeSpanWriteAction<T>(T value, ref ScribeSpanWriter writer);

/// <summary>
/// The generated reader signature for span-cursor deserialization: reads a
/// value from the cursor.
/// </summary>
/// <typeparam name="T">The annotated value type.</typeparam>
/// <param name="reader">The span cursor to advance.</param>
/// <param name="options">Safety limits, or <c>null</c> for the defaults.</param>
/// <returns>The decoded value.</returns>
public delegate T ScribeSpanReadFunc<T>(ref ScribeSpanReader reader, ScribeSerializerOptions? options);

/// <summary>
/// Adapters that run an existing <see cref="IWriteContext"/>/<see cref="IReadContext"/>
/// operation over the remaining span of a cursor (pinned for the synchronous
/// call), then advance the cursor by the consumed/produced byte count. This
/// keeps complex wire operations (strings, converters, bulk arrays) on their
/// single tested implementations while generated code threads only cursors.
/// </summary>
internal static class ScribeSpanCursorIO
{
    internal static void WithWriter(ref ScribeSpanWriter writer, Action<IWriteContext> action)
    {
        unsafe
        {
            fixed (byte* p = writer.RemainingSpan)
            {
                using var context = new PointerWriteContext(p, writer.RemainingLength);
                action(context);
                writer.Advance(context.WrittenCount);
            }
        }
    }

    internal static T WithReader<T>(ref ScribeSpanReader reader, Func<IReadContext, T> read)
    {
        unsafe
        {
            fixed (byte* p = reader.RemainingSpan)
            {
                var context = new MemoryReadContext(p, reader.RemainingLength);
                var value = read(context);
                reader.Advance(context.Position);
                return value;
            }
        }
    }

    internal static void WithReader(ref ScribeSpanReader reader, Action<IReadContext> read)
    {
        unsafe
        {
            fixed (byte* p = reader.RemainingSpan)
            {
                var context = new MemoryReadContext(p, reader.RemainingLength);
                read(context);
                reader.Advance(context.Position);
            }
        }
    }
}
