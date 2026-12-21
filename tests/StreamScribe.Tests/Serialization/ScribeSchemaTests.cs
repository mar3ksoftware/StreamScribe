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

    [Fact]
    public void Python_Emits_Dataclasses_With_Optional_Marks()
    {
        var py = ScribeSchema.ToPython<SchemaOrder>();
        Assert.Contains("from __future__ import annotations", py);
        Assert.Contains("from dataclasses import dataclass", py);
        Assert.Contains("from typing import Optional", py);
        Assert.Contains("@dataclass", py);
        Assert.Contains("class SchemaOrder:", py);
        Assert.Contains("Id: int", py);
        Assert.Contains("Customer: SchemaCustomer", py);
        Assert.Contains("Raw: bytes", py);
        Assert.Contains("HasNote: bool", py);
        Assert.Contains("Note: Optional[str]", py);
        Assert.Contains("class SchemaCustomer:", py);
        Assert.Contains("Level: Optional[int]", py);
    }

    [Fact]
    public void Go_Emits_Structs_With_Json_Tags()
    {
        var go = ScribeSchema.ToGo<SchemaOrder>();
        Assert.Contains("package schema", go);
        Assert.Contains("type SchemaOrder struct {", go);
        Assert.Contains("Id int32 `json:\"Id\"`", go);
        Assert.Contains("Customer SchemaCustomer `json:\"Customer\"`", go);
        Assert.Contains("Raw []byte `json:\"Raw\"`", go);
        Assert.Contains("HasNote bool `json:\"HasNote\"`", go);
        Assert.Contains("Note *string `json:\"Note,omitempty\"`", go);
        Assert.Contains("type SchemaCustomer struct {", go);
        Assert.Contains("Level *int32 `json:\"Level,omitempty\"`", go);
    }

    [Fact]
    public void Rust_Emits_Serde_Structs_With_Option_Marks()
    {
        var rust = ScribeSchema.ToRust<SchemaOrder>();
        Assert.Contains("use serde::{Deserialize, Serialize};", rust);
        Assert.Contains("pub struct SchemaOrder {", rust);
        Assert.Contains("pub Id: i32,", rust);
        Assert.Contains("pub Customer: SchemaCustomer,", rust);
        Assert.Contains("pub Raw: Vec<u8>,", rust);
        Assert.Contains("pub HasNote: bool,", rust);
        Assert.Contains("pub Note: Option<String>,", rust);
        Assert.Contains("pub struct SchemaCustomer {", rust);
        Assert.Contains("pub Level: Option<i32>,", rust);
    }

    [Fact]
    public void Dart_Emits_Classes_With_FromJson()
    {
        var dart = ScribeSchema.ToDart<SchemaOrder>();
        Assert.Contains("class SchemaOrder {", dart);
        Assert.Contains("final int Id;", dart);
        Assert.Contains("final SchemaCustomer Customer;", dart);
        Assert.Contains("final Uint8List Raw;", dart);
        Assert.Contains("final bool HasNote;", dart);
        Assert.Contains("final String? Note;", dart);
        Assert.Contains("factory SchemaOrder.fromJson", dart);
        Assert.Contains("class SchemaCustomer {", dart);
        Assert.Contains("final int? Level;", dart);
    }

    [Fact]
    public void Kotlin_Emits_Data_Classes_With_Nullable_Optionals()
    {
        var kotlin = ScribeSchema.ToKotlin<SchemaOrder>();
        Assert.Contains("import kotlinx.serialization.Serializable", kotlin);
        Assert.Contains("data class SchemaOrder(", kotlin);
        Assert.Contains("val Id: Int,", kotlin);
        Assert.Contains("val Customer: SchemaCustomer,", kotlin);
        Assert.Contains("val Raw: ByteArray,", kotlin);
        Assert.Contains("val HasNote: Boolean,", kotlin);
        Assert.Contains("val Note: String? = null,", kotlin);
        Assert.Contains("data class SchemaCustomer(", kotlin);
        Assert.Contains("val Level: Int? = null,", kotlin);
    }

    [Fact]
    public void CSharp_Emits_Partial_Models_With_Field_Attributes()
    {
        var cs = ScribeSchema.ToCSharp<SchemaOrder>();
        Assert.Contains("public sealed partial class SchemaOrder", cs);
        Assert.Contains("[ScribeField(0)] public int Id { get; set; }", cs);
        Assert.Contains("[ScribeField(1)] public SchemaCustomer Customer { get; set; } = new();", cs);
        Assert.Contains("[ScribeField(2, CountFrom = nameof(Id))] public byte[] Raw { get; set; } = [];", cs);
        Assert.Contains("[ScribeField(4, When = nameof(HasNote))] public string Note { get; set; } = \"\";", cs);
        Assert.Contains("[ScribeField(1, Optional = true)] public int Level { get; set; }", cs);
    }

    [Fact]
    public void Proto_Emits_Messages_With_Numbered_Fields()
    {
        var proto = ScribeSchema.ToProto<SchemaOrder>();
        Assert.Contains("syntax = \"proto3\";", proto);
        Assert.Contains("message SchemaOrder {", proto);
        Assert.Contains("int32 Id = 1;", proto);
        Assert.Contains("SchemaCustomer Customer = 2;", proto);
        Assert.Contains("bytes Raw = 3;", proto);
        Assert.Contains("bool HasNote = 4;", proto);
        Assert.Contains("string Note = 5; // present when HasNote", proto);
        Assert.Contains("optional int32 Level = 2;", proto);
    }

    [Fact]
    public void TypeScriptModel_Emits_DefineModel_With_Wire_Options()
    {
        var ts = ScribeSchema.ToTypeScriptModel<SchemaOrder>();
        Assert.Contains("import { defineModel } from '@mar3ksoftware/streamscribe';", ts);
        Assert.Contains("export const SchemaCustomer = defineModel({", ts);
        Assert.Contains("{ name: 'Id', order: 0, type: 'int32' }", ts);
        Assert.Contains("{ name: 'Customer', order: 1, type: 'model', model: SchemaCustomer }", ts);
        Assert.Contains("{ name: 'Raw', order: 2, type: 'bytes', countFrom: 'Id' }", ts);
        Assert.Contains("{ name: 'Note', order: 4, type: 'string', when: 'HasNote' }", ts);
        Assert.Contains("{ name: 'Level', order: 1, type: 'int32', optional: true }", ts);
        // Nested model is emitted before the model referencing it (const order).
        Assert.True(ts.IndexOf("export const SchemaCustomer", StringComparison.Ordinal)
            < ts.IndexOf("export const SchemaOrder", StringComparison.Ordinal));
    }

    [Fact]
    public void PythonModel_Emits_ScribeModel_Dataclasses_With_Field_Metadata()
    {
        var py = ScribeSchema.ToPythonModel<SchemaOrder>();
        Assert.Contains("from streamscribe import scribe_field, scribe_model", py);
        Assert.Contains("@scribe_model", py);
        Assert.Contains("class SchemaCustomer:", py);
        Assert.Contains("Id: int = scribe_field(order = 0)", py);
        Assert.Contains("Customer: SchemaCustomer = scribe_field(order = 1)", py);
        Assert.Contains("Raw: bytes = scribe_field(order = 2, count_from = \"Id\")", py);
        Assert.Contains("Note: Optional[str] = scribe_field(order = 4, when = \"HasNote\")", py);
        Assert.Contains("Level: Optional[int] = scribe_field(order = 1, optional = True)", py);
    }

    [Fact]
    public void GoModel_Emits_Structs_With_Scribe_Tags()
    {
        var go = ScribeSchema.ToGoModel<SchemaOrder>();
        Assert.Contains("package schema", go);
        Assert.Contains("type SchemaOrder struct {", go);
        Assert.Contains("Id int32 `scribe:\"0\"`", go);
        Assert.Contains("Customer SchemaCustomer `scribe:\"1\"`", go);
        Assert.Contains("Raw []byte `scribe:\"2,countfrom=Id\"`", go);
        Assert.Contains("*string `scribe:\"4,when=HasNote\"`", go);
        Assert.Contains("*int32 `scribe:\"1,optional\"`", go);
    }

    private static string RequiredArray(string schema)
    {
        var start = schema.IndexOf("\"required\":[", StringComparison.Ordinal);
        var end = schema.IndexOf(']', start);
        return schema.Substring(start, end - start + 1);
    }
}
