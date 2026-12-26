using System.Reflection;
using StreamScribe.Serialization;

namespace StreamScribe.Tests.Serialization;

// IDL tests: text -> emitted CLR types -> reflection serialization must be
// byte-identical to the hand-written annotated equivalents, schema export
// works on emitted types, and malformed documents fail with SSE.
internal enum IdlColor : byte
{
    Red = 1,
    Green = 2,
}

[ScribeSerializable]
internal sealed class IdlInner
{
    [ScribeField(0)] public int X { get; set; }

    [ScribeField(1)] public string Y { get; set; } = "";
}

[ScribeSerializable]
[ScribeUnionCase(1, typeof(IdlPing))]
[ScribeUnionCase(2, typeof(IdlReading))]
internal abstract class IdlSignal
{
}

[ScribeSerializable]
internal sealed class IdlPing : IdlSignal
{
    [ScribeField(0)] public long Ticks { get; set; }
}

[ScribeSerializable]
internal sealed class IdlReading : IdlSignal
{
    [ScribeField(0)] public double Value { get; set; }

    [ScribeField(1)] public string Text { get; set; } = "";
}

[ScribeSerializable]
internal sealed class IdlOuter
{
    [ScribeField(0)] public int Id { get; set; }

    [ScribeField(1)] public string Name { get; set; } = "";

    [ScribeField(2)] public byte[] Blob { get; set; } = [];

    [ScribeField(3)] public IdlInner Inner { get; set; } = new IdlInner();

    [ScribeField(4)] public int[] Values { get; set; } = [];

    [ScribeField(5)] public IdlColor Favorite { get; set; }

    [ScribeField(6, BitWidth = 2)] public uint Kind { get; set; }

    [ScribeField(6, BitOffset = 2, BitWidth = 3)] public uint Flags { get; set; }

    [ScribeField(7)] public bool Debug { get; set; }

    [ScribeField(8, When = "Debug")] public string Note { get; set; } = "";

    [ScribeField(9)] public IdlSignal Signal { get; set; } = new IdlPing();

    [ScribeField(10, Optional = true)] public int Tail { get; set; }
}

public sealed class ScribeIdlTests
{
    private const string SampleIdl = """
        # sample document
        enum Color : byte { Red = 1, Green = 2 }
        model Inner { 0: int x; 1: string y }
        model Ping { 0: long ticks }
        model Reading { 0: double value; 1: string text }
        union Signal { 1: Ping; 2: Reading }
        model Outer {
          0: int id
          1: string name
          2: bytes blob
          3: Inner inner
          4: int[] values
          5: Color favorite
          6: uint kind (bitWidth=2)
          6: uint flags (bitOffset=2, bitWidth=3)
          7: bool debug
          8: string note (when="debug")
          9: Signal signal
          10: int tail (optional=true)
        }
        """;

    private static byte[] SerializeReflex(Type type, object instance)
    {
        var method = typeof(ScribeSerializer).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .First(m => m.Name == "Serialize" && m.IsGenericMethodDefinition && m.GetParameters().Length == 1);
        return (byte[])method.MakeGenericMethod(type).Invoke(null, [instance])!;
    }

    private static object? DeserializeReflex(Type type, byte[] bytes)
    {
        var method = typeof(ScribeSerializer).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .First(m => m.Name == "Deserialize" && m.IsGenericMethodDefinition && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(byte[]));
        return method.MakeGenericMethod(type).Invoke(null, [bytes]);
    }

    private static void SetField(object instance, string name, object? value)
        => instance.GetType().GetField(name)!.SetValue(instance, value);

    private static object? GetField(object instance, string name)
        => instance.GetType().GetField(name)!.GetValue(instance);

    [Fact]
    public void EmitTypes_Serialize_ByteIdentical_To_HandWritten()
    {
        var document = ScribeIdl.Parse(SampleIdl);
        Assert.Equal(4, document.Models.Count);
        Assert.Single(document.Enums);
        Assert.Single(document.Unions);

        var types = ScribeIdl.EmitTypes(document);
        var outerType = types.First(t => t.Name == "Outer");
        var innerType = types.First(t => t.Name == "Inner");
        var readingType = types.First(t => t.Name == "Reading");
        var colorType = types.First(t => t.Name == "Color");

        var inner = Activator.CreateInstance(innerType)!;
        SetField(inner, "x", -7);
        SetField(inner, "y", "in");

        var reading = Activator.CreateInstance(readingType)!;
        SetField(reading, "value", 2.5);
        SetField(reading, "text", "r");

        var outer = Activator.CreateInstance(outerType)!;
        SetField(outer, "id", 42);
        SetField(outer, "name", "héllo");
        SetField(outer, "blob", new byte[] { 1, 2, 3 });
        SetField(outer, "inner", inner);
        SetField(outer, "values", new[] { 1, -2, 3 });
        SetField(outer, "favorite", Enum.ToObject(colorType, (byte)2));
        SetField(outer, "kind", 2u);
        SetField(outer, "flags", 5u);
        SetField(outer, "debug", true);
        SetField(outer, "note", "n");
        SetField(outer, "signal", reading);
        SetField(outer, "tail", 9);

        var idlBytes = SerializeReflex(outerType, outer);
        Assert.Equal(ScribeSerializer.Serialize(MakeHandOuter()), idlBytes);

        var copy = DeserializeReflex(outerType, idlBytes)!;
        Assert.Equal(42, GetField(copy, "id"));
        Assert.Equal("n", GetField(copy, "note"));
        Assert.Equal(9, GetField(copy, "tail"));
        var signalCopy = GetField(copy, "signal")!;
        Assert.Equal("Reading", signalCopy.GetType().Name);
        Assert.Equal(2.5, GetField(signalCopy, "value"));
    }

    private static IdlOuter MakeHandOuter() => new IdlOuter
    {
        Id = 42,
        Name = "héllo",
        Blob = [1, 2, 3],
        Inner = new IdlInner { X = -7, Y = "in" },
        Values = [1, -2, 3],
        Favorite = IdlColor.Green,
        Kind = 2,
        Flags = 5,
        Debug = true,
        Note = "n",
        Signal = new IdlReading { Value = 2.5, Text = "r" },
        Tail = 9,
    };

    [Fact]
    public void Schema_Exports_Work_On_Emitted_Types()
    {
        var types = ScribeIdl.EmitTypes(ScribeIdl.Parse(SampleIdl));
        var outerType = types.First(t => t.Name == "Outer");
        var signalType = types.First(t => t.Name == "Signal");

        var csharp = ScribeSchema.ToCSharp(outerType);
        Assert.Contains("[ScribeField(0)]", csharp);
        Assert.Contains("When", csharp);
        Assert.Contains("ScribeUnionCase(1, typeof(Ping))", ScribeSchema.ToCSharp(signalType));
        Assert.Contains("\"Outer\"", ScribeSchema.ToJsonSchema(outerType));
    }

    [Fact]
    public void Parse_Errors_Throw()
    {
        Assert.Throws<ScribeSerializationException>(() => ScribeIdl.Parse("model M { 0: nosuch x }"));
        Assert.Throws<ScribeSerializationException>(() => ScribeIdl.Parse("model M { 0: int x; 0: int y }"));
        Assert.Throws<ScribeSerializationException>(() => ScribeIdl.Parse("model M { 0: int x (bogus=1) }"));
        Assert.Throws<ScribeSerializationException>(() => ScribeIdl.Parse("model M { 0: int x"));
        Assert.Throws<ScribeSerializationException>(() => ScribeIdl.Parse("union U { 1: Missing }"));
    }
}
