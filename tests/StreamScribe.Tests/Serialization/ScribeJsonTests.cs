using System.Text;
using StreamScribe.Serialization;

namespace StreamScribe.Tests.Serialization;

// JSON projection tests: every member kind round-trips through ScribeJson,
// optional members omit at default, unions use the {"tag","value"} shape,
// reads are lenient about unknown/missing properties, and unsupported
// shapes (converters, non-finite floats) fail with SSE.
[ScribeSerializable]
internal sealed class JsonInner
{
    [ScribeField(0)] public int X { get; set; }

    [ScribeField(1)] public string Y { get; set; } = "";
}

internal enum JsonColor : byte
{
    Red = 1,
    Green = 2,
}

[ScribeSerializable]
[ScribeUnionCase(1, typeof(JsonPing))]
[ScribeUnionCase(2, typeof(JsonReading))]
internal abstract class JsonSignal
{
}

[ScribeSerializable]
internal sealed class JsonPing : JsonSignal
{
    [ScribeField(0)] public long Ticks { get; set; }
}

[ScribeSerializable]
internal sealed class JsonReading : JsonSignal
{
    [ScribeField(0)] public double Value { get; set; }

    [ScribeField(1)] public string Text { get; set; } = "";
}

[ScribeSerializable]
internal sealed class JsonPacket
{
    [ScribeField(0)] public int Id { get; set; }

    [ScribeField(1)] public string Name { get; set; } = "";

    [ScribeField(2)] public byte[] Blob { get; set; } = [];

    [ScribeField(3)] public JsonInner Inner { get; set; } = new JsonInner();

    [ScribeField(4)] public int[] Values { get; set; } = [];

    [ScribeField(5)] public List<string> Words { get; set; } = new List<string>();

    [ScribeField(6)] public JsonColor Favorite { get; set; }

    [ScribeField(7)] public Guid SessionId { get; set; }

    [ScribeField(8)] public DateTime CreatedAt { get; set; }

    [ScribeField(9)] public decimal Price { get; set; }

    [ScribeField(10)] public TimeSpan Duration { get; set; }

    [ScribeField(11)] public JsonSignal Signal { get; set; } = new JsonPing();

    [ScribeField(12, BitWidth = 2)] public uint Kind { get; set; }

    [ScribeField(12, BitOffset = 2, BitWidth = 3)] public uint Flags { get; set; }

    [ScribeField(13)] public double Ratio { get; set; }

    [ScribeField(14)] public bool Debug { get; set; }

    [ScribeField(15, When = "Debug")] public string DebugNote { get; set; } = "";

    [ScribeField(16, Optional = true)] public int Tail { get; set; }
}

[ScribeSerializable]
internal sealed class JsonConvertedPacket
{
    [ScribeField(0)]
    [ScribeConverter(typeof(ScribeCrc32Converter))]
    public byte[] Data { get; set; } = [];

    [ScribeField(1)] public int Tail { get; set; }
}

public sealed class ScribeJsonTests
{
    private static JsonPacket MakePacket() => new JsonPacket
    {
        Id = 42,
        Name = "héllo",
        Blob = [1, 2, 3],
        Inner = new JsonInner { X = -5, Y = "inner" },
        Values = [1, -2, 3],
        Words = ["a", "b"],
        Favorite = JsonColor.Green,
        SessionId = Guid.Parse("00112233-4455-6677-8899-aabbccddeeff"),
        CreatedAt = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc).AddMilliseconds(123),
        Price = 1234.5678m,
        Duration = TimeSpan.FromMinutes(90),
        Signal = new JsonReading { Value = 2.5, Text = "reading" },
        Kind = 2,
        Flags = 5,
        Ratio = 0.25,
        Debug = true,
        DebugNote = "note",
        Tail = 9,
    };

    // Regression (found by the fuzz-smoke harness): JsonDocument parses
    // UTF-8 lazily, so invalid bytes inside string tokens surfaced as
    // InvalidOperationException ("Cannot transcode invalid UTF-8...")
    // when the value was read. The byte-span overload validates UTF-8
    // up front and must throw ScribeSerializationException instead.
    [Fact]
    public void Deserialize_InvalidUtf8InStringValue_ThrowsSerializationException()
    {
        var bad = Encoding.UTF8.GetBytes("{\"Id\":1,\"Name\":\"")
            .Concat(new byte[] { 0xFF, 0xFE })
            .Concat(Encoding.UTF8.GetBytes("\"}"))
            .ToArray();
        Assert.Throws<ScribeSerializationException>(
            () => ScribeJson.Deserialize<JsonPacket>(bad.AsSpan()));
    }

    [Fact]
    public void Deserialize_InvalidUtf8InPropertyName_ThrowsSerializationException()
    {
        var bad = Encoding.UTF8.GetBytes("{\"Id\":1,\"Na")
            .Concat(new byte[] { 0xFF })
            .Concat(Encoding.UTF8.GetBytes("me\":\"x\"}"))
            .ToArray();
        Assert.Throws<ScribeSerializationException>(
            () => ScribeJson.Deserialize<JsonPacket>(bad.AsSpan()));
    }

    [Fact]
    public void Deserialize_Utf8Bom_StillAccepted()
    {
        var json = new byte[] { 0xEF, 0xBB, 0xBF }
            .Concat(Encoding.UTF8.GetBytes("{\"Id\":7,\"Name\":\"x\"}"))
            .ToArray();
        var packet = ScribeJson.Deserialize<JsonPacket>(json.AsSpan());
        Assert.Equal(7, packet.Id);
        Assert.Equal("x", packet.Name);
    }

    [Fact]
    public void Roundtrip_AllMemberKinds()
    {
        var original = MakePacket();
        var json = ScribeJson.Serialize(original);
        var copy = ScribeJson.Deserialize<JsonPacket>(json);

        Assert.Equal(original.Id, copy.Id);
        Assert.Equal(original.Name, copy.Name);
        Assert.Equal(original.Blob, copy.Blob);
        Assert.Equal(original.Inner.X, copy.Inner.X);
        Assert.Equal(original.Inner.Y, copy.Inner.Y);
        Assert.Equal(original.Values, copy.Values);
        Assert.Equal(original.Words, copy.Words);
        Assert.Equal(original.Favorite, copy.Favorite);
        Assert.Equal(original.SessionId, copy.SessionId);
        Assert.Equal(original.CreatedAt, copy.CreatedAt);
        Assert.Equal(original.Price, copy.Price);
        Assert.Equal(original.Duration, copy.Duration);
        Assert.Equal(original.Kind, copy.Kind);
        Assert.Equal(original.Flags, copy.Flags);
        Assert.Equal(original.Ratio, copy.Ratio);
        Assert.Equal(original.DebugNote, copy.DebugNote);
        Assert.Equal(original.Tail, copy.Tail);
        var reading = Assert.IsType<JsonReading>(copy.Signal);
        Assert.Equal(2.5, reading.Value);
        Assert.Equal("reading", reading.Text);
    }

    [Fact]
    public void Optional_Omitted_When_Default()
    {
        var packet = MakePacket();
        packet.Tail = 0;
        var json = ScribeJson.Serialize(packet);
        Assert.DoesNotContain("\"Tail\"", json);

        packet.Tail = 9;
        Assert.Contains("\"Tail\":9", ScribeJson.Serialize(packet));
    }

    [Fact]
    public void Unknown_And_Missing_Properties_Are_Lenient()
    {
        var copy = ScribeJson.Deserialize<JsonPacket>("{\"Id\":7,\"Name\":\"x\",\"Nope\":[1,2,3]}");
        Assert.Equal(7, copy.Id);
        Assert.Equal("x", copy.Name);
        Assert.Equal([], copy.Blob);
        Assert.Equal(0, copy.Tail);
    }

    [Fact]
    public void Union_Uses_Tag_Value_Shape()
    {
        var json = ScribeJson.Serialize(MakePacket());
        Assert.Contains("\"tag\":\"JsonReading\"", json);
        Assert.Contains("\"value\":{\"Value\":2.5,\"Text\":\"reading\"}", json);
    }

    [Fact]
    public void Invalid_Json_Throws()
    {
        Assert.Throws<ScribeSerializationException>(() => ScribeJson.Deserialize<JsonPacket>("{nope"));
        Assert.Throws<ScribeSerializationException>(() => ScribeJson.Deserialize<JsonPacket>("{\"Id\":\"not-a-number\"}"));
    }

    [Fact]
    public void NonFinite_Float_Throws()
    {
        var packet = MakePacket();
        packet.Ratio = double.NaN;
        Assert.Throws<ScribeSerializationException>(() => ScribeJson.Serialize(packet));
    }

    [Fact]
    public void Converter_Member_Throws()
    {
        Assert.Throws<ScribeSerializationException>(() => ScribeJson.Serialize(new JsonConvertedPacket { Data = [1] }));
        Assert.Throws<ScribeSerializationException>(() => ScribeJson.Deserialize<JsonConvertedPacket>("{\"Data\":\"AQ==\"}"));
    }

    [Fact]
    public void Stream_Roundtrip_And_Null_Value()
    {
        var original = MakePacket();
        using var stream = new MemoryStream();
        ScribeJson.SerializeTo(original, stream);
        stream.Position = 0;
        var copy = ScribeJson.Deserialize<JsonPacket>(stream);
        Assert.Equal(original.Id, copy.Id);
        Assert.Equal(original.Name, copy.Name);
        Assert.Throws<ArgumentNullException>(() => ScribeJson.Serialize<JsonPacket>(null!));
    }
}
