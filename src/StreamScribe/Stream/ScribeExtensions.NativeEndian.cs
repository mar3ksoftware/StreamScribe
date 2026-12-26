using StreamScribe.Stream.Generic;
using System.Buffers;
#if NET5_0_OR_GREATER
using System.Runtime.Intrinsics.X86;
#endif
using System.Text;
namespace StreamScribe.Stream;

public static partial class ScribeExtensions
{
    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The read context.</param>
    /// <returns>The read value.</returns>
    public static short ReadInt16Native(this IReadContext s) => s.ReadInt16(HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The read context.</param>
    /// <returns>The read value.</returns>
    public static ushort ReadUInt16Native(this IReadContext s) => s.ReadUInt16(HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The read context.</param>
    /// <returns>The read value.</returns>
    public static int ReadInt32Native(this IReadContext s) => s.ReadInt32(HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The read context.</param>
    /// <returns>The read value.</returns>
    public static uint ReadUInt32Native(this IReadContext s) => s.ReadUInt32(HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The read context.</param>
    /// <returns>The read value.</returns>
    public static long ReadInt64Native(this IReadContext s) => s.ReadInt64(HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The read context.</param>
    /// <returns>The read value.</returns>
    public static ulong ReadUInt64Native(this IReadContext s) => s.ReadUInt64(HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The read context.</param>
    /// <returns>The read value.</returns>
    public static float ReadSingleNative(this IReadContext s) => s.ReadSingle(HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The read context.</param>
    /// <returns>The read value.</returns>
    public static double ReadDoubleNative(this IReadContext s) => s.ReadDouble(HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="v">The value to write.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteNative(this IWriteContext s, short v) => s.WriteInt16(v, HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="v">The value to write.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteNative(this IWriteContext s, ushort v) => s.WriteUInt16(v, HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="v">The value to write.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteNative(this IWriteContext s, int v) => s.WriteInt32(v, HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="v">The value to write.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteNative(this IWriteContext s, uint v) => s.WriteUInt32(v, HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="v">The value to write.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteNative(this IWriteContext s, long v) => s.WriteInt64(v, HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="v">The value to write.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteNative(this IWriteContext s, ulong v) => s.WriteUInt64(v, HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="v">The value to write.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteNative(this IWriteContext s, float v) => s.WriteSingle(v, HostEndian);

    /// <summary>Read/write a primitive in the host byte order.</summary>
    /// <param name="s">The write context.</param>
    /// <param name="v">The value to write.</param>
    /// <returns>The write context.</returns>
    public static IWriteContext WriteNative(this IWriteContext s, double v) => s.WriteDouble(v, HostEndian);
}
