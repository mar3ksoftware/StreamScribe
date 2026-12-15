using StreamScribe.Serialization;

namespace StreamScribe.Tests.Serialization;

// Schema export tests: JSON Schema and TypeScript describe the JSON projection
// of a model (names, JSON types, required vs optional), not the byte layout.
[ScribeSerializable]
internal sealed class SchemaCustomer
{
    [ScribeField(0)] public string Name { get; set; } = "";

    [ScribeField(1, Optional = true)] public int Level { get; set; }
}

[ScribeSerializable]
internal sealed class SchemaOrder
{
    [ScribeField(0)] public int Id { get; set; }

    [ScribeField(1)] public SchemaCustomer Customer { get; set; } = new SchemaCustomer();

    [ScribeField(2, CountFrom = nameof(Id))] public byte[] Raw { get; set; } = [];

    [ScribeField(3)] public bool HasNote { get; set; }

    [ScribeField(4, When = nameof(HasNote))] public string Note { get; set; } = "";
}

public sealed class ScribeSchemaTests
{
    [Fact]
    public void JsonSchema_Has_Draft_Title_Properties_And_Required()
    {
        var schema = ScribeSchema.ToJsonSchema<SchemaOrder>();
        Assert.Contains("\"$schema\":\"https://json-schema.org/draft/2020-12/schema\"", schema);
        Assert.Contains("\"title\":\"SchemaOrder\"", schema);
        Assert.Contains("\"Id\":{\"type\":\"integer\"}", schema);
        Assert.Contains("\"Customer\":{\"$ref\":\"#/$defs/SchemaCustomer\"}", schema);
        Assert.Contains("\"Raw\":{\"type\":\"string\",\"contentEncoding\":\"base64\"}", schema);
        Assert.Contains("\"required\":[\"Id\",\"Customer\",\"Raw\",\"HasNote\"]", schema);
        Assert.DoesNotContain("\"Note\"", RequiredArray(schema));
        Assert.Contains("\"$defs\":{\"SchemaCustomer\":{\"type\":\"object\"", schema);
    }

    [Fact]
    public void JsonSchema_Optional_Member_Is_Not_Required()
    {
        var schema = ScribeSchema.ToJsonSchema<SchemaCustomer>();
        Assert.Contains("\"Level\":{\"type\":\"integer\"}", schema);
        Assert.Contains("\"required\":[\"Name\"]", schema);
    }

    [Fact]
    public void TypeScript_Emits_Interfaces_With_Optional_Marks()
    {
        var ts = ScribeSchema.ToTypeScript<SchemaOrder>();
        Assert.Contains("export interface SchemaOrder {", ts);
        Assert.Contains("Id: number;", ts);
        Assert.Contains("Customer: SchemaCustomer;", ts);
        Assert.Contains("Raw: Uint8Array;", ts);
        Assert.Contains("HasNote: boolean;", ts);
        Assert.Contains("Note?: string;", ts);
        Assert.Contains("export interface SchemaCustomer {", ts);
        Assert.Contains("Level?: number;", ts);
    }

    private static string RequiredArray(string schema)
    {
        var start = schema.IndexOf("\"required\":[", StringComparison.Ordinal);
        var end = schema.IndexOf(']', start);
        return schema.Substring(start, end - start + 1);
    }
}
