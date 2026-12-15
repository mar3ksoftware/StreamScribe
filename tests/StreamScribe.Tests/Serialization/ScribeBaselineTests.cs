using StreamScribe.Serialization;

namespace StreamScribe.Tests.Serialization;

// Baseline tests: DumpBaseline captures the wire-relevant shape (member
// orders, union case sets); VerifyBaseline enforces the evolution policy:
// removals, renumbers and new *required* members fail, while added-optional
// members and brand-new types pass. The Roslyn SS1014 check mirrors the same
// policy at compile time against a checked-in ScribeBaseline.txt.
[ScribeSerializable]
internal sealed class BaselineDoc
{
    [ScribeField(0)] public string Title { get; set; } = "";

    [ScribeField(1)] public int Level { get; set; }
}

[ScribeSerializable]
internal sealed class BaselineOptDoc
{
    [ScribeField(0)] public string Title { get; set; } = "";

    [ScribeField(1, Optional = true)] public int Level { get; set; }
}

[ScribeSerializable]
[ScribeUnionCase(1, typeof(BaselineCircle))]
[ScribeUnionCase(2, typeof(BaselineRect))]
internal abstract class BaselineShape
{
}

[ScribeSerializable]
internal sealed class BaselineCircle : BaselineShape
{
    [ScribeField(0)] public int Radius { get; set; }
}

[ScribeSerializable]
internal sealed class BaselineRect : BaselineShape
{
    [ScribeField(0)] public int Width { get; set; }
}

public sealed class ScribeBaselineTests
{
    [Fact]
    public void DumpBaseline_Is_Stable_And_Verify_Passes()
    {
        var first = ScribeDebug.DumpBaseline(typeof(BaselineDoc), typeof(BaselineShape));
        var second = ScribeDebug.DumpBaseline(new[] { typeof(BaselineShape), typeof(BaselineDoc) });
        Assert.Equal(first, second);

        var name = typeof(BaselineDoc).FullName!;
        Assert.Contains(name + ".Title: 0", first);
        Assert.Contains(name + ".Level: 1", first);

        var shape = typeof(BaselineShape).FullName!;
        Assert.Contains(shape + "#1: " + typeof(BaselineCircle).FullName, first);
        Assert.Contains(shape + "#2: " + typeof(BaselineRect).FullName, first);

        // Case payloads are followed transitively, so their members appear too.
        Assert.Contains(typeof(BaselineCircle).FullName + ".Radius: 0", first);
        Assert.Contains(typeof(BaselineRect).FullName + ".Width: 0", first);

        ScribeDebug.VerifyBaseline(first, typeof(BaselineDoc), typeof(BaselineShape));
    }

    [Fact]
    public void VerifyBaseline_Removed_Member_Throws()
    {
        var baseline = ScribeDebug.DumpBaseline(typeof(BaselineDoc));
        var tampered = baseline + "\n" + typeof(BaselineDoc).FullName + ".Phantom: 5";
        var ex = Assert.Throws<ScribeSerializationException>(
            () => ScribeDebug.VerifyBaseline(tampered, typeof(BaselineDoc)));
        Assert.Contains("was removed", ex.Message);
        Assert.Contains("Phantom", ex.Message);
    }

    [Fact]
    public void VerifyBaseline_Renumber_Throws()
    {
        var name = typeof(BaselineDoc).FullName!;
        var baseline = ScribeDebug.DumpBaseline(typeof(BaselineDoc));
        var tampered = baseline.Replace(name + ".Title: 0", name + ".Title: 7", StringComparison.Ordinal);
        var ex = Assert.Throws<ScribeSerializationException>(
            () => ScribeDebug.VerifyBaseline(tampered, typeof(BaselineDoc)));
        Assert.Contains("moved from order 7 to 0", ex.Message);
    }

    [Fact]
    public void VerifyBaseline_New_Required_Member_Throws()
    {
        var name = typeof(BaselineDoc).FullName!;
        var baseline = ScribeDebug.DumpBaseline(typeof(BaselineDoc));
        var trimmed = string.Join("\n", baseline.Split('\n')
            .Where(l => !l.Trim().Equals(name + ".Level: 1", StringComparison.Ordinal)));
        var ex = Assert.Throws<ScribeSerializationException>(
            () => ScribeDebug.VerifyBaseline(trimmed, typeof(BaselineDoc)));
        Assert.Contains("new and required", ex.Message);
        Assert.Contains("Level", ex.Message);
    }

    [Fact]
    public void VerifyBaseline_Added_Optional_Passes()
    {
        var name = typeof(BaselineOptDoc).FullName!;
        var baseline = ScribeDebug.DumpBaseline(typeof(BaselineOptDoc));
        var trimmed = string.Join("\n", baseline.Split('\n')
            .Where(l => !l.Trim().Equals(name + ".Level: 1", StringComparison.Ordinal)));
        ScribeDebug.VerifyBaseline(trimmed, typeof(BaselineOptDoc));
    }

    [Fact]
    public void VerifyBaseline_New_Type_Passes_But_Removed_Type_Throws()
    {
        var baseline = ScribeDebug.DumpBaseline(typeof(BaselineDoc));

        // A brand-new protocol entry point cannot change existing bytes.
        ScribeDebug.VerifyBaseline(baseline, typeof(BaselineDoc), typeof(BaselineOptDoc));

        var both = ScribeDebug.DumpBaseline(typeof(BaselineDoc), typeof(BaselineOptDoc));
        var ex = Assert.Throws<ScribeSerializationException>(
            () => ScribeDebug.VerifyBaseline(both, typeof(BaselineDoc)));
        Assert.Contains("no longer reachable", ex.Message);
    }

    [Fact]
    public void VerifyBaseline_Union_Case_Change_Throws()
    {
        var shape = typeof(BaselineShape).FullName!;
        var circle = typeof(BaselineCircle).FullName!;
        var baseline = ScribeDebug.DumpBaseline(typeof(BaselineShape));
        var tampered = baseline.Replace(shape + "#1: " + circle, shape + "#9: " + circle, StringComparison.Ordinal);
        var ex = Assert.Throws<ScribeSerializationException>(
            () => ScribeDebug.VerifyBaseline(tampered, typeof(BaselineShape)));
        Assert.Contains("changed case set", ex.Message);
    }

    [Fact]
    public void VerifyBaseline_Malformed_Throws()
    {
        var ex = Assert.Throws<ScribeSerializationException>(
            () => ScribeDebug.VerifyBaseline("this is not a baseline", typeof(BaselineDoc)));
        Assert.Contains("Malformed baseline", ex.Message);
    }
}
