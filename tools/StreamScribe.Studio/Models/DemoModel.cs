using StreamScribe.Serialization;
using StreamScribe.Stream.Generic;

namespace StreamScribe.Studio.Models;

/// <summary>Nested demo model used by the built-in demo capture.</summary>
[ScribeSerializable]
public sealed partial class DemoHeader
{
    /// <summary>Fixed magic value identifying the demo protocol.</summary>
    [ScribeField(0)] public ushort Magic { get; set; }

    /// <summary>Payload format version.</summary>
    [ScribeField(1)] public byte Version { get; set; }
}

/// <summary>Channel discriminator used by the demo packets (enum member + When gate).</summary>
public enum DemoChannel : byte
{
    /// <summary>Quiet channel: nothing extra on the wire.</summary>
    Quiet = 0,

    /// <summary>Normal channel.</summary>
    Normal = 1,

    /// <summary>Verbose channel.</summary>
    Verbose = 2,

    /// <summary>Debug channel: a debug note follows.</summary>
    Debug = 3,
}

/// <summary>
/// Demo packet for File &gt; Load demo capture: exercises primitives of every
/// flavour, strings in several framings, a nested model, a bit field group,
/// When-gated members (bool- and enum-gated), a CountFrom collection, a
/// fixed-size record, padding, big-endian and varint encodings, and trailing
/// optional members.
/// </summary>
[ScribeSerializable]
public sealed partial class DemoPacket
{
    /// <summary>Packet identifier.</summary>
    [ScribeField(0)] public int Id { get; set; }

    /// <summary>Free-form packet name (UTF-8, VarUInt32 length prefix).</summary>
    [ScribeField(1)] public string Name { get; set; } = "";

    /// <summary>Nested header model.</summary>
    [ScribeField(2)] public DemoHeader Header { get; set; } = new();

    /// <summary>Two-bit kind discriminator (bit field, bits 0-1).</summary>
    [ScribeField(3, BitOffset = 0, BitWidth = 2)] public uint Kind { get; set; }

    /// <summary>Three-bit flag set (bit field, bits 2-4).</summary>
    [ScribeField(3, BitOffset = 2, BitWidth = 3)] public uint Flags { get; set; }

    /// <summary>Three-bit severity (bit field, bits 5-7).</summary>
    [ScribeField(3, BitOffset = 5, BitWidth = 3)] public uint Severity { get; set; }

    /// <summary>Whether the optional trailer follows.</summary>
    [ScribeField(4)] public bool HasTrailer { get; set; }

    /// <summary>Trailer value, present only when <see cref="HasTrailer"/> is true.</summary>
    [ScribeField(5, When = nameof(HasTrailer))] public int Trailer { get; set; }

    /// <summary>Score list (VarUInt32 count prefix).</summary>
    [ScribeField(6)] public List<int> Scores { get; set; } = new();

    /// <summary>Sequence number (unsigned LEB128 varint).</summary>
    [ScribeField(7, Format = ScribeFormat.VarUInt32)] public uint Sequence { get; set; }

    /// <summary>Millisecond timestamp (fixed-width int64).</summary>
    [ScribeField(8)] public long TimestampMs { get; set; }

    /// <summary>Temperature reading (single precision).</summary>
    [ScribeField(9)] public float Temperature { get; set; }

    /// <summary>Ratio reading (double precision).</summary>
    [ScribeField(10)] public double Ratio { get; set; }

    /// <summary>Session identifier (16-byte GUID).</summary>
    [ScribeField(11)] public Guid SessionId { get; set; }

    /// <summary>Creation time (UTC milliseconds on the wire).</summary>
    [ScribeField(12)] public DateTime CreatedAt { get; set; }

    /// <summary>Counter stored big-endian, unlike the little-endian default.</summary>
    [ScribeField(13, Endian = Endian.Big)] public ushort BigCounter { get; set; }

    /// <summary>Fixed 8-byte ticker symbol (zero-padded, no length prefix).</summary>
    [ScribeField(14, FixedLength = 8)] public string Ticker { get; set; } = "";

    /// <summary>Fixed 4-byte tag (no length prefix).</summary>
    [ScribeField(15, FixedLength = 4)] public byte[] Tag { get; set; } = new byte[4];

    /// <summary>Element count for <see cref="Samples"/> (explicit header count, no prefix).</summary>
    [ScribeField(16)] public int SampleCount { get; set; }

    /// <summary>Samples, counted by <see cref="SampleCount"/>.</summary>
    [ScribeField(17, CountFrom = nameof(SampleCount))] public List<int> Samples { get; set; } = new();

    /// <summary>Channel discriminator (enum stored as its byte underlying type).</summary>
    [ScribeField(18)] public DemoChannel Channel { get; set; }

    /// <summary>Debug note, present only on the Debug channel.</summary>
    [ScribeField(19, When = "Channel == Debug")] public string DebugNote { get; set; } = "";

    /// <summary>Word list framed with a U16 count prefix.</summary>
    [ScribeField(20, LengthPrefix = ScribeLengthPrefix.U16)] public List<string> Words { get; set; } = new();

    /// <summary>Opaque payload blob (VarUInt32 byte-count prefix).</summary>
    [ScribeField(21)] public byte[] Blob { get; set; } = [];

    /// <summary>Sync word followed by two reserved zero pad bytes.</summary>
    [ScribeField(22, PadAfter = 2)] public ushort SyncWord { get; set; }

    /// <summary>Trailing optional level (newer protocol revision; absent in old captures).</summary>
    [ScribeField(23, Optional = true)] public int OptionalLevel { get; set; }

    /// <summary>Trailing optional note (newer protocol revision; absent in old captures).</summary>
    [ScribeField(24, Optional = true)] public string OptionalNote { get; set; } = "";
}

/// <summary>
/// Root of the demo signal union: a VarUInt32 tag selects the case payload.
/// </summary>
[ScribeSerializable]
[ScribeUnionCase(1, typeof(DemoSignalPing))]
[ScribeUnionCase(2, typeof(DemoSignalReading))]
public abstract partial class DemoSignal
{
}

/// <summary>Union case 1: a plain ping carrying a tick count.</summary>
[ScribeSerializable]
public sealed partial class DemoSignalPing : DemoSignal
{
    /// <summary>Tick counter value.</summary>
    [ScribeField(0)] public long Ticks { get; set; }
}

/// <summary>Union case 2: a numeric reading with a text label.</summary>
[ScribeSerializable]
public sealed partial class DemoSignalReading : DemoSignal
{
    /// <summary>Measured value.</summary>
    [ScribeField(0)] public double Value { get; set; }

    /// <summary>Reading label.</summary>
    [ScribeField(1)] public string Text { get; set; } = "";
}

/// <summary>
/// Second demo model, used by the last frames of the demo capture (switch the
/// Type dropdown to DemoTelemetry to decode them): exercises a union member,
/// a U8-prefixed byte list, DateTimeOffset, char, a Latin-1 string, a
/// When-gated string and a trailing optional member.
/// </summary>
[ScribeSerializable]
public sealed partial class DemoTelemetry
{
    /// <summary>Device identifier.</summary>
    [ScribeField(0)] public uint DeviceId { get; set; }

    /// <summary>Signal payload (tagged union).</summary>
    [ScribeField(1)] public DemoSignal Signal { get; set; } = new DemoSignalPing();

    /// <summary>Battery charge in percent.</summary>
    [ScribeField(2)] public float Battery { get; set; }

    /// <summary>Visible satellite IDs (U8 count prefix).</summary>
    [ScribeField(3, LengthPrefix = ScribeLengthPrefix.U8)] public List<byte> Satellites { get; set; } = new();

    /// <summary>Altitude in metres.</summary>
    [ScribeField(4)] public double AltitudeMeters { get; set; }

    /// <summary>Time of the position fix.</summary>
    [ScribeField(5)] public DateTimeOffset FixTime { get; set; }

    /// <summary>Fix quality grade (single UTF-16 code unit).</summary>
    [ScribeField(6)] public char Grade { get; set; }

    /// <summary>Station label (Latin-1 encoded, one byte per character).</summary>
    [ScribeField(7, TextEncoding = ScribeTextEncoding.Latin1)] public string Station { get; set; } = "";

    /// <summary>Whether an extended detail string follows.</summary>
    [ScribeField(8)] public bool Enabled { get; set; }

    /// <summary>Detail text, present only when <see cref="Enabled"/> is true.</summary>
    [ScribeField(9, When = nameof(Enabled))] public string Detail { get; set; } = "";

    /// <summary>Trailing optional packet note (newer protocol revision).</summary>
    [ScribeField(10, Optional = true)] public string PacketNote { get; set; } = "";
}
