using System.Text;

namespace StreamScribe.Serialization;

/// <summary>
/// Debugging helpers for attribute-driven serialization.
/// </summary>
public static class ScribeDebug
{
    /// <summary>
    /// Describes the resolved wire layout of an annotated type: member order, types,
    /// endianness, framing and bit packing, one block per member.
    /// </summary>
    /// <typeparam name="T">The annotated type.</typeparam>
    /// <returns>A human-readable multi-line layout description.</returns>
    /// <exception cref="ScribeSerializationException">The type is not usable for serialization.</exception>
    public static string DumpLayout<T>()
    {
        return DumpLayout(typeof(T));
    }

    /// <summary>
    /// Describes the resolved wire layout of an annotated type: member order, types,
    /// endianness, framing and bit packing, one block per member.
    /// </summary>
    /// <param name="type">The annotated type.</param>
    /// <returns>A human-readable multi-line layout description.</returns>
    /// <exception cref="ScribeSerializationException">The type is not usable for serialization.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <c>null</c>.</exception>
    public static string DumpLayout(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var plan = ScribeSerializer.GetPlan(type);
        var output = new StringBuilder();
        output.AppendLine($"{plan.Type.FullName} ({plan.Members.Length} members)");
        foreach (var member in plan.Members)
        {
            var details = new StringBuilder();
            details.Append(member.MemberType.FullName);
            if (member.IsBitField)
            {
                var group = plan.BitGroups[member.Order];
                details.Append($", bits {member.BitOffset}+{member.BitWidth} of {group.StorageBits} ({group.Endian})");
            }
            else if (member.Kind == ScribeMemberKind.Nested)
            {
                details.Append($", nested ({member.Endian} default)");
            }
            else
            {
                details.Append($", {member.Endian}");
            }

            if (member.Format != ScribeFormat.Default)
            {
                details.Append($", {member.Format}");
            }

            if (member.Kind == ScribeMemberKind.String || member.Kind == ScribeMemberKind.Bytes ||
                member.Kind == ScribeMemberKind.Array || member.Kind == ScribeMemberKind.List)
            {
                details.Append(member.FixedLength > 0 ? $", fixed {member.FixedLength}" : $", prefix {member.Prefix}");
            }

            if (!string.IsNullOrEmpty(member.CountFromName))
            {
                details.Append($", count from {member.CountFromName}");
            }

            if (member.Converter != null)
            {
                details.Append($", converter {member.Converter.GetType().FullName}");
            }

            if (member.TextEncoding != ScribeTextEncoding.Utf8)
            {
                details.Append($", {member.TextEncoding}");
            }

            if (member.IsOptional)
            {
                details.Append(", optional");
            }

            if (member.PadAfter > 0)
            {
                details.Append($", pad {member.PadAfter}");
            }

            output.AppendLine($"  [{member.Order}] {member.Name} : {details}");
        }

        return output.ToString();
    }
}
