using System.Reflection;
using StreamScribe.Serialization;
using StreamScribe.Stream;

namespace StreamScribe.Tests.Serialization;

// Union tests: a VarUInt32 discriminator tag selects the case on both backends.
// Valid hierarchies are partial (generated fast path); invalid ones are
// non-partial so only the reflection backend validates them at runtime.
[ScribeSerializable]
[ScribeUnionCase(1, typeof(Circle))]
[ScribeUnionCase(2, typeof(Rect))]
internal abstract partial class Shape
{
}

[ScribeSerializable]
internal sealed partial class Circle : Shape
{
    [ScribeField(0)] public int Radius { get; set; }
}

[ScribeSerializable]
internal sealed partial class Rect : Shape
{
    [ScribeField(0)] public int Width { get; set; }

    [ScribeField(1)] public int Height { get; set; }
}

internal sealed class Triangle : Shape
{
}

[ScribeSerializable]
[ScribeUnionCase(1, typeof(DupA))]
[ScribeUnionCase(1, typeof(DupB))]
internal abstract class DupRoot
{
}

[ScribeSerializable]
internal sealed class DupA : DupRoot
{
    [ScribeField(0)] public int X { get; set; }
}

[ScribeSerializable]
internal sealed class DupB : DupRoot
{
    [ScribeField(0)] public int Y { get; set; }
}

[ScribeSerializable]
[ScribeUnionCase(1, typeof(string))]
internal abstract class BadCaseRoot
{
}

[ScribeSerializable]
[ScribeUnionCase(1, typeof(Circle))]
internal abstract class RootWithMembers
{
    [ScribeField(0)] public int Id { get; set; }
}

public sealed class ScribeUnionTests
{
    private static readonly BindingFlags AnyInstance =
        BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    [Fact]
    public void Case_Roundtrips_With_Tag_Prefix_On_Both_Backends()
    {
        var bytes = ScribeSerializer.Serialize<Shape>(new Circle { Radius = 5 });
        Assert.Equal(new byte[] { 0x01, 0x05, 0x00, 0x00, 0x00 }, bytes);

        var back = ScribeSerializer.Deserialize<Shape>(bytes);
        var circle = Assert.IsType<Circle>(back);
        Assert.Equal(5, circle.Radius);

        using var stream = StreamBuilder.CreateMutable();
        typeof(Shape).GetMethod("ScribeWriteTo", AnyInstance)!.Invoke(new Circle { Radius = 5 }, new object[] { stream });
        Assert.Equal(bytes, stream.ToArraySafe());

        var generated = Shape.ScribeReadFrom(StreamBuilder.CreateImmutable(bytes));
        Assert.Equal(5, Assert.IsType<Circle>(generated).Radius);
    }

    [Fact]
    public void Second_Case_Roundtrips()
    {
        var value = new Rect { Width = 3, Height = 4 };
        var reflection = ScribeSerializer.Serialize<Shape>(value);

        using var stream = StreamBuilder.CreateMutable();
        typeof(Shape).GetMethod("ScribeWriteTo", AnyInstance)!.Invoke(value, new object[] { stream });
        Assert.Equal(reflection, stream.ToArraySafe());

        var back = Assert.IsType<Rect>(ScribeSerializer.Deserialize<Shape>(reflection));
        Assert.Equal(3, back.Width);
        Assert.Equal(4, back.Height);
    }

    [Fact]
    public void Unknown_Tag_Reports_Version_Skew()
    {
        var exception = Assert.Throws<ScribeSerializationException>(
            () => ScribeSerializer.Deserialize<Shape>(new byte[] { 0x63 }));
        Assert.Contains("99", exception.Message);
    }

    [Fact]
    public void Unlisted_Runtime_Type_Throws()
    {
        Assert.Throws<ScribeSerializationException>(
            () => ScribeSerializer.Serialize<Shape>(new Triangle()));
    }

    [Fact]
    public void Duplicate_Tag_Throws_And_Generates_Nothing()
    {
        Assert.Throws<ScribeSerializationException>(
            () => ScribeSerializer.Serialize<DupRoot>(new DupA()));
        Assert.Null(typeof(DupRoot).GetMethod(
            "ScribeWriteTo", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public));
    }

    [Fact]
    public void NonSerializable_Case_Throws()
    {
        // LayoutHash builds the plan without needing a value (the root is abstract).
        Assert.Throws<ScribeSerializationException>(
            () => ScribeDebug.LayoutHash<BadCaseRoot>());
    }

    [Fact]
    public void Root_With_Members_Throws()
    {
        Assert.Throws<ScribeSerializationException>(
            () => ScribeDebug.LayoutHash<RootWithMembers>());
    }
}
