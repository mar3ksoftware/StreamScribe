using StreamScribe.Stream.Generic;

using System.Buffers;
#if NET5_0_OR_GREATER
using System.Runtime.Intrinsics.X86;
#endif
using System.Text;

namespace StreamScribe.Stream;

/// <summary>
/// v2 convenience API. All methods are built on the v1 read/write primitives,
/// so the wire format of existing data is unchanged.
/// </summary>
public static partial class ScribeExtensions
{
    // ── Endian dispatch (prefer over BigEndian/LittleEndian pairs) ──

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static short ReadInt16(this IReadContext s, Endian endian)
        => endian == Endian.Big ? s.ReadInt16BigEndian() : s.ReadInt16LittleEndian();

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static ushort ReadUInt16(this IReadContext s, Endian endian)
        => endian == Endian.Big ? s.ReadUInt16BigEndian() : s.ReadUInt16LittleEndian();

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static int ReadInt32(this IReadContext s, Endian endian)
        => endian == Endian.Big ? s.ReadInt32BigEndian() : s.ReadInt32LittleEndian();

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static uint ReadUInt32(this IReadContext s, Endian endian)
        => endian == Endian.Big ? s.ReadUInt32BigEndian() : s.ReadUInt32LittleEndian();

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static long ReadInt64(this IReadContext s, Endian endian)
        => endian == Endian.Big ? s.ReadInt64BigEndian() : s.ReadInt64LittleEndian();

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static ulong ReadUInt64(this IReadContext s, Endian endian)
        => endian == Endian.Big ? s.ReadUInt64BigEndian() : s.ReadUInt64LittleEndian();

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static float ReadSingle(this IReadContext s, Endian endian)
        => endian == Endian.Big ? s.ReadSingleBigEndian() : s.ReadSingleLittleEndian();

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static double ReadDouble(this IReadContext s, Endian endian)
        => endian == Endian.Big ? s.ReadDoubleBigEndian() : s.ReadDoubleLittleEndian();

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static IWriteContext WriteInt16(this IWriteContext s, short v, Endian endian)
        => endian == Endian.Big ? s.WriteInt16BigEndian(v) : s.WriteInt16LittleEndian(v);

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static IWriteContext WriteUInt16(this IWriteContext s, ushort v, Endian endian)
        => endian == Endian.Big ? s.WriteUInt16BigEndian(v) : s.WriteUInt16LittleEndian(v);

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static IWriteContext WriteInt32(this IWriteContext s, int v, Endian endian)
        => endian == Endian.Big ? s.WriteInt32BigEndian(v) : s.WriteInt32LittleEndian(v);

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static IWriteContext WriteUInt32(this IWriteContext s, uint v, Endian endian)
        => endian == Endian.Big ? s.WriteUInt32BigEndian(v) : s.WriteUInt32LittleEndian(v);

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static IWriteContext WriteInt64(this IWriteContext s, long v, Endian endian)
        => endian == Endian.Big ? s.WriteInt64BigEndian(v) : s.WriteInt64LittleEndian(v);

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static IWriteContext WriteUInt64(this IWriteContext s, ulong v, Endian endian)
        => endian == Endian.Big ? s.WriteUInt64BigEndian(v) : s.WriteUInt64LittleEndian(v);

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static IWriteContext WriteSingle(this IWriteContext s, float v, Endian endian)
        => endian == Endian.Big ? s.WriteSingleBigEndian(v) : s.WriteSingleLittleEndian(v);

    /// <summary>Read/write a primitive in the specified endian.</summary>
    public static IWriteContext WriteDouble(this IWriteContext s, double v, Endian endian)
        => endian == Endian.Big ? s.WriteDoubleBigEndian(v) : s.WriteDoubleLittleEndian(v);

    /// <summary>Host byte order. Use the Native methods for host-ordered protocols.</summary>
    public static Endian HostEndian => BitConverter.IsLittleEndian ? Endian.Little : Endian.Big;
}
