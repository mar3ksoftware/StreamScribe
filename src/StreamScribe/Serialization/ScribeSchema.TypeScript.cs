using System.Text;

namespace StreamScribe.Serialization;

public static partial class ScribeSchema
{
    /// <summary>
    /// Gets TypeScript interfaces for model <c>T</c> and every nested model it uses.
    /// </summary>
    /// <typeparam name="T">The annotated model type.</typeparam>
    /// <returns>TypeScript source: one <c>export interface</c> per model plus one <c>export type</c> per enum.</returns>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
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
    /// <returns>Python source: one <c>@dataclass</c> per model, one <c>IntEnum</c> per enum.</returns>
    /// <exception cref="ScribeSerializationException">The type is not a usable model.</exception>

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

}
