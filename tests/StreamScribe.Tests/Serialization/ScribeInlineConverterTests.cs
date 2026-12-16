using StreamScribe.Serialization;
using StreamScribe.Stream;
using StreamScribe.Stream.Generic;

namespace StreamScribe.Tests.Serialization;

// Inline converter tests: ScribeConverters.Register lambdas referenced by
// [ScribeConverter("name")]. Names are process-wide, so each model below uses
// a fixed test-only name registered once in the static constructor; the
// duplicate/unknown/mismatch probes use their own names and stay deterministic.
[ScribeSerializable]
internal sealed partial class InlineIntPacket
{
    [ScribeField(0)] public int Id { get; set; }

    [ScribeField(1)]
    [ScribeConverter("scribe-test/inline-int")]
    public int Offset { get; set; }
}

[ScribeSerializable]
internal sealed partial class InlineNotePacket
{
    [ScribeField(0)]
    [ScribeConverter("scribe-test/inline-string")]
    public string Note { get; set; } = "";
}

[ScribeSerializable]
internal sealed class InlineUnknownPacket
{
    [ScribeField(0)]
    [ScribeConverter("scribe-test/never-registered")]
    public int Value { get; set; }
}

[ScribeSerializable]
internal sealed class InlineMismatchPacket
{
    [ScribeField(0)]
    [ScribeConverter("scribe-test/mismatch-int")]
    public string Text { get; set; } = "";
}

public sealed class ScribeInlineConverterTests
{
    static ScribeInlineConverterTests()
    {
        ScribeConverters.Register<int>(
            "scribe-test/inline-int",
            (s, value, field, endian) => ScribeWire.WriteInt32(s, value + 1000 * field.Order, endian, ScribeFormat.Default, "test"),
            (s, field, endian) => ScribeWire.ReadInt32(s, endian, ScribeFormat.Default) - 1000 * field.Order);
        ScribeConverters.Register<string>(
            "scribe-test/inline-string",
            (s, value, field, endian) => ScribeWire.WriteString(s, "#" + (value ?? ""), endian, ScribeLengthPrefix.VarUInt32, 0, ScribeTextEncoding.Utf8, -1, "test"),
            (s, field, endian) => ScribeWire.ReadString(s, endian, ScribeLengthPrefix.VarUInt32, 0, ScribeTextEncoding.Utf8, null, -1, "test").Substring(1));
    }

    [Fact]
    public void Inline_Roundtrip_Reflection_And_Generated()
    {
        var packet = new InlineIntPacket { Id = 7, Offset = 9 };

        var reflection = ScribeSerializer.Serialize(packet);
        var copy = ScribeSerializer.Deserialize<InlineIntPacket>(reflection);
        Assert.Equal(7, copy.Id);
        Assert.Equal(9, copy.Offset);

        using var stream = StreamBuilder.CreateMutable();
        packet.ScribeWriteTo(stream);
        var generatedBytes = stream.ToArraySafe();
        Assert.Equal(reflection, generatedBytes);
        Assert.Equal(9, ScribeSerializer.Deserialize<InlineIntPacket>(generatedBytes).Offset);

        using var read = StreamBuilder.CreateImmutable(reflection);
        var generated = InlineIntPacket.ScribeReadFrom(read);
        Assert.Equal(7, generated.Id);
        Assert.Equal(9, generated.Offset);

        var note = ScribeSerializer.Deserialize<InlineNotePacket>(
            ScribeSerializer.Serialize(new InlineNotePacket { Note = "hi" }));
        Assert.Equal("hi", note.Note);
    }

    [Fact]
    public void Inline_Duplicate_Registration_Throws()
    {
        const string name = "scribe-test/duplicate-probe";
        ScribeConverters.Register<int>(
            name,
            (s, value, field, endian) => { },
            (s, field, endian) => 0);
        var ex = Assert.Throws<ScribeSerializationException>(() =>
            ScribeConverters.Register<int>(
                name,
                (s, value, field, endian) => { },
                (s, field, endian) => 0));
        Assert.Contains("already registered", ex.Message);
    }

    [Fact]
    public void Inline_Unknown_Name_Throws_On_Serialize()
    {
        var ex = Assert.Throws<ScribeSerializationException>(
            () => ScribeSerializer.Serialize(new InlineUnknownPacket()));
        Assert.Contains("unknown inline converter 'scribe-test/never-registered'", ex.Message);
    }

    [Fact]
    public void Inline_Type_Mismatch_Throws_On_Serialize()
    {
        ScribeConverters.Register<int>(
            "scribe-test/mismatch-int",
            (s, value, field, endian) => { },
            (s, field, endian) => 0);
        var ex = Assert.Throws<ScribeSerializationException>(
            () => ScribeSerializer.Serialize(new InlineMismatchPacket { Text = "x" }));
        Assert.Contains("must match exactly", ex.Message);
    }

    [Fact]
    public void Inline_LayoutHash_DumpLayout_And_Inspect()
    {
        var named = ScribeDebug.LayoutHash<InlineIntPacket>();
        var klass = ScribeDebug.LayoutHash<InspectConverted>();
        Assert.NotEqual(named, klass);
        Assert.Equal(named, ScribeDebug.LayoutHash<InlineIntPacket>());

        Assert.Contains("inline converter 'scribe-test/inline-int'", ScribeDebug.DumpLayout<InlineIntPacket>());

        var packet = new InlineIntPacket { Id = 1, Offset = 5 };
        var dump = ScribeDebug.Inspect<InlineIntPacket>(ScribeSerializer.Serialize(packet));
        Assert.Contains(".Offset : inline converter 'scribe-test/inline-int' = 5", dump);
    }
}
