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
