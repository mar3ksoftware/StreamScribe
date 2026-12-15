using System.Reflection;
using StreamScribe.Serialization;
using StreamScribe.Stream;
using StreamScribe.Stream.Generic;

namespace StreamScribe.Tests.Serialization;

// Handshake tests: peers speaking the same model version connect, peers on
// different versions get a ScribeHandshakeException carrying both fingerprints.
[ScribeSerializable]
internal sealed partial class HandshakeV1
{
    [ScribeField(0)] public int A { get; set; }

    [ScribeField(1)] public string B { get; set; } = "";
}

[ScribeSerializable]
internal sealed partial class HandshakeV2
{
    [ScribeField(0)] public int A { get; set; }

    [ScribeField(1)] public string B { get; set; } = "";

    [ScribeField(2, Optional = true)] public int C { get; set; }
}

public sealed class ScribeHandshakeTests
{
    [Fact]
    public void Same_Model_Is_Compatible()
    {
        var fingerprint = ScribeProtocol.Fingerprint<HandshakeV1>();
        Assert.Equal(16, fingerprint.Length);
        ScribeProtocol.EnsureCompatible<HandshakeV1>(fingerprint);
    }

    [Fact]
    public void Different_Model_Version_Throws_With_Both_Fingerprints()
    {
        var v1 = ScribeProtocol.Fingerprint<HandshakeV1>();
        var v2 = ScribeProtocol.Fingerprint<HandshakeV2>();
        Assert.NotEqual(v1, v2);

        var exception = Assert.Throws<ScribeHandshakeException>(
            () => ScribeProtocol.EnsureCompatible<HandshakeV1>(v2));
        Assert.Equal(v1, exception.LocalFingerprint);
        Assert.Equal(v2, exception.RemoteFingerprint);
        Assert.Contains(v1, exception.Message);
        Assert.Contains(v2, exception.Message);
    }

    [Fact]
    public void Fingerprint_Matches_Layout_Hash()
    {
        Assert.Equal(
            ScribeDebug.LayoutHash<HandshakeV1>(),
            ScribeProtocol.Fingerprint<HandshakeV1>());
    }
}
