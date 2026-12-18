using System.Buffers;
using System.Buffers.Binary;
using System.Collections;
using System.Runtime.InteropServices;
using System.Text;

namespace StreamScribe.Stream.Generic;

/// <summary>
/// Internal signal that a destination span filled up mid-write (small buffer,
/// or the encoded form grew between passes). Never escapes the serializer's
/// span entry points, which translate it to <see cref="ArgumentException"/>
/// (or <c>false</c> for the Try variant).
/// </summary>
internal sealed class DestinationTooSmallException : InvalidOperationException
{
    internal DestinationTooSmallException()
        : base("The destination span is too small for the serialized form.")
    {
    }
}

/// <summary>
/// Internal control-flow signal: a byte-inspecting operation was attempted on
/// a <see cref="MeasuringWriteContext"/>, so the size cannot be measured
/// without writing. Never escapes the serializer.
/// </summary>
internal sealed class MeasureFallbackException : Exception
{
    internal MeasureFallbackException(string message)
        : base(message)
    {
    }
}
