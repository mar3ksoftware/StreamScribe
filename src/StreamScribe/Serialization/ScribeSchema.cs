using System.Text;

namespace StreamScribe.Serialization;

/// <summary>
/// Exports a model's JSON shape as JSON Schema (draft 2020-12) and as TypeScript
/// interfaces. Useful for cross-language consumers, config-file validation and
/// documentation.
/// </summary>
/// <remarks>
/// <para>
/// These schemas describe the model's <em>JSON projection</em> (property names and
/// JSON types), not the byte layout — wire details (endianness, bit packing, framing)
/// are intentionally absent. Properties that may be missing on the wire
/// (<c>Optional</c> or <c>When</c> members) are not listed in <c>required</c> and
/// become optional (<c>?</c>) in TypeScript.
/// </para>
/// <para>
/// Enums are numeric on the wire, so they map to <c>integer</c> with an <c>enum</c>
/// value list (JSON Schema) and to a numeric literal union (TypeScript).
/// <c>byte[]</c> maps to base64 (<c>contentEncoding</c>) / <c>Uint8Array</c>.
/// 64-bit integers map to TypeScript <c>bigint</c> because <c>number</c> cannot hold
/// them exactly.
/// </para>
/// <para>
/// Python dataclasses (<see cref="ToPython(Type)"/>) and Go structs
/// (<see cref="ToGo(Type)"/>) describe the same JSON projection: optional members
/// become <c>Optional[...]</c> / pointers, enums become <c>IntEnum</c> / typed
/// constants, and unions become a <c>Union[...]</c> alias / an empty interface.
/// </para>
/// <para>
/// Rust serde structs (<see cref="ToRust(Type)"/>), Dart classes with
/// <c>fromJson</c>/<c>toJson</c> (<see cref="ToDart(Type)"/>) and Kotlin
/// kotlinx.serialization data classes (<see cref="ToKotlin(Type)"/>) describe the
/// same projection: optional members become <c>Option&lt;T&gt;</c> / <c>T?</c>,
/// enums carry their numeric values (<c>#[repr]</c> / a <c>value</c> extension /
/// a constructor property), and unions become an untagged enum / a typedef /
/// a typealias.
/// </para>
/// <para>
/// C# model classes (<see cref="ToCSharp(Type)"/>) are the exception: they carry the
/// wire attributes (<c>[ScribeField]</c> orders, <c>When</c>, <c>Optional</c>,
/// bit fields) so generated companions mirror the byte layout. The proto3 schema
/// (<see cref="ToProto(Type)"/>) likewise describes field layout only — StreamScribe
/// wire bytes are not protobuf encoding.
/// </para>
/// <para>
/// The <c>*Model</c> generators (<see cref="ToTypeScriptModel(Type)"/>,
/// <see cref="ToPythonModel(Type)"/>, <see cref="ToGoModel(Type)"/>, like
/// <see cref="ToCSharp(Type)"/>) carry the wire options in each language's native
/// annotated idiom — <c>defineModel</c> calls, <c>@scribe_model</c> dataclasses and
/// <c>scribe:"..."</c> struct tags — so the output can be pasted into a project and
/// used with the matching StreamScribe runtime directly.
/// </para>
/// </remarks>
public static class ScribeSchema
{
    /// <summary>
    /// Gets the JSON Schema (draft 2020-12) of model <c>T</c>'s JSON projection.
    /// </summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <returns>The schema document as a JSON string.</returns>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>
    public static string ToJsonSchema<T>()
    {
        return ToJsonSchema(typeof(T));
    }

    /// <summary>
    /// Gets the JSON Schema (draft 2020-12) of a model's JSON projection.
    /// </summary>
    /// <param name="type">The annotated model type.</param>
    /// <returns>The schema document as a JSON string.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <c>null</c>.</exception>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>
    public static string ToJsonSchema(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var plan = ScribeSerializer.GetPlan(type);
        var defs = new Dictionary<string, ScribeTypePlan>(StringComparer.Ordinal);
        CollectDefs(plan, defs);

        var output = new StringBuilder();
        output.Append("{\"$schema\":\"https://json-schema.org/draft/2020-12/schema\",");
        output.Append("\"$id\":\"https://streamscribe/").Append(type.FullName).Append("\",");
        output.Append("\"title\":").Append(JsonString(type.Name)).Append(',');
        if (plan.IsUnion)
        {
            output.Append("\"oneOf\":[");
            for (var i = 0; i < plan.UnionCases.Length; i++)
            {
                if (i > 0)
                {
                    output.Append(',');
                }

                output.Append("{\"$ref\":\"#/$defs/").Append(plan.UnionCases[i].CaseType.Name).Append("\"}");
            }

            output.Append(']');
        }
        else
        {
            AppendObjectSchema(output, plan);
        }
        if (defs.Count > 0)
        {
            output.Append(",\"$defs\":{");
            var first = true;
            foreach (var nested in defs.Values.OrderBy(p => p.Type.FullName, StringComparer.Ordinal))
            {
                if (!first)
                {
                    output.Append(',');
                }

                first = false;
                output.Append(JsonString(nested.Type.Name)).Append(":{");
                AppendObjectSchema(output, nested);
                output.Append('}');
            }

            output.Append('}');
        }

        output.Append('}');
        return output.ToString();
    }

    /// <summary>
    /// Gets TypeScript interfaces for model <c>T</c> and every nested model it uses.
    /// </summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <returns>TypeScript source: one <c>export interface</c> per model plus one <c>export type</c> per enum.</returns>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>
    public static string ToTypeScript<T>()
    {
        return ToTypeScript(typeof(T));
    }

    /// <summary>
    /// Gets TypeScript interfaces for a model and every nested model it uses.
    /// </summary>
    /// <param name="type">The annotated model type.</param>
    /// <returns>TypeScript source: one <c>export interface</c> per model plus one <c>export type</c> per enum.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <c>null</c>.</exception>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>
    public static string ToTypeScript(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var plan = ScribeSerializer.GetPlan(type);
        var ordered = new List<ScribeTypePlan> { plan };
        var seen = new HashSet<string>(StringComparer.Ordinal) { plan.Type.FullName ?? plan.Type.Name };
        CollectPlans(plan, ordered, seen);

        var output = new StringBuilder();
        foreach (var model in ordered)
        {
            if (model.IsUnion)
            {
                output.Append("export type ").Append(model.Type.Name).Append(" = ");
                output.Append(string.Join(" | ", model.UnionCases.Select(c => c.CaseType.Name)));
                output.AppendLine(";");
                continue;
            }

            output.Append("export interface ").Append(model.Type.Name).AppendLine(" {");
            foreach (var member in model.Members)
            {
                output.Append("  ").Append(member.Name);
                if (member.IsOptional || member.WhenSourceName is not null)
                {
                    output.Append('?');
                }

                output.Append(": ").Append(TypeScriptType(member)).AppendLine(";");
            }

            output.AppendLine("}");
        }

        foreach (var enumType in ordered
            .SelectMany(p => p.Members.Select(m => m.MemberType))
            .Concat(ordered.SelectMany(p => p.Members.Select(m => m.ElementType)))
            .Distinct()
            .Where(t => t.IsEnum)
            .OrderBy(t => t.FullName, StringComparer.Ordinal))
        {
            output.Append("export type ").Append(enumType.Name).Append(" = ");
            output.Append(string.Join(" | ", Enum.GetValues(enumType).Cast<object>().Select(Convert.ToInt64)));
            output.AppendLine(";");
        }

        return output.ToString();
    }

    /// <summary>
    /// Gets Python dataclasses for model <c>T</c> and every nested model it uses.
    /// </summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <returns>Python source: one <c>@dataclass</c> per model, one <c>IntEnum</c> per enum.</returns>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>
    public static string ToPython<T>()
    {
        return ToPython(typeof(T));
    }

    /// <summary>
    /// Gets Python dataclasses for a model and every nested model it uses.
    /// </summary>
    /// <param name="type">The annotated model type.</param>
    /// <returns>Python source: one <c>@dataclass</c> per model, one <c>IntEnum</c> per enum.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <c>null</c>.</exception>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>
    public static string ToPython(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var plan = ScribeSerializer.GetPlan(type);
        var ordered = new List<ScribeTypePlan> { plan };
        var seen = new HashSet<string>(StringComparer.Ordinal) { plan.Type.FullName ?? plan.Type.Name };
        CollectPlans(plan, ordered, seen);
        var enums = SchemaEnumTypes(ordered);

        var needsOptional = ordered.Any(p => p.Members.Any(m => m.IsOptional || m.WhenSourceName is not null));
        var needsUnion = ordered.Any(p => p.IsUnion);

        var output = new StringBuilder();
        output.AppendLine("# Generated by ScribeSchema.ToPython — describes the JSON projection, not the wire bytes.");
        output.AppendLine("# Optional members (Optional / When) are Optional[...] with no default: pass None explicitly when constructing.");
        output.AppendLine("from __future__ import annotations");
        output.AppendLine();
        if (ordered.Any(p => !p.IsUnion))
        {
            output.AppendLine("from dataclasses import dataclass");
        }

        if (enums.Count > 0)
        {
            output.AppendLine("from enum import IntEnum");
        }

        var typing = new List<string>();
        if (needsOptional)
        {
            typing.Add("Optional");
        }

        if (needsUnion)
        {
            typing.Add("Union");
        }

        if (typing.Count > 0)
        {
            output.Append("from typing import ").AppendLine(string.Join(", ", typing));
        }

        output.AppendLine();
        foreach (var model in ordered)
        {
            if (model.IsUnion)
            {
                output.Append(model.Type.Name).Append(" = Union[");
                output.Append(string.Join(", ", model.UnionCases.Select(c => c.CaseType.Name)));
                output.AppendLine("]");
                output.AppendLine();
                continue;
            }

            output.AppendLine("@dataclass");
            output.Append("class ").Append(model.Type.Name).AppendLine(":");
            if (model.Members.Length == 0)
            {
                output.AppendLine("    pass");
            }

            foreach (var member in model.Members)
            {
                var memberType = PythonType(member);
                if (member.IsOptional || member.WhenSourceName is not null)
                {
                    memberType = "Optional[" + memberType + "]";
                }

                output.Append("    ").Append(member.Name).Append(": ").AppendLine(memberType);
            }

            output.AppendLine();
        }

        foreach (var enumType in enums)
        {
            output.Append("class ").Append(enumType.Name).AppendLine("(IntEnum):");
            var names = Enum.GetNames(enumType);
            var values = Enum.GetValues(enumType).Cast<object>().Select(Convert.ToInt64).ToArray();
            if (names.Length == 0)
            {
                output.AppendLine("    pass");
            }

            for (var i = 0; i < names.Length; i++)
            {
                output.Append("    ").Append(names[i]).Append(" = ").AppendLine(values[i].ToString());
            }

            output.AppendLine();
        }

        return output.ToString();
    }

    /// <summary>
    /// Gets Go structs for model <c>T</c> and every nested model it uses.
    /// </summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <returns>Go source in package <c>schema</c>: one struct per model, typed constants per enum.</returns>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>
    public static string ToGo<T>()
    {
        return ToGo(typeof(T));
    }

    /// <summary>
    /// Gets Go structs for a model and every nested model it uses.
    /// </summary>
    /// <param name="type">The annotated model type.</param>
    /// <returns>Go source in package <c>schema</c>: one struct per model, typed constants per enum.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <c>null</c>.</exception>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>
    public static string ToGo(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var plan = ScribeSerializer.GetPlan(type);
        var ordered = new List<ScribeTypePlan> { plan };
        var seen = new HashSet<string>(StringComparer.Ordinal) { plan.Type.FullName ?? plan.Type.Name };
        CollectPlans(plan, ordered, seen);
        var enums = SchemaEnumTypes(ordered);

        var output = new StringBuilder();
        output.AppendLine("// Code generated by ScribeSchema.ToGo — describes the JSON projection, not the wire bytes. DO NOT EDIT.");
        output.AppendLine("package schema");
        output.AppendLine();
        foreach (var model in ordered)
        {
            if (model.IsUnion)
            {
                output.Append("// ").Append(model.Type.Name).Append(" is a union of: ");
                output.Append(string.Join(", ", model.UnionCases.Select(c => c.CaseType.Name)));
                output.AppendLine(". On the wire it is discriminated by tag; there is no single Go type.");
                output.Append("type ").Append(model.Type.Name).AppendLine(" interface{}");
                output.AppendLine();
                continue;
            }

            output.Append("type ").Append(model.Type.Name).AppendLine(" struct {");
            foreach (var member in model.Members)
            {
                var optional = member.IsOptional || member.WhenSourceName is not null;
                var memberType = GoType(member);
                if (optional)
                {
                    memberType = "*" + memberType;
                }

                output.Append('\t').Append(member.Name).Append(' ').Append(memberType);
                output.Append(" `json:\"").Append(member.Name);
                if (optional)
                {
                    output.Append(",omitempty");
                }

                output.AppendLine("\"`");
            }

            output.AppendLine("}");
            output.AppendLine();
        }

        foreach (var enumType in enums)
        {
            output.Append("type ").Append(enumType.Name).Append(' ').Append(GoEnumUnderlying(enumType)).AppendLine();
            output.AppendLine("const (");
            var names = Enum.GetNames(enumType);
            var values = Enum.GetValues(enumType).Cast<object>().Select(Convert.ToInt64).ToArray();
            for (var i = 0; i < names.Length; i++)
            {
                output.Append('\t').Append(enumType.Name).Append(names[i]).Append(' ').Append(enumType.Name);
                output.Append(" = ").AppendLine(values[i].ToString());
            }

            output.AppendLine(")");
            output.AppendLine();
        }

        return output.ToString();
    }

    /// <summary>
    /// Gets Rust (serde) structs for model <c>T</c> and every nested model it uses.
    /// </summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <returns>Rust source: one serde struct per model, one repr enum per enum.</returns>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>
    public static string ToRust<T>()
    {
        return ToRust(typeof(T));
    }

    /// <summary>
    /// Gets Rust (serde) structs for a model and every nested model it uses.
    /// </summary>
    /// <param name="type">The annotated model type.</param>
    /// <returns>Rust source: one serde struct per model, one repr enum per enum.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <c>null</c>.</exception>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>
    public static string ToRust(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var plan = ScribeSerializer.GetPlan(type);
        var ordered = new List<ScribeTypePlan> { plan };
        var seen = new HashSet<string>(StringComparer.Ordinal) { plan.Type.FullName ?? plan.Type.Name };
        CollectPlans(plan, ordered, seen);
        var enums = SchemaEnumTypes(ordered);

        var output = new StringBuilder();
        output.AppendLine("// Code generated by ScribeSchema.ToRust — describes the JSON projection, not the wire bytes. DO NOT EDIT.");
        output.AppendLine("use serde::{Deserialize, Serialize};");
        output.AppendLine();
        foreach (var model in ordered)
        {
            if (model.IsUnion)
            {
                output.AppendLine("#[derive(Debug, Clone, PartialEq, Serialize, Deserialize)]");
                output.AppendLine("#[serde(untagged)]");
                output.Append("pub enum ").Append(model.Type.Name).AppendLine(" {");
                foreach (var c in model.UnionCases)
                {
                    output.Append("    ").Append(c.CaseType.Name).Append("(Box<").Append(c.CaseType.Name).AppendLine(">),");
                }

                output.AppendLine("}");
                output.AppendLine();
                continue;
            }

            output.AppendLine("#[derive(Debug, Clone, PartialEq, Serialize, Deserialize)]");
            output.AppendLine("#[allow(non_snake_case)]");
            output.Append("pub struct ").Append(model.Type.Name).AppendLine(" {");
            foreach (var member in model.Members)
            {
                var memberType = RustType(member);
                if (member.IsOptional || member.WhenSourceName is not null)
                {
                    memberType = "Option<" + memberType + ">";
                }

                output.Append("    pub ").Append(member.Name).Append(": ").Append(memberType).AppendLine(",");
            }

            output.AppendLine("}");
            output.AppendLine();
        }

        foreach (var enumType in enums)
        {
            output.AppendLine("#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, Deserialize)]");
            output.Append("#[repr(").Append(RustEnumUnderlying(enumType)).AppendLine(")]");
            output.Append("pub enum ").Append(enumType.Name).AppendLine(" {");
            var names = Enum.GetNames(enumType);
            var values = Enum.GetValues(enumType).Cast<object>().Select(Convert.ToInt64).ToArray();
            for (var i = 0; i < names.Length; i++)
            {
                output.Append("    ").Append(names[i]).Append(" = ").Append(values[i].ToString()).AppendLine(",");
            }

            output.AppendLine("}");
            output.AppendLine();
        }

        return output.ToString();
    }

    /// <summary>
    /// Gets Dart classes for model <c>T</c> and every nested model it uses.
    /// </summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <returns>Dart source: one class with <c>fromJson</c>/<c>toJson</c> per model.</returns>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>
    public static string ToDart<T>()
    {
        return ToDart(typeof(T));
    }

    /// <summary>
    /// Gets Dart classes for a model and every nested model it uses.
    /// </summary>
    /// <param name="type">The annotated model type.</param>
    /// <returns>Dart source: one class with <c>fromJson</c>/<c>toJson</c> per model.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <c>null</c>.</exception>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>
    public static string ToDart(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var plan = ScribeSerializer.GetPlan(type);
        var ordered = new List<ScribeTypePlan> { plan };
        var seen = new HashSet<string>(StringComparer.Ordinal) { plan.Type.FullName ?? plan.Type.Name };
        CollectPlans(plan, ordered, seen);
        var enums = SchemaEnumTypes(ordered);

        var output = new StringBuilder();
        output.AppendLine("// Code generated by ScribeSchema.ToDart — describes the JSON projection, not the wire bytes. DO NOT EDIT.");
        if (ordered.Any(p => p.Members.Any(m => m.Kind == ScribeMemberKind.Bytes)))
        {
            output.AppendLine("import 'dart:typed_data';");
        }

        output.AppendLine();
        foreach (var model in ordered)
        {
            if (model.IsUnion)
            {
                output.Append("// ").Append(model.Type.Name).Append(" is a union of: ");
                output.Append(string.Join(", ", model.UnionCases.Select(c => c.CaseType.Name)));
                output.AppendLine(". On the wire it is discriminated by tag; there is no single Dart type.");
                output.Append("typedef ").Append(model.Type.Name).AppendLine(" = Object;");
                output.AppendLine();
                continue;
            }

            var name = model.Type.Name;
            output.Append("class ").Append(name).AppendLine(" {");
            foreach (var member in model.Members)
            {
                var memberType = DartType(member);
                if (member.IsOptional || member.WhenSourceName is not null)
                {
                    memberType += "?";
                }

                output.Append("  final ").Append(memberType).Append(' ').Append(member.Name).AppendLine(";");
            }

            output.Append("  const ").Append(name).Append('(');
            var firstParam = true;
            foreach (var member in model.Members)
            {
                if (!firstParam)
                {
                    output.Append(", ");
                }

                firstParam = false;
                if (!(member.IsOptional || member.WhenSourceName is not null))
                {
                    output.Append("required ");
                }

                output.Append("this.").Append(member.Name);
            }

            output.AppendLine(");");
            output.AppendLine();
            output.Append("  factory ").Append(name).AppendLine(".fromJson(Map<String, dynamic> json) =>");
            output.Append("      ").Append(name).Append('(');
            firstParam = true;
            foreach (var member in model.Members)
            {
                if (!firstParam)
                {
                    output.Append(", ");
                }

                firstParam = false;
                var optional = member.IsOptional || member.WhenSourceName is not null;
                output.Append(member.Name).Append(": ").Append(DartFromJsonExpr(member, $"json['{member.Name}']", optional));
            }

            output.AppendLine(");");
            output.AppendLine();
            output.AppendLine("  Map<String, dynamic> toJson() => <String, dynamic>{");
            foreach (var member in model.Members)
            {
                output.Append("        '").Append(member.Name).Append("': ");
                output.Append(member.MemberType.IsEnum ? member.Name + ".value" : member.Name);
                output.AppendLine(",");
            }

            output.AppendLine("      };");
            output.AppendLine("}");
            output.AppendLine();
        }

        foreach (var enumType in enums)
        {
            output.Append("enum ").Append(enumType.Name).AppendLine(" {");
            var names = Enum.GetNames(enumType);
            var values = Enum.GetValues(enumType).Cast<object>().Select(Convert.ToInt64).ToArray();
            for (var i = 0; i < names.Length; i++)
            {
                output.Append("  ").Append(names[i]).AppendLine(",");
            }

            output.AppendLine("}");
            output.Append("extension ").Append(enumType.Name).AppendLine("Value on ").Append(enumType.Name).Append(" {");
            output.AppendLine("  int get value => switch (this) {");
            for (var i = 0; i < names.Length; i++)
            {
                output.Append("        ").Append(enumType.Name).Append('.').Append(names[i]).Append(" => ");
                output.Append(values[i].ToString()).AppendLine(",");
            }

            output.AppendLine("      };");
            output.AppendLine("}");
            output.AppendLine();
        }

        return output.ToString();
    }

    /// <summary>
    /// Gets Kotlin data classes for model <c>T</c> and every nested model it uses.
    /// </summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <returns>Kotlin source using kotlinx.serialization (<c>@Serializable</c> data classes).</returns>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>
    public static string ToKotlin<T>()
    {
        return ToKotlin(typeof(T));
    }

    /// <summary>
    /// Gets Kotlin data classes for a model and every nested model it uses.
    /// </summary>
    /// <param name="type">The annotated model type.</param>
    /// <returns>Kotlin source using kotlinx.serialization (<c>@Serializable</c> data classes).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <c>null</c>.</exception>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>
    public static string ToKotlin(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var plan = ScribeSerializer.GetPlan(type);
        var ordered = new List<ScribeTypePlan> { plan };
        var seen = new HashSet<string>(StringComparer.Ordinal) { plan.Type.FullName ?? plan.Type.Name };
        CollectPlans(plan, ordered, seen);
        var enums = SchemaEnumTypes(ordered);

        var output = new StringBuilder();
        output.AppendLine("// Code generated by ScribeSchema.ToKotlin — describes the JSON projection, not the wire bytes. DO NOT EDIT.");
        output.AppendLine("import kotlinx.serialization.Serializable");
        output.AppendLine();
        foreach (var model in ordered)
        {
            if (model.IsUnion)
            {
                output.Append("// ").Append(model.Type.Name).Append(" is a union of: ");
                output.Append(string.Join(", ", model.UnionCases.Select(c => c.CaseType.Name)));
                output.AppendLine(". On the wire it is discriminated by tag; there is no single Kotlin type.");
                output.Append("typealias ").Append(model.Type.Name).AppendLine(" = Any");
                output.AppendLine();
                continue;
            }

            output.AppendLine("@Serializable");
            output.Append("data class ").Append(model.Type.Name).AppendLine("(");
            foreach (var member in model.Members)
            {
                var optional = member.IsOptional || member.WhenSourceName is not null;
                var memberType = KotlinType(member);
                output.Append("    val ").Append(member.Name).Append(": ").Append(memberType);
                if (optional)
                {
                    output.Append('?');
                    output.Append(" = null");
                }
                else if (member.Kind is ScribeMemberKind.Array or ScribeMemberKind.List)
                {
                    output.Append(" = emptyList()");
                }

                output.AppendLine(",");
            }

            output.AppendLine(")");
            output.AppendLine();
        }

        foreach (var enumType in enums)
        {
            output.AppendLine("@Serializable");
            output.Append("enum class ").Append(enumType.Name).AppendLine("(val value: Int) {");
            var names = Enum.GetNames(enumType);
            var values = Enum.GetValues(enumType).Cast<object>().Select(Convert.ToInt64).ToArray();
            for (var i = 0; i < names.Length; i++)
            {
                output.Append("    ").Append(names[i]).Append('(').Append(values[i].ToString()).AppendLine("),");
            }

            output.AppendLine("}");
            output.AppendLine();
        }

        return output.ToString();
    }

    /// <summary>
    /// Gets annotated C# model classes for a model and every nested model it uses.
    /// </summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <returns>C# source with <c>[ScribeSerializable]</c> partial classes mirroring the wire layout.</returns>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>
    public static string ToCSharp<T>()
    {
        return ToCSharp(typeof(T));
    }

    /// <summary>
    /// Gets annotated C# model classes for a model and every nested model it uses.
    /// </summary>
    /// <param name="type">The annotated model type.</param>
    /// <returns>C# source with <c>[ScribeSerializable]</c> partial classes mirroring the wire layout.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <c>null</c>.</exception>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>
    public static string ToCSharp(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var plan = ScribeSerializer.GetPlan(type);
        var ordered = new List<ScribeTypePlan> { plan };
        var seen = new HashSet<string>(StringComparer.Ordinal) { plan.Type.FullName ?? plan.Type.Name };
        CollectPlans(plan, ordered, seen);
        var enums = SchemaEnumTypes(ordered);

        var output = new StringBuilder();
        output.AppendLine("// Code generated by ScribeSchema.ToCSharp — annotated model classes mirroring the StreamScribe wire layout. DO NOT EDIT.");
        output.AppendLine("using System;");
        output.AppendLine("using System.Collections.Generic;");
        output.AppendLine("using StreamScribe.Serialization;");
        output.AppendLine();
        foreach (var model in ordered)
        {
            if (model.IsUnion)
            {
                output.Append("// ").Append(model.Type.Name).Append(" is a union of: ");
                output.Append(string.Join(", ", model.UnionCases.Select(c => c.CaseType.Name)));
                output.AppendLine(". On the wire it is discriminated by tag; there is no single C# class.");
                output.AppendLine();
                continue;
            }

            output.AppendLine("[ScribeSerializable]");
            output.Append("public sealed partial class ").AppendLine(model.Type.Name);
            output.AppendLine("{");
            foreach (var member in model.Members)
            {
                output.Append("    ").Append(CSharpFieldAttribute(member)).Append(' ');
                output.Append("public ").Append(CSharpType(member)).Append(' ').Append(member.Name).Append(" { get; set; }");
                output.Append(member.Kind switch
                {
                    ScribeMemberKind.String => " = \"\";",
                    ScribeMemberKind.Bytes => " = [];",
                    ScribeMemberKind.Array => " = [];",
                    ScribeMemberKind.List => " = new();",
                    ScribeMemberKind.Nested => " = new();",
                    _ => ";",
                });
                output.AppendLine();
            }

            output.AppendLine("}");
            output.AppendLine();
        }

        foreach (var enumType in enums)
        {
            output.Append("public enum ").AppendLine(enumType.Name);
            output.AppendLine("{");
            var names = Enum.GetNames(enumType);
            var values = Enum.GetValues(enumType).Cast<object>().Select(Convert.ToInt64).ToArray();
            for (var i = 0; i < names.Length; i++)
            {
                output.Append("    ").Append(names[i]).Append(" = ").Append(values[i].ToString(System.Globalization.CultureInfo.InvariantCulture)).AppendLine(",");
            }

            output.AppendLine("}");
            output.AppendLine();
        }

        return output.ToString();
    }

    /// <summary>
    /// Gets a Protocol Buffers (<c>.proto</c>) schema for a model and every nested model it uses.
    /// </summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <returns>Proto3 source describing the field layout (not the StreamScribe wire encoding).</returns>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>
    public static string ToProto<T>()
    {
        return ToProto(typeof(T));
    }

    /// <summary>
    /// Gets a Protocol Buffers (<c>.proto</c>) schema for a model and every nested model it uses.
    /// </summary>
    /// <param name="type">The annotated model type.</param>
    /// <returns>Proto3 source describing the field layout (not the StreamScribe wire encoding).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <c>null</c>.</exception>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>
    public static string ToProto(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var plan = ScribeSerializer.GetPlan(type);
        var ordered = new List<ScribeTypePlan> { plan };
        var seen = new HashSet<string>(StringComparer.Ordinal) { plan.Type.FullName ?? plan.Type.Name };
        CollectPlans(plan, ordered, seen);
        var enums = SchemaEnumTypes(ordered);

        var output = new StringBuilder();
        output.AppendLine("syntax = \"proto3\";");
        output.AppendLine();
        output.AppendLine("// Code generated by ScribeSchema.ToProto — describes the field layout, not the StreamScribe wire bytes (which are not protobuf encoding). DO NOT EDIT.");
        output.AppendLine();
        foreach (var model in ordered)
        {
            if (model.IsUnion)
            {
                foreach (var unionCase in model.UnionCases)
                {
                    var caseType = unionCase.CasePlan is not null ? unionCase.CaseType.Name : ProtoPrimitive(unionCase.CaseType);
                    output.Append("message ").Append(model.Type.Name).Append('_').AppendLine(unionCase.CaseType.Name);
                    output.AppendLine("{");
                    output.Append("  ").Append(caseType).Append(' ').Append(unionCase.CaseType.Name).AppendLine(" = 1;");
                    output.AppendLine("}");
                    output.AppendLine();
                }

                output.Append("message ").Append(model.Type.Name).AppendLine(" {");
                output.AppendLine("  oneof value {");
                for (var i = 0; i < model.UnionCases.Length; i++)
                {
                    var caseName = model.UnionCases[i].CaseType.Name;
                    output.Append("    ").Append(model.Type.Name).Append('_').Append(caseName).Append(' ').Append(caseName)
                        .Append(" = ").Append((i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)).AppendLine(";");
                }

                output.AppendLine("  }");
                output.AppendLine("}");
                output.AppendLine();
                continue;
            }

            output.Append("message ").Append(model.Type.Name).AppendLine(" {");
            for (var i = 0; i < model.Members.Length; i++)
            {
                var member = model.Members[i];
                var optional = (member.IsOptional || member.WhenSourceName is not null)
                    && member.Kind is not (ScribeMemberKind.Array or ScribeMemberKind.List or ScribeMemberKind.Nested);
                output.Append("  ");
                if (member.Kind is ScribeMemberKind.Array or ScribeMemberKind.List)
                {
                    output.Append("repeated ");
                }
                else if (optional)
                {
                    output.Append("optional ");
                }

                output.Append(ProtoType(member)).Append(' ').Append(member.Name)
                    .Append(" = ").Append((i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(';');
                if (member.WhenSourceName is not null)
                {
                    output.Append(" // present when ").Append(member.WhenSourceName);
                }
                else if (member.IsBitField)
                {
                    output.Append($" // bit field at offset {member.BitOffset}, width {member.BitWidth} (packed on the StreamScribe wire)");
                }

                output.AppendLine();
            }

            output.AppendLine("}");
            output.AppendLine();
        }

        foreach (var enumType in enums)
        {
            output.Append("enum ").AppendLine(enumType.Name);
            output.AppendLine("{");
            var names = Enum.GetNames(enumType);
            var values = Enum.GetValues(enumType).Cast<object>().Select(Convert.ToInt64).ToArray();
            if (!values.Contains(0L))
            {
                output.Append("  ").Append(enumType.Name).AppendLine("_UNSPECIFIED = 0;");
            }

            for (var i = 0; i < names.Length; i++)
            {
                output.Append("  ").Append(names[i]).Append(" = ").Append(values[i].ToString(System.Globalization.CultureInfo.InvariantCulture)).AppendLine(";");
            }

            output.AppendLine("}");
            output.AppendLine();
        }

        return output.ToString();
    }

    /// <summary>
    /// Gets TypeScript <c>defineModel</c> definitions for a model and every nested model it uses.
    /// </summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <returns>TypeScript source using the StreamScribe TypeScript runtime's <c>defineModel</c> idiom.</returns>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>
    public static string ToTypeScriptModel<T>()
    {
        return ToTypeScriptModel(typeof(T));
    }

    /// <summary>
    /// Gets TypeScript <c>defineModel</c> definitions for a model and every nested model it uses.
    /// </summary>
    /// <param name="type">The annotated model type.</param>
    /// <returns>
    /// TypeScript source in the StreamScribe TypeScript runtime's annotated idiom: one
    /// <c>defineModel({ name, fields })</c> per model (nested models first, unions as
    /// <c>{ name, cases }</c> literals), carrying the wire options (orders, <c>when</c>,
    /// <c>countFrom</c>, bit fields, formats, framing, text encoding, pads). Paste it into a
    /// TypeScript project that depends on <c>@mar3ksoftware/streamscribe</c> and use the
    /// definitions directly with <c>serialize</c>/<c>deserialize</c>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <c>null</c>.</exception>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>
    public static string ToTypeScriptModel(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var plan = ScribeSerializer.GetPlan(type);
        var ordered = new List<ScribeTypePlan> { plan };
        var seen = new HashSet<string>(StringComparer.Ordinal) { plan.Type.FullName ?? plan.Type.Name };
        CollectPlans(plan, ordered, seen);

        var output = new StringBuilder();
        output.AppendLine("// Code generated by ScribeSchema.ToTypeScriptModel — StreamScribe defineModel definitions mirroring the wire layout. DO NOT EDIT.");
        output.AppendLine("import { defineModel } from '@mar3ksoftware/streamscribe';");
        output.AppendLine();
        // Nested models first: field options reference the nested consts, which must be
        // initialized before the model that references them.
        foreach (var model in ordered.AsEnumerable().Reverse())
        {
            if (model.IsUnion)
            {
                output.Append("export const ").Append(model.Type.Name).AppendLine(" = {");
                output.Append("  name: '").Append(model.Type.Name).AppendLine("',");
                output.Append("  cases: { ");
                output.Append(string.Join(", ", model.UnionCases.Select(c =>
                    $"{c.Tag.ToString(System.Globalization.CultureInfo.InvariantCulture)}: {c.CaseType.Name}")));
                output.AppendLine(" },");
                output.AppendLine("};");
                output.AppendLine();
                continue;
            }

            output.Append("export const ").Append(model.Type.Name).AppendLine(" = defineModel({");
            output.Append("  name: '").Append(model.Type.Name).AppendLine("',");
            output.AppendLine("  fields: [");
            foreach (var member in model.Members)
            {
                output.Append("    { ").Append(string.Join(", ", TsModelFieldParts(member))).AppendLine(" },");
            }

            output.AppendLine("  ],");
            output.AppendLine("});");
            output.AppendLine();
        }

        return output.ToString();
    }

    /// <summary>
    /// Gets Python <c>@scribe_model</c> dataclasses for a model and every nested model it uses.
    /// </summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <returns>Python source using the StreamScribe Python runtime's dataclass adapter idiom.</returns>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>
    public static string ToPythonModel<T>()
    {
        return ToPythonModel(typeof(T));
    }

    /// <summary>
    /// Gets Python <c>@scribe_model</c> dataclasses for a model and every nested model it uses.
    /// </summary>
    /// <param name="type">The annotated model type.</param>
    /// <returns>
    /// Python source in the StreamScribe Python runtime's annotated idiom: one
    /// <c>@scribe_model @dataclass</c> per model with <c>scribe_field(...)</c> metadata carrying
    /// the wire options (orders, <c>when</c>, <c>count_from</c>, bit fields, formats, framing,
    /// text encoding, pads), one <c>IntEnum</c> per enum, and <c>define_union</c> results for
    /// unions. Paste it into a Python project that depends on <c>streamscribe</c> and use the
    /// classes directly (<c>to_bytes</c>/<c>from_bytes</c> are attached by the decorator).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <c>null</c>.</exception>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>
    public static string ToPythonModel(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var plan = ScribeSerializer.GetPlan(type);
        var ordered = new List<ScribeTypePlan> { plan };
        var seen = new HashSet<string>(StringComparer.Ordinal) { plan.Type.FullName ?? plan.Type.Name };
        CollectPlans(plan, ordered, seen);
        var enums = SchemaEnumTypes(ordered);

        var allMemberTypes = ordered
            .SelectMany(p => p.Members.Select(m => m.MemberType).Concat(p.Members.Select(m => m.ElementType)))
            .ToList();
        var needsOptional = ordered.Any(p => p.Members.Any(m => m.IsOptional || m.WhenSourceName is not null));
        var needsUnion = ordered.Any(p => p.IsUnion);

        var output = new StringBuilder();
        output.AppendLine("# Generated by ScribeSchema.ToPythonModel — StreamScribe @scribe_model dataclasses mirroring the wire layout. DO NOT EDIT.");
        output.AppendLine("from __future__ import annotations");
        output.AppendLine("from dataclasses import dataclass");
        if (allMemberTypes.Any(t => t == typeof(decimal)))
        {
            output.AppendLine("from decimal import Decimal");
        }

        if (allMemberTypes.Any(t => t == typeof(DateTime) || t == typeof(DateTimeOffset)))
        {
            output.AppendLine("from datetime import datetime");
        }

        if (enums.Count > 0)
        {
            output.AppendLine("from enum import IntEnum");
        }

        if (needsOptional)
        {
            output.AppendLine("from typing import Optional");
        }

        if (allMemberTypes.Any(t => t == typeof(Guid)))
        {
            output.AppendLine("from uuid import UUID");
        }

        output.Append("from streamscribe import ").AppendLine(needsUnion
            ? "define_union, scribe_field, scribe_model"
            : "scribe_field, scribe_model");
        output.AppendLine();

        foreach (var enumType in enums)
        {
            output.Append("class ").Append(enumType.Name).AppendLine("(IntEnum):");
            var names = Enum.GetNames(enumType);
            var values = Enum.GetValues(enumType).Cast<object>().Select(Convert.ToInt64).ToArray();
            if (names.Length == 0)
            {
                output.AppendLine("    pass");
            }

            for (var i = 0; i < names.Length; i++)
            {
                output.Append("    ").Append(names[i]).Append(" = ").AppendLine(values[i].ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            output.AppendLine();
        }

        // Nested models first: @scribe_model resolves annotations at decoration time.
        // Unions are emitted at their reversed-order position (after their case
        // classes, before any model whose scribe_field metadata references them).
        foreach (var model in ordered.AsEnumerable().Reverse())
        {
            if (model.IsUnion)
            {
                output.Append(model.Type.Name).Append(" = define_union(\"").Append(model.Type.Name).Append("\", {");
                output.Append(string.Join(", ", model.UnionCases.Select(c =>
                    $"{c.Tag.ToString(System.Globalization.CultureInfo.InvariantCulture)}: {c.CaseType.Name}")));
                output.AppendLine("})");
                output.AppendLine();
                continue;
            }

            output.AppendLine("@scribe_model");
            output.AppendLine("@dataclass");
            output.Append("class ").Append(model.Type.Name).AppendLine(":");
            foreach (var member in model.Members)
            {
                var annotation = PythonModelAnnotation(member);
                if (member.IsOptional || member.WhenSourceName is not null)
                {
                    annotation = "Optional[" + annotation + "]";
                }

                output.Append("    ").Append(member.Name).Append(": ").Append(annotation)
                    .Append(" = scribe_field(").Append(string.Join(", ", PythonModelFieldOptions(member))).AppendLine(")");
            }

            output.AppendLine();
        }

        return output.ToString();
    }

    /// <summary>
    /// Gets Go structs with <c>scribe</c> tags for a model and every nested model it uses.
    /// </summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <returns>Go source using the StreamScribe Go runtime's reflection-backend tag idiom.</returns>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>
    public static string ToGoModel<T>()
    {
        return ToGoModel(typeof(T));
    }

    /// <summary>
    /// Gets Go structs with <c>scribe</c> tags for a model and every nested model it uses.
    /// </summary>
    /// <param name="type">The annotated model type.</param>
    /// <returns>
    /// Go source in the StreamScribe Go runtime's annotated idiom: one struct per model whose
    /// fields carry <c>scribe:"order,..."</c> tags with the wire options (orders, <c>when</c>,
    /// <c>countfrom</c>, bit fields, formats, framing, text encoding, pads), typed constants per
    /// enum. Paste it into a Go project using the streamscribe module and (de)serialize the
    /// structs directly. Unions have no single Go struct: register the case structs with the
    /// package's union registry instead.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <c>null</c>.</exception>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>
    public static string ToGoModel(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var plan = ScribeSerializer.GetPlan(type);
        var ordered = new List<ScribeTypePlan> { plan };
        var seen = new HashSet<string>(StringComparer.Ordinal) { plan.Type.FullName ?? plan.Type.Name };
        CollectPlans(plan, ordered, seen);
        var enums = SchemaEnumTypes(ordered);

        var output = new StringBuilder();
        output.AppendLine("// Code generated by ScribeSchema.ToGoModel — StreamScribe structs with scribe tags mirroring the wire layout. DO NOT EDIT.");
        output.AppendLine("package schema");
        output.AppendLine();
        foreach (var model in ordered)
        {
            if (model.IsUnion)
            {
                output.Append("// ").Append(model.Type.Name).Append(" is a union of: ");
                output.Append(string.Join(", ", model.UnionCases.Select(c => c.CaseType.Name)));
                output.AppendLine(". On the wire it is discriminated by tag; there is no single Go struct (register the case structs with the streamscribe package's union registry).");
                output.AppendLine();
                continue;
            }

            output.Append("type ").Append(model.Type.Name).AppendLine(" struct {");
            foreach (var member in model.Members)
            {
                var memberType = GoType(member);
                if (member.IsOptional || member.WhenSourceName is not null)
                {
                    memberType = "*" + memberType;
                }

                output.Append('\t').Append(member.Name).Append(' ').Append(memberType).Append(' ');
                output.Append('`').Append(GoScribeTag(member)).AppendLine("`");
            }

            output.AppendLine("}");
            output.AppendLine();
        }

        foreach (var enumType in enums)
        {
            output.Append("type ").Append(enumType.Name).Append(' ').Append(GoEnumUnderlying(enumType)).AppendLine();
            output.AppendLine("const (");
            var names = Enum.GetNames(enumType);
            var values = Enum.GetValues(enumType).Cast<object>().Select(Convert.ToInt64).ToArray();
            for (var i = 0; i < names.Length; i++)
            {
                output.Append('\t').Append(enumType.Name).Append(names[i]).Append(' ').Append(enumType.Name);
                output.Append(" = ").AppendLine(values[i].ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            output.AppendLine(")");
            output.AppendLine();
        }

        return output.ToString();
    }

    // Rebuilds the When condition text (bare member name, or "Name == literal") from a plan.
    private static string WhenWireText(ScribeMemberPlan member)
    {
        if (!member.WhenHasLiteral && member.WhenOp == 0)
        {
            return member.WhenSourceName ?? string.Empty;
        }

        var literal = member.WhenSourceKind == 0
            ? (member.WhenBoolLiteral ? "true" : "false")
            : member.WhenLiteralIsULong
                ? member.WhenULongLiteral.ToString(System.Globalization.CultureInfo.InvariantCulture)
                : member.WhenLongLiteral.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var op = member.WhenOp == 1 ? "==" : "!=";
        return $"{member.WhenSourceName} {op} {literal}";
    }

    // Wire scalar type name ('int32', 'byte', ...) for a CLR primitive type.
    private static string WireScalarName(Type type)
    {
        if (type == typeof(bool))
        {
            return "bool";
        }

        if (type == typeof(byte))
        {
            return "byte";
        }

        if (type == typeof(sbyte))
        {
            return "sbyte";
        }

        if (type == typeof(short))
        {
            return "int16";
        }

        if (type == typeof(ushort))
        {
            return "uint16";
        }

        if (type == typeof(int))
        {
            return "int32";
        }

        if (type == typeof(uint))
        {
            return "uint32";
        }

        if (type == typeof(long))
        {
            return "int64";
        }

        if (type == typeof(ulong))
        {
            return "uint64";
        }

        if (type == typeof(Half))
        {
            return "float16";
        }

        if (type == typeof(float))
        {
            return "float32";
        }

        if (type == typeof(double))
        {
            return "float64";
        }

        if (type == typeof(decimal))
        {
            return "decimal";
        }

        if (type == typeof(char))
        {
            return "char";
        }

        if (type == typeof(Guid))
        {
            return "guid";
        }

        if (type == typeof(DateTime))
        {
            return "datetime";
        }

        if (type == typeof(DateTimeOffset))
        {
            return "datetimeoffset";
        }

        if (type == typeof(TimeSpan))
        {
            return "timespan";
        }

        if (type == typeof(string))
        {
            return "string";
        }

        return "int32";
    }

    private static string FormatWireName(ScribeFormat format) => format switch
    {
        ScribeFormat.UInt24 => "uint24",
        ScribeFormat.Int24 => "int24",
        ScribeFormat.UInt48 => "uint48",
        ScribeFormat.Int48 => "int48",
        ScribeFormat.VarUInt32 => "varUInt32",
        ScribeFormat.VarInt32 => "varInt32",
        ScribeFormat.SevenBit => "sevenBit",
        _ => string.Empty,
    };

    private static string PrefixWireName(ScribeLengthPrefix prefix) => prefix switch
    {
        ScribeLengthPrefix.None => "none",
        ScribeLengthPrefix.U8 => "u8",
        ScribeLengthPrefix.U16 => "u16",
        ScribeLengthPrefix.U32 => "u32",
        ScribeLengthPrefix.VarUInt32 => "varUInt32",
        _ => string.Empty,
    };

    private static string TextEncodingWireName(ScribeTextEncoding encoding) => encoding switch
    {
        ScribeTextEncoding.Ascii => "ascii",
        ScribeTextEncoding.Latin1 => "latin1",
        ScribeTextEncoding.Utf16 => "utf16",
        _ => string.Empty,
    };

    private static string TsEnumLiteral(Type enumType)
    {
        var names = Enum.GetNames(enumType);
        var values = Enum.GetValues(enumType).Cast<object>().Select(Convert.ToInt64).ToArray();
        var valuesText = string.Join(", ", names.Select((name, i) =>
            $"{name}: {values[i].ToString(System.Globalization.CultureInfo.InvariantCulture)}"));
        return $"{{ name: '{enumType.Name}', underlying: '{WireScalarName(Enum.GetUnderlyingType(enumType))}', values: {{ {valuesText} }} }}";
    }

    private static string TsElementOptions(ScribeMemberPlan member)
    {
        var element = member.ElementType;
        if (element.IsEnum)
        {
            return $"{{ type: 'enum', enumType: {TsEnumLiteral(element)} }}";
        }

        if (member.ElementNestedPlan is { } nested)
        {
            return nested.IsUnion
                ? $"{{ type: 'union', union: {nested.Type.Name} }}"
                : $"{{ type: 'model', model: {nested.Type.Name} }}";
        }

        if (element == typeof(string))
        {
            return "{ type: 'string' }";
        }

        return $"{{ type: '{WireScalarName(element)}' }}";
    }

    private static List<string> TsModelFieldParts(ScribeMemberPlan member)
    {
        var parts = new List<string>
        {
            $"name: '{member.Name}'",
            $"order: {member.Order.ToString(System.Globalization.CultureInfo.InvariantCulture)}",
        };
        switch (member.Kind)
        {
            case ScribeMemberKind.String:
                parts.Add("type: 'string'");
                break;
            case ScribeMemberKind.Bytes:
                parts.Add("type: 'bytes'");
                break;
            case ScribeMemberKind.Array:
            case ScribeMemberKind.List:
                parts.Add("type: 'array'");
                parts.Add("element: " + TsElementOptions(member));
                if (member.Kind == ScribeMemberKind.List)
                {
                    parts.Add("collection: 'list'");
                }

                break;
            case ScribeMemberKind.Nested:
                if (member.NestedPlan is { IsUnion: true })
                {
                    parts.Add("type: 'union'");
                    parts.Add("union: " + member.MemberType.Name);
                }
                else
                {
                    parts.Add("type: 'model'");
                    parts.Add("model: " + member.MemberType.Name);
                }

                break;
            default:
                if (member.MemberType.IsEnum)
                {
                    parts.Add("type: 'enum'");
                    parts.Add("enumType: " + TsEnumLiteral(member.MemberType));
                }
                else
                {
                    parts.Add($"type: '{WireScalarName(member.MemberType)}'");
                }

                break;
        }

        if (member.Endian == global::StreamScribe.Stream.Generic.Endian.Big)
        {
            parts.Add("endian: 'big'");
        }

        if (member.Format != ScribeFormat.Default)
        {
            parts.Add($"format: '{FormatWireName(member.Format)}'");
        }

        if (member.Attr?.LengthPrefix is { } lengthPrefix && lengthPrefix != ScribeLengthPrefix.Default)
        {
            parts.Add($"lengthPrefix: '{PrefixWireName(lengthPrefix)}'");
        }

        if (member.TextEncoding != ScribeTextEncoding.Utf8)
        {
            parts.Add($"textEncoding: '{TextEncodingWireName(member.TextEncoding)}'");
        }

        if (member.FixedLength > 0)
        {
            parts.Add($"fixedLength: {member.FixedLength.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        }

        if (member.ConverterName is not null)
        {
            parts.Add($"converterName: '{member.ConverterName}'");
        }

        if (member.IsBitField)
        {
            if (member.BitOffset != 0)
            {
                parts.Add($"bitOffset: {member.BitOffset.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
            }

            parts.Add($"bitWidth: {member.BitWidth.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        }

        if (member.CountFromName is not null)
        {
            parts.Add($"countFrom: '{member.CountFromName}'");
        }

        if (member.WhenSourceName is not null)
        {
            parts.Add($"when: '{WhenWireText(member)}'");
        }

        if (member.IsOptional)
        {
            parts.Add("optional: true");
        }

        if (member.PadAfter > 0)
        {
            parts.Add($"padAfter: {member.PadAfter.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        }

        return parts;
    }

    private static string PythonModelPrimitiveAnnotation(Type type)
    {
        if (type == typeof(bool))
        {
            return "bool";
        }

        if (type == typeof(string) || type == typeof(char))
        {
            return "str";
        }

        if (type == typeof(Guid))
        {
            return "UUID";
        }

        if (type == typeof(DateTime) || type == typeof(DateTimeOffset))
        {
            return "datetime";
        }

        if (type == typeof(decimal))
        {
            return "Decimal";
        }

        if (type == typeof(float) || type == typeof(double) || type == typeof(Half))
        {
            return "float";
        }

        return "int";
    }

    private static string PythonModelAnnotation(ScribeMemberPlan member)
    {
        switch (member.Kind)
        {
            case ScribeMemberKind.String:
                return "str";
            case ScribeMemberKind.Bytes:
                return "bytes";
            case ScribeMemberKind.Array:
            case ScribeMemberKind.List:
                return "list[" + PythonModelElementAnnotation(member) + "]";
            case ScribeMemberKind.Nested:
                return member.MemberType.Name;
            default:
                return member.MemberType.IsEnum
                    ? member.MemberType.Name
                    : PythonModelPrimitiveAnnotation(member.MemberType);
        }
    }

    private static string PythonModelElementAnnotation(ScribeMemberPlan member)
    {
        var element = member.ElementType;
        if (element == typeof(string))
        {
            return "str";
        }

        if (element.IsEnum)
        {
            return element.Name;
        }

        if (member.ElementNestedPlan is not null)
        {
            return element.Name;
        }

        return PythonModelPrimitiveAnnotation(element);
    }

    // Wire type whose Python annotation default differs needs an explicit
    // type= override (int defaults to int32, float to float64, datetime to "datetime").
    private static string? PythonWireTypeOverride(Type type)
    {
        if (type.IsEnum || type == typeof(string))
        {
            return null;
        }

        var wire = WireScalarName(type);
        var defaultWire = PythonModelPrimitiveAnnotation(type) switch
        {
            "bool" => "bool",
            "str" => "string",
            "float" => "float64",
            "datetime" => "datetime",
            "Decimal" => "decimal",
            "UUID" => "guid",
            "bytes" => "bytes",
            _ => "int32",
        };
        return wire == defaultWire ? null : wire;
    }

    private static List<string> PythonModelFieldOptions(ScribeMemberPlan member)
    {
        var options = new List<string>
        {
            $"order = {member.Order.ToString(System.Globalization.CultureInfo.InvariantCulture)}",
        };
        switch (member.Kind)
        {
            case ScribeMemberKind.Array:
            case ScribeMemberKind.List:
                if (member.ElementNestedPlan is null && !member.ElementType.IsEnum
                    && PythonWireTypeOverride(member.ElementType) is { } elementWire)
                {
                    options.Add($"element_metadata = {{\"type\": \"{elementWire}\"}}");
                }

                break;
            case ScribeMemberKind.Nested:
                if (member.NestedPlan is { IsUnion: true })
                {
                    options.Add("type = \"union\"");
                    options.Add("union = " + member.MemberType.Name);
                }

                break;
            case ScribeMemberKind.Primitive:
                if (PythonWireTypeOverride(member.MemberType) is { } wire)
                {
                    options.Add($"type = \"{wire}\"");
                }

                break;
        }

        if (member.Endian == global::StreamScribe.Stream.Generic.Endian.Big)
        {
            options.Add("endian = \"big\"");
        }

        if (member.Format != ScribeFormat.Default)
        {
            options.Add($"format = \"{FormatWireName(member.Format)}\"");
        }

        if (member.Attr?.LengthPrefix is { } lengthPrefix && lengthPrefix != ScribeLengthPrefix.Default)
        {
            options.Add($"length_prefix = \"{PrefixWireName(lengthPrefix)}\"");
        }

        if (member.TextEncoding != ScribeTextEncoding.Utf8)
        {
            options.Add($"text_encoding = \"{TextEncodingWireName(member.TextEncoding)}\"");
        }

        if (member.FixedLength > 0)
        {
            options.Add($"fixed_length = {member.FixedLength.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        }

        if (member.IsBitField)
        {
            if (member.BitOffset != 0)
            {
                options.Add($"bit_offset = {member.BitOffset.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
            }

            options.Add($"bit_width = {member.BitWidth.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        }

        if (member.CountFromName is not null)
        {
            options.Add($"count_from = \"{member.CountFromName}\"");
        }

        if (member.WhenSourceName is not null)
        {
            options.Add($"when = \"{WhenWireText(member)}\"");
        }

        if (member.IsOptional)
        {
            options.Add("optional = True");
        }

        if (member.PadAfter > 0)
        {
            options.Add($"pad_after = {member.PadAfter.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        }

        if (member.ConverterName is not null)
        {
            options.Add($"converter_name = \"{member.ConverterName}\"");
        }

        return options;
    }

    private static string GoScribeTag(ScribeMemberPlan member)
    {
        var tokens = new List<string> { member.Order.ToString(System.Globalization.CultureInfo.InvariantCulture) };
        if (member.IsBitField)
        {
            if (member.BitOffset != 0)
            {
                tokens.Add($"bitoffset={member.BitOffset.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
            }

            tokens.Add($"bitwidth={member.BitWidth.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        }

        if (member.WhenSourceName is not null)
        {
            tokens.Add("when=" + WhenWireText(member));
        }

        if (member.CountFromName is not null)
        {
            tokens.Add("countfrom=" + member.CountFromName);
        }

        if (member.IsOptional)
        {
            tokens.Add("optional");
        }

        if (member.PadAfter > 0)
        {
            tokens.Add($"pad={member.PadAfter.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        }

        if (member.FixedLength > 0)
        {
            tokens.Add($"fixed={member.FixedLength.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        }

        if (member.Format != ScribeFormat.Default)
        {
            tokens.Add("format=" + FormatWireName(member.Format).ToLowerInvariant());
        }

        if (member.Attr?.LengthPrefix is { } lengthPrefix && lengthPrefix != ScribeLengthPrefix.Default)
        {
            tokens.Add("prefix=" + PrefixWireName(lengthPrefix).ToLowerInvariant());
        }

        if (member.TextEncoding != ScribeTextEncoding.Utf8)
        {
            tokens.Add("encoding=" + TextEncodingWireName(member.TextEncoding).ToLowerInvariant());
        }

        if (member.Endian == global::StreamScribe.Stream.Generic.Endian.Big)
        {
            tokens.Add("endian=big");
        }

        if (member.ConverterName is not null)
        {
            tokens.Add("converter=" + member.ConverterName);
        }

        if (member.NestedPlan is { IsUnion: true })
        {
            tokens.Add("union=" + member.MemberType.Name);
        }

        if (member.Kind == ScribeMemberKind.List)
        {
            tokens.Add("collection=list");
        }

        if (member.MemberType == typeof(char))
        {
            tokens.Add("kind=char");
        }

        return "scribe:\"" + string.Join(",", tokens) + "\"";
    }


    private static string CSharpFieldAttribute(ScribeMemberPlan member)
    {
        var parts = new List<string> { member.Order.ToString(System.Globalization.CultureInfo.InvariantCulture) };
        if (member.IsBitField)
        {
            if (member.BitOffset != 0)
            {
                parts.Add($"BitOffset = {member.BitOffset.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
            }

            parts.Add($"BitWidth = {member.BitWidth.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        }

        if (member.WhenSourceName is not null)
        {
            if (!member.WhenHasLiteral && member.WhenOp == 0)
            {
                parts.Add($"When = nameof({member.WhenSourceName})");
            }
            else
            {
                var literal = member.WhenSourceKind == 0
                    ? (member.WhenBoolLiteral ? "true" : "false")
                    : member.WhenLiteralIsULong
                        ? member.WhenULongLiteral.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        : member.WhenLongLiteral.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var op = member.WhenOp == 1 ? "==" : "!=";
                parts.Add($"When = \"{member.WhenSourceName} {op} {literal}\"");
            }
        }

        if (member.CountFromName is not null)
        {
            parts.Add($"CountFrom = nameof({member.CountFromName})");
        }

        if (member.IsOptional)
        {
            parts.Add("Optional = true");
        }

        if (member.PadAfter > 0)
        {
            parts.Add($"PadAfter = {member.PadAfter.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        }

        if (member.FixedLength > 0)
        {
            parts.Add($"FixedLength = {member.FixedLength.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        }

        if (member.Format != ScribeFormat.Default)
        {
            parts.Add($"Format = ScribeFormat.{member.Format}");
        }

        // Emit LengthPrefix only when the source attribute specified one:
        // MemberPlan.Prefix is the RESOLVED framing (never Default), so using
        // it here would stamp LengthPrefix on every field (and the generated
        // code would not compile for fixed-size members).
        if (member.Attr?.LengthPrefix is { } lengthPrefix && lengthPrefix != ScribeLengthPrefix.Default)
        {
            parts.Add($"LengthPrefix = ScribeLengthPrefix.{lengthPrefix}");
        }

        if (member.TextEncoding != ScribeTextEncoding.Utf8)
        {
            parts.Add($"TextEncoding = ScribeTextEncoding.{member.TextEncoding}");
        }

        return $"[ScribeField({string.Join(", ", parts)})]";
    }

    private static string CSharpType(ScribeMemberPlan member)
    {
        switch (member.Kind)
        {
            case ScribeMemberKind.String:
                return "string";
            case ScribeMemberKind.Bytes:
                return "byte[]";
            case ScribeMemberKind.Array:
                return CSharpElement(member) + "[]";
            case ScribeMemberKind.List:
                return "List<" + CSharpElement(member) + ">";
            case ScribeMemberKind.Nested:
                return member.MemberType.Name;
            default:
                return CSharpPrimitive(member.MemberType);
        }
    }

    private static string CSharpElement(ScribeMemberPlan member)
    {
        var element = member.ElementType;
        if (element == typeof(string))
        {
            return "string";
        }

        if (element.IsEnum)
        {
            return element.Name;
        }

        if (member.ElementNestedPlan is not null)
        {
            return element.Name;
        }

        return CSharpPrimitive(element);
    }

    private static string CSharpPrimitive(Type type)
    {
        if (type.IsEnum)
        {
            return type.Name;
        }

        if (type == typeof(bool))
        {
            return "bool";
        }

        if (type == typeof(byte))
        {
            return "byte";
        }

        if (type == typeof(sbyte))
        {
            return "sbyte";
        }

        if (type == typeof(short))
        {
            return "short";
        }

        if (type == typeof(ushort))
        {
            return "ushort";
        }

        if (type == typeof(int))
        {
            return "int";
        }

        if (type == typeof(uint))
        {
            return "uint";
        }

        if (type == typeof(long))
        {
            return "long";
        }

        if (type == typeof(ulong))
        {
            return "ulong";
        }

        if (type == typeof(float))
        {
            return "float";
        }

        if (type == typeof(double))
        {
            return "double";
        }

        if (type == typeof(decimal))
        {
            return "decimal";
        }

        if (type == typeof(char))
        {
            return "char";
        }

        if (type == typeof(string))
        {
            return "string";
        }

        return type.Name;
    }

    private static string ProtoType(ScribeMemberPlan member)
    {
        switch (member.Kind)
        {
            case ScribeMemberKind.String:
                return "string";
            case ScribeMemberKind.Bytes:
                return "bytes";
            case ScribeMemberKind.Array:
            case ScribeMemberKind.List:
                return ProtoElement(member);
            case ScribeMemberKind.Nested:
                return member.MemberType.Name;
            default:
                return ProtoPrimitive(member.MemberType);
        }
    }

    private static string ProtoElement(ScribeMemberPlan member)
    {
        var element = member.ElementType;
        if (element == typeof(string))
        {
            return "string";
        }

        if (element.IsEnum)
        {
            return element.Name;
        }

        if (member.ElementNestedPlan is not null)
        {
            return element.Name;
        }

        return ProtoPrimitive(element);
    }

    private static string ProtoPrimitive(Type type)
    {
        if (type.IsEnum)
        {
            return type.Name;
        }

        if (type == typeof(bool))
        {
            return "bool";
        }

        if (type == typeof(sbyte) || type == typeof(short) || type == typeof(int))
        {
            return "int32";
        }

        if (type == typeof(byte) || type == typeof(ushort) || type == typeof(uint) || type == typeof(char))
        {
            return "uint32";
        }

        if (type == typeof(long))
        {
            return "int64";
        }

        if (type == typeof(ulong))
        {
            return "uint64";
        }

        if (type == typeof(float) || type == typeof(Half))
        {
            return "float";
        }

        if (type == typeof(double))
        {
            return "double";
        }

        return "string";
    }

    private static List<Type> SchemaEnumTypes(List<ScribeTypePlan> ordered)
    {
        return ordered
            .SelectMany(p => p.Members.Select(m => m.MemberType))
            .Concat(ordered.SelectMany(p => p.Members.Select(m => m.ElementType)))
            .Distinct()
            .Where(t => t.IsEnum)
            .OrderBy(t => t.FullName, StringComparer.Ordinal)
            .ToList();
    }

    private static string PythonType(ScribeMemberPlan member)
    {
        switch (member.Kind)
        {
            case ScribeMemberKind.String:
                return "str";
            case ScribeMemberKind.Bytes:
                return "bytes";
            case ScribeMemberKind.Array:
            case ScribeMemberKind.List:
                return "list[" + PythonElement(member) + "]";
            case ScribeMemberKind.Nested:
                return member.MemberType.Name;
            default:
                return PythonPrimitive(member.MemberType);
        }
    }

    private static string PythonElement(ScribeMemberPlan member)
    {
        var element = member.ElementType;
        if (element == typeof(string))
        {
            return "str";
        }

        if (element.IsEnum)
        {
            return element.Name;
        }

        if (member.ElementNestedPlan is not null)
        {
            return element.Name;
        }

        return PythonPrimitive(element);
    }

    private static string PythonPrimitive(Type type)
    {
        if (type.IsEnum)
        {
            return type.Name;
        }

        if (type == typeof(bool))
        {
            return "bool";
        }

        if (type == typeof(string) || type == typeof(char) || type == typeof(Guid) ||
            type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(TimeSpan))
        {
            return "str";
        }

        if (type == typeof(float) || type == typeof(double) || type == typeof(decimal) || type == typeof(Half))
        {
            return "float";
        }

        return "int";
    }

    private static string GoType(ScribeMemberPlan member)
    {
        switch (member.Kind)
        {
            case ScribeMemberKind.String:
                return "string";
            case ScribeMemberKind.Bytes:
                return "[]byte";
            case ScribeMemberKind.Array:
            case ScribeMemberKind.List:
                return "[]" + GoElement(member);
            case ScribeMemberKind.Nested:
                return member.MemberType.Name;
            default:
                return GoPrimitive(member.MemberType);
        }
    }

    private static string GoElement(ScribeMemberPlan member)
    {
        var element = member.ElementType;
        if (element == typeof(string))
        {
            return "string";
        }

        if (element.IsEnum)
        {
            return element.Name;
        }

        if (member.ElementNestedPlan is not null)
        {
            return element.Name;
        }

        return GoPrimitive(element);
    }

    private static string GoPrimitive(Type type)
    {
        if (type.IsEnum)
        {
            return type.Name;
        }

        if (type == typeof(bool))
        {
            return "bool";
        }

        if (type == typeof(string) || type == typeof(char) || type == typeof(Guid) ||
            type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(TimeSpan))
        {
            return "string";
        }

        if (type == typeof(byte))
        {
            return "uint8";
        }

        if (type == typeof(sbyte))
        {
            return "int8";
        }

        if (type == typeof(short))
        {
            return "int16";
        }

        if (type == typeof(ushort))
        {
            return "uint16";
        }

        if (type == typeof(int))
        {
            return "int32";
        }

        if (type == typeof(uint))
        {
            return "uint32";
        }

        if (type == typeof(long))
        {
            return "int64";
        }

        if (type == typeof(ulong))
        {
            return "uint64";
        }

        if (type == typeof(float) || type == typeof(Half))
        {
            return "float32";
        }

        if (type == typeof(double) || type == typeof(decimal))
        {
            return "float64";
        }

        return "int32";
    }

    private static string GoEnumUnderlying(Type enumType)
    {
        return Type.GetTypeCode(enumType) switch
        {
            TypeCode.SByte => "int8",
            TypeCode.Byte => "uint8",
            TypeCode.Int16 => "int16",
            TypeCode.UInt16 => "uint16",
            TypeCode.UInt32 => "uint32",
            TypeCode.Int64 => "int64",
            TypeCode.UInt64 => "uint64",
            _ => "int32",
        };
    }

    private static string RustType(ScribeMemberPlan member)
    {
        switch (member.Kind)
        {
            case ScribeMemberKind.String:
                return "String";
            case ScribeMemberKind.Bytes:
                return "Vec<u8>";
            case ScribeMemberKind.Array:
            case ScribeMemberKind.List:
                return "Vec<" + RustElement(member) + ">";
            case ScribeMemberKind.Nested:
                return member.MemberType.Name;
            default:
                return RustPrimitive(member.MemberType);
        }
    }

    private static string RustElement(ScribeMemberPlan member)
    {
        var element = member.ElementType;
        if (element == typeof(string))
        {
            return "String";
        }

        if (element.IsEnum)
        {
            return element.Name;
        }

        if (member.ElementNestedPlan is not null)
        {
            return element.Name;
        }

        return RustPrimitive(element);
    }

    private static string RustPrimitive(Type type)
    {
        if (type.IsEnum)
        {
            return type.Name;
        }

        if (type == typeof(bool))
        {
            return "bool";
        }

        if (type == typeof(string) || type == typeof(char) || type == typeof(Guid) ||
            type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(TimeSpan))
        {
            return "String";
        }

        if (type == typeof(byte))
        {
            return "u8";
        }

        if (type == typeof(sbyte))
        {
            return "i8";
        }

        if (type == typeof(short))
        {
            return "i16";
        }

        if (type == typeof(ushort))
        {
            return "u16";
        }

        if (type == typeof(int))
        {
            return "i32";
        }

        if (type == typeof(uint))
        {
            return "u32";
        }

        if (type == typeof(long))
        {
            return "i64";
        }

        if (type == typeof(ulong))
        {
            return "u64";
        }

        if (type == typeof(float) || type == typeof(Half))
        {
            return "f32";
        }

        if (type == typeof(double) || type == typeof(decimal))
        {
            return "f64";
        }

        return "i32";
    }

    private static string RustEnumUnderlying(Type enumType)
    {
        return Type.GetTypeCode(enumType) switch
        {
            TypeCode.SByte => "i8",
            TypeCode.Byte => "u8",
            TypeCode.Int16 => "i16",
            TypeCode.UInt16 => "u16",
            TypeCode.UInt32 => "u32",
            TypeCode.Int64 => "i64",
            TypeCode.UInt64 => "u64",
            _ => "i32",
        };
    }

    private static string DartType(ScribeMemberPlan member)
    {
        switch (member.Kind)
        {
            case ScribeMemberKind.String:
                return "String";
            case ScribeMemberKind.Bytes:
                return "Uint8List";
            case ScribeMemberKind.Array:
            case ScribeMemberKind.List:
                return "List<" + DartElement(member) + ">";
            case ScribeMemberKind.Nested:
                return member.MemberType.Name;
            default:
                return DartPrimitive(member.MemberType);
        }
    }

    private static string DartElement(ScribeMemberPlan member)
    {
        var element = member.ElementType;
        if (element == typeof(string))
        {
            return "String";
        }

        if (element.IsEnum)
        {
            return element.Name;
        }

        if (member.ElementNestedPlan is not null)
        {
            return element.Name;
        }

        return DartPrimitive(element);
    }

    private static string DartPrimitive(Type type)
    {
        if (type.IsEnum)
        {
            return type.Name;
        }

        if (type == typeof(bool))
        {
            return "bool";
        }

        if (type == typeof(string) || type == typeof(char) || type == typeof(Guid) ||
            type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(TimeSpan))
        {
            return "String";
        }

        if (type == typeof(float) || type == typeof(double) || type == typeof(decimal) || type == typeof(Half))
        {
            return "double";
        }

        return "int";
    }

    private static string DartFromJsonExpr(ScribeMemberPlan member, string expr, bool optional)
    {
        string core;
        switch (member.Kind)
        {
            case ScribeMemberKind.String:
                core = expr + " as String";
                break;
            case ScribeMemberKind.Bytes:
                core = $"Uint8List.fromList(({expr} as List<dynamic>).cast<int>())";
                break;
            case ScribeMemberKind.Array:
            case ScribeMemberKind.List:
                if (member.ElementNestedPlan is not null)
                {
                    core = $"({expr} as List<dynamic>).map((e) => {member.ElementType.Name}.fromJson(e as Map<String, dynamic>)).toList()";
                }
                else if (member.ElementType.IsEnum)
                {
                    core = $"({expr} as List<dynamic>).map((e) => {member.ElementType.Name}.values.firstWhere((v) => v.value == e as int)).toList()";
                }
                else
                {
                    core = $"({expr} as List<dynamic>).cast<{DartElement(member)}>().toList()";
                }

                break;
            case ScribeMemberKind.Nested:
                core = $"{member.MemberType.Name}.fromJson({expr} as Map<String, dynamic>)";
                break;
            default:
                if (member.MemberType.IsEnum)
                {
                    core = $"{member.MemberType.Name}.values.firstWhere((v) => v.value == {expr} as int)";
                }
                else if (member.MemberType == typeof(float) || member.MemberType == typeof(double) ||
                    member.MemberType == typeof(decimal) || member.MemberType == typeof(Half))
                {
                    core = $"({expr} as num).toDouble()";
                }
                else if (member.MemberType == typeof(bool))
                {
                    core = expr + " as bool";
                }
                else if (member.MemberType == typeof(string) || member.MemberType == typeof(char) ||
                    member.MemberType == typeof(Guid) || member.MemberType == typeof(DateTime) ||
                    member.MemberType == typeof(DateTimeOffset) || member.MemberType == typeof(TimeSpan))
                {
                    core = expr + " as String";
                }
                else
                {
                    core = expr + " as int";
                }

                break;
        }

        return optional ? $"{expr} == null ? null : {core}" : core;
    }

    private static string KotlinType(ScribeMemberPlan member)
    {
        switch (member.Kind)
        {
            case ScribeMemberKind.String:
                return "String";
            case ScribeMemberKind.Bytes:
                return "ByteArray";
            case ScribeMemberKind.Array:
            case ScribeMemberKind.List:
                return "List<" + KotlinElement(member) + ">";
            case ScribeMemberKind.Nested:
                return member.MemberType.Name;
            default:
                return KotlinPrimitive(member.MemberType);
        }
    }

    private static string KotlinElement(ScribeMemberPlan member)
    {
        var element = member.ElementType;
        if (element == typeof(string))
        {
            return "String";
        }

        if (element.IsEnum)
        {
            return element.Name;
        }

        if (member.ElementNestedPlan is not null)
        {
            return element.Name;
        }

        return KotlinPrimitive(element);
    }

    private static string KotlinPrimitive(Type type)
    {
        if (type.IsEnum)
        {
            return type.Name;
        }

        if (type == typeof(bool))
        {
            return "Boolean";
        }

        if (type == typeof(string) || type == typeof(char) || type == typeof(Guid) ||
            type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(TimeSpan))
        {
            return "String";
        }

        if (type == typeof(byte))
        {
            return "UByte";
        }

        if (type == typeof(sbyte))
        {
            return "Byte";
        }

        if (type == typeof(short))
        {
            return "Short";
        }

        if (type == typeof(ushort))
        {
            return "UShort";
        }

        if (type == typeof(int))
        {
            return "Int";
        }

        if (type == typeof(uint))
        {
            return "UInt";
        }

        if (type == typeof(long))
        {
            return "Long";
        }

        if (type == typeof(ulong))
        {
            return "ULong";
        }

        if (type == typeof(float) || type == typeof(Half))
        {
            return "Float";
        }

        if (type == typeof(double) || type == typeof(decimal))
        {
            return "Double";
        }

        return "Int";
    }

    private static void CollectDefs(ScribeTypePlan plan, Dictionary<string, ScribeTypePlan> defs)
    {
        foreach (var c in plan.UnionCases)
        {
            if (c.CasePlan.Type.FullName is string caseName && defs.TryAdd(caseName, c.CasePlan))
            {
                CollectDefs(c.CasePlan, defs);
            }
        }

        foreach (var member in plan.Members)
        {
            var nested = member.NestedPlan ?? member.ElementNestedPlan;
            if (nested?.Type.FullName is string fullName && defs.TryAdd(fullName, nested))
            {
                CollectDefs(nested, defs);
            }
        }
    }

    private static void CollectPlans(
        ScribeTypePlan plan, List<ScribeTypePlan> ordered, HashSet<string> seen)
    {
        foreach (var c in plan.UnionCases)
        {
            if (c.CasePlan.Type.FullName is string caseName && seen.Add(caseName))
            {
                ordered.Add(c.CasePlan);
                CollectPlans(c.CasePlan, ordered, seen);
            }
        }

        foreach (var member in plan.Members)
        {
            var nested = member.NestedPlan ?? member.ElementNestedPlan;
            if (nested?.Type.FullName is string fullName && seen.Add(fullName))
            {
                ordered.Add(nested);
                CollectPlans(nested, ordered, seen);
            }
        }
    }

    private static void AppendObjectSchema(StringBuilder output, ScribeTypePlan plan)
    {
        output.Append("\"type\":\"object\",\"properties\":{");
        var first = true;
        foreach (var member in plan.Members)
        {
            if (!first)
            {
                output.Append(',');
            }

            first = false;
            output.Append(JsonString(member.Name)).Append(':');
            AppendMemberSchema(output, member);
        }

        output.Append('}');
        var required = plan.Members
            .Where(m => !m.IsOptional && m.WhenSourceName is null)
            .Select(m => m.Name)
            .ToList();
        if (required.Count > 0)
        {
            output.Append(",\"required\":[");
            output.Append(string.Join(",", required.Select(JsonString)));
            output.Append(']');
        }
    }

    private static void AppendMemberSchema(StringBuilder output, ScribeMemberPlan member)
    {
        switch (member.Kind)
        {
            case ScribeMemberKind.String:
                output.Append("{\"type\":\"string\"}");
                break;
            case ScribeMemberKind.Bytes:
                output.Append("{\"type\":\"string\",\"contentEncoding\":\"base64\"}");
                break;
            case ScribeMemberKind.Array:
            case ScribeMemberKind.List:
                output.Append("{\"type\":\"array\",\"items\":");
                AppendElementSchema(output, member);
                output.Append('}');
                break;
            case ScribeMemberKind.Nested:
                output.Append("{\"$ref\":\"#/$defs/").Append(member.MemberType.Name).Append("\"}");
                break;
            default:
                AppendPrimitiveSchema(output, member.MemberType);
                break;
        }
    }

    private static void AppendElementSchema(StringBuilder output, ScribeMemberPlan member)
    {
        var element = member.ElementType;
        if (element == typeof(string))
        {
            output.Append("{\"type\":\"string\"}");
        }
        else if (member.ElementNestedPlan is not null)
        {
            output.Append("{\"$ref\":\"#/$defs/").Append(element.Name).Append("\"}");
        }
        else
        {
            AppendPrimitiveSchema(output, element);
        }
    }

    private static void AppendPrimitiveSchema(StringBuilder output, Type type)
    {
        if (type.IsEnum)
        {
            var values = string.Join(",", Enum.GetValues(type).Cast<object>().Select(Convert.ToInt64));
            output.Append("{\"type\":\"integer\",\"enum\":[").Append(values).Append("]}");
            return;
        }

        if (type == typeof(bool))
        {
            output.Append("{\"type\":\"boolean\"}");
        }
        else if (type == typeof(string) || type == typeof(char))
        {
            output.Append("{\"type\":\"string\"}");
        }
        else if (type == typeof(Guid))
        {
            output.Append("{\"type\":\"string\",\"format\":\"uuid\"}");
        }
        else if (type == typeof(DateTime) || type == typeof(DateTimeOffset))
        {
            output.Append("{\"type\":\"string\",\"format\":\"date-time\"}");
        }
        else if (type == typeof(TimeSpan))
        {
            output.Append("{\"type\":\"string\",\"format\":\"duration\"}");
        }
        else if (type == typeof(float) || type == typeof(double) ||
            type == typeof(decimal) || type == typeof(Half))
        {
            output.Append("{\"type\":\"number\"}");
        }
        else if (type == typeof(byte) || type == typeof(sbyte) ||
            type == typeof(short) || type == typeof(ushort) ||
            type == typeof(int) || type == typeof(uint))
        {
            output.Append("{\"type\":\"integer\"");
            if (type != typeof(int) && type != typeof(short) && type != typeof(sbyte))
            {
                output.Append(",\"minimum\":0");
            }

            output.Append('}');
        }
        else if (type == typeof(long))
        {
            output.Append("{\"type\":\"integer\"}");
        }
        else if (type == typeof(ulong))
        {
            output.Append("{\"type\":\"integer\",\"minimum\":0}");
        }
        else
        {
            output.Append("{\"type\":\"integer\"}");
        }
    }

    private static string TypeScriptType(ScribeMemberPlan member)
    {
        switch (member.Kind)
        {
            case ScribeMemberKind.String:
                return "string";
            case ScribeMemberKind.Bytes:
                return "Uint8Array";
            case ScribeMemberKind.Array:
            case ScribeMemberKind.List:
                return TypeScriptElement(member) + "[]";
            case ScribeMemberKind.Nested:
                return member.MemberType.Name;
            default:
                return TypeScriptPrimitive(member.MemberType);
        }
    }

    private static string TypeScriptElement(ScribeMemberPlan member)
    {
        var element = member.ElementType;
        if (element == typeof(string))
        {
            return "string";
        }

        if (element.IsEnum)
        {
            return element.Name;
        }

        if (member.ElementNestedPlan is not null)
        {
            return element.Name;
        }

        return TypeScriptPrimitive(element);
    }

    private static string TypeScriptPrimitive(Type type)
    {
        if (type.IsEnum)
        {
            return type.Name;
        }

        if (type == typeof(bool))
        {
            return "boolean";
        }

        if (type == typeof(string) || type == typeof(char) || type == typeof(Guid) ||
            type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(TimeSpan))
        {
            return "string";
        }

        if (type == typeof(long) || type == typeof(ulong))
        {
            return "bigint";
        }

        return "number";
    }

    private static string JsonString(string value)
    {
        return "\"" + value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
    }
}
