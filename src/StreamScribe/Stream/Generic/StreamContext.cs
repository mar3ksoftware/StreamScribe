using StreamScribe.Pointer.Generic;
using StreamScribe.Stream.Exceptions;

using System.Collections;

namespace StreamScribe.Stream.Generic;

internal abstract class StreamContext : IStreamContext
{
    private IList<byte>? _context;
    private bool _isDisposed;
    private IInteractivePointer? _pointer;

    protected StreamContext(IEnumerable<byte> context)
    {
        _isDisposed = false;
        _context = context as List<byte> ?? new List<byte>(context);
        // Stop is EXCLUSIVE (one past the last valid index), so an empty
        // stream is [0,0) and the last byte of an N-byte stream is N-1.
        // This fixes v1 where Stop was Count-1 and the last byte could not
        // be read/filled/overwritten without throwing or appending.
        _pointer = new InteractivePointer(0, _context.Count);
    }

    ~StreamContext()
    {
        Dispose(disposing: false);
    }

    protected IList<byte> Context => _context == null ? throw new ContextNullException() : _context!;
    protected IInteractivePointer Pointer => _pointer == null ? throw new PointerNullException() : _pointer!;
    public byte this[int index]
    {
        get
        {
            var ctx = _context ?? throw new ContextNullException();
            if ((uint)index >= (uint)ctx.Count)
                throw new EndOfStreamException($"Index {index} is outside the stream (length {ctx.Count}).");
            return ctx[index];
        }
    }

    /// <summary>Number of bytes currently stored.</summary>
    public int Length => _context?.Count ?? throw new ContextNullException();

    /// <summary>Current read/write position (0..Length).</summary>
    public int Position => Pointer.Current;

    /// <summary>Bytes remaining from <see cref="Position"/> to the end.</summary>
    public int Remaining => Length - Position;

    public abstract object Clone();

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    public bool Equals(IStreamContext? other)
    {
        if (_context == null || other is null) return false;
        if (ReferenceEquals(this, other)) return true;

        var count = _context.Count;
        if (other.Count() != count) return false;

        for (var i = 0; i < count; i++)
        {
            if (_context[i] != other[i]) return false;
        }

        return true;
    }

    public IEnumerator<byte> GetEnumerator()
    {
        if (_context == null)
            return Enumerable.Empty<byte>().GetEnumerator();
        return _context.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    protected virtual void Dispose(bool disposing)
    {
        if (_isDisposed) return;

        if (disposing)
        {
            _context = null;
            _pointer = null;
        }

        _isDisposed = true;
    }
}
