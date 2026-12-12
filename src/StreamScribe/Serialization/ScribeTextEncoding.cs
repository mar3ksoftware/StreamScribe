namespace StreamScribe.Serialization;

/// <summary>
/// Selects the character encoding for a <c>string</c> member marked with
/// <see cref="ScribeFieldAttribute"/>.
/// </summary>
/// <remarks>
/// Lengths are always UTF-8-style byte counts of the encoded payload, and the
/// <c>Endian</c> of the member applies to U16/U32 length prefixes (and to the
/// UTF-16 byte order itself). Fixed-size fields are byte-exact and zero-padded.
/// </remarks>
public enum ScribeTextEncoding
{
    /// <summary>
    /// UTF-8. The default; variable and portable.
    /// </summary>
    Utf8 = 0,

    /// <summary>
    /// 7-bit ASCII. Characters outside 0-127 are replaced with '?'.
    /// </summary>
    Ascii = 1,

    /// <summary>
    /// ISO-8859-1 single-byte western encoding. One byte per character.
    /// </summary>
    Latin1 = 2,

    /// <summary>
    /// UTF-16 code units. Two bytes per unit, byte-swapped for big-endian members.
    /// </summary>
    Utf16 = 3,
}
