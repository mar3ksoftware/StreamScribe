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
public static partial class ScribeSchema
{
    /// <summary>
    /// Gets the JSON Schema (draft 2020-12) of model <c>T</c>'s JSON projection.
    /// </summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <returns>The schema document as a JSON string.</returns>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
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
    /// <returns>TypeScript source: one <c>export interface</c> per model plus one <c>export type</c> per enum.</returns>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>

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

}
