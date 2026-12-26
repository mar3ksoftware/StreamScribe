using System.Text;

namespace StreamScribe.Serialization;

public static partial class ScribeSchema
{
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

    private static string JsonString(string value)
    {
        return "\"" + value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
    }

}
