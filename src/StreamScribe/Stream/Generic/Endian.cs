namespace StreamScribe.Stream.Generic;

/// <summary>Byte order for binary reads/writes. Prefer this over the legacy BigEndian/LittleEndian method pairs.</summary>
public enum Endian
{
    /// <summary>Least significant byte first.</summary>
    Little = 0,
    /// <summary>Most significant byte first.</summary>
    Big = 1,
}
