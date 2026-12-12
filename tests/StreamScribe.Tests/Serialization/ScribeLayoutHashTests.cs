using StreamScribe.Serialization;

namespace StreamScribe.Tests.Serialization;

// Layout-hash goldens: ScribeDebug.LayoutHash covers everything that affects
// wire bytes. These constants were computed from the canonical layout strings
// with an independent FNV-1a implementation; if a hash changes, the wire
// format changed — bump the protocol version on purpose, never by accident.
public sealed class ScribeLayoutHashTests
{
    [Fact]
    public void Golden_Models_Have_Stable_Hashes()
    {
        // Canonical layout strings were rebuilt field-by-field from
        // ScribeTypePlan/ScribeDebug and hashed with an independent FNV-1a
        // port (BigInt, UTF-8 bytes). Validated three ways: the port
        // reproduces the live C# value for GoldenPrimitives exactly, agrees
        // with the previous JS replica on 4 models, and the 2 divergences
        // (Crc, Framing) have a consistent root cause — the old replica used
        // the member type as codec for variable-size members, while the
        // implementation leaves CodecType=System.Object for them.
        Assert.Equal("125efb6934e78486", ScribeDebug.LayoutHash<GoldenPrimitives>());
        Assert.Equal("563edc108ec328cd", ScribeDebug.LayoutHash<GoldenBits>());
        Assert.Equal("4d80503106e2898a", ScribeDebug.LayoutHash<GoldenCrc>());
        Assert.Equal("6256d2ecf581bd43", ScribeDebug.LayoutHash<GoldenWhen>());
        Assert.Equal("d94e10cfc6ccdcaa", ScribeDebug.LayoutHash<WhenPacket>());
        Assert.Equal("ec201b9ca927f975", ScribeDebug.LayoutHash<GoldenFraming>());
    }

    [Fact]
    public void Hash_Is_Deterministic_And_Sensitive()
    {
        Assert.Equal(ScribeDebug.LayoutHash<GoldenBits>(), ScribeDebug.LayoutHash<GoldenBits>());
        Assert.NotEqual(ScribeDebug.LayoutHash<GoldenBits>(), ScribeDebug.LayoutHash<GoldenPrimitives>());
        Assert.NotEqual(ScribeDebug.LayoutHash<WhenPacket>(), ScribeDebug.LayoutHash<GoldenWhen>());
    }
}
