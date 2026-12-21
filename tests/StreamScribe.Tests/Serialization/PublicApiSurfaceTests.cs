using System.Reflection;
using StreamScribe.Serialization;

namespace StreamScribe.Tests.Serialization;

// Public API surface guard: the load-bearing entry points (serializer,
// schema exporters, framing/tagged scanning, debug inspection, attributes)
// must keep existing with compatible shapes across releases. This is a
// curated smoke list, not a full surface snapshot — add entries here when a
// new public API becomes part of the contract.
public sealed class PublicApiSurfaceTests
{
    private static void RequireMethod(Type type, string name, int parameterCount = -1)
    {
        var found = type
            .GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance)
            .Any(method => method.Name == name
                && (parameterCount < 0 || method.GetParameters().Length == parameterCount));
        Assert.True(found, $"{type.FullName}.{name}({(parameterCount < 0 ? "…or…" : parameterCount.ToString())}) is missing from the public API.");
    }

    [Fact]
    public void Serializer_EntryPoints_Exist()
    {
        RequireMethod(typeof(ScribeSerializer), "Serialize", 1);
        RequireMethod(typeof(ScribeSerializer), "Deserialize", 1);
        RequireMethod(typeof(ScribeSerializer), "Deserialize", 2);
    }

    [Fact]
    public void Schema_Exporters_Exist()
    {
        RequireMethod(typeof(ScribeSchema), "ToJsonSchema", 1);
        RequireMethod(typeof(ScribeSchema), "ToTypeScript", 1);
        RequireMethod(typeof(ScribeSchema), "ToPython", 1);
        RequireMethod(typeof(ScribeSchema), "ToGo", 1);
        RequireMethod(typeof(ScribeSchema), "ToRust", 1);
        RequireMethod(typeof(ScribeSchema), "ToDart", 1);
        RequireMethod(typeof(ScribeSchema), "ToKotlin", 1);
        RequireMethod(typeof(ScribeSchema), "ToCSharp", 1);
        RequireMethod(typeof(ScribeSchema), "ToProto", 1);
        RequireMethod(typeof(ScribeSchema), "ToTypeScriptModel", 1);
        RequireMethod(typeof(ScribeSchema), "ToPythonModel", 1);
        RequireMethod(typeof(ScribeSchema), "ToGoModel", 1);
    }

    [Fact]
    public void Framing_Tagged_And_Debug_EntryPoints_Exist()
    {
        RequireMethod(typeof(ScribeFraming), "ScanFrames");
        RequireMethod(typeof(ScribeFraming), "WriteMessageAsync");
        RequireMethod(typeof(ScribeTagged), "ScanFields");
        RequireMethod(typeof(ScribeDebug), "InspectEntries");
        RequireMethod(typeof(ScribeDebug), "Inspect");
        RequireMethod(typeof(ScribeDebug), "DumpBaseline");
        RequireMethod(typeof(ScribeDebug), "VerifyBaseline");
        RequireMethod(typeof(ScribeDebug), "LayoutHash");
    }

    [Fact]
    public void Attribute_Surface_Exists()
    {
        Assert.NotNull(typeof(ScribeSerializableAttribute));
        Assert.NotNull(typeof(ScribeFieldAttribute).GetConstructor([typeof(int)]));
        Assert.NotNull(typeof(ScribeIgnoreAttribute));
        Assert.NotNull(typeof(ScribeSerializationException));
    }
}
