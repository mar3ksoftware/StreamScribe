using System.Globalization;
using System.Text;

using StreamScribe.Stream;
using StreamScribe.Stream.Generic;

namespace StreamScribe.Serialization;

/// <summary>
/// Debugging helpers for attribute-driven serialization.
/// </summary>
public static partial class ScribeDebug
{
    /// <summary>
    /// Describes the resolved wire layout of an annotated type: member order, types,
    /// endianness, framing and bit packing, one block per member.
    /// </summary>
    /// <typeparam name="T">The annotated type.</typeparam>
    /// <returns>A human-readable multi-line layout description.</returns>
    /// <exception cref="ScribeSerializationException">The type is not usable for serialization.</exception>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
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
        if (plan.IsUnion)
        {
            foreach (var c in plan.UnionCases)
            {
                output.AppendLine($"  [tag {c.Tag}] {c.CaseType.FullName}");
            }
        }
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

            if (member.WhenSourceIndex >= 0)
            {
                details.Append($", when {member.WhenSourceName}");
            }

            if (member.Converter != null)
            {
                details.Append($", converter {member.Converter.GetType().FullName}");
            }

            if (member.ConverterName != null)
            {
                details.Append($", inline converter '{member.ConverterName}'");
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

    /// <summary>
    /// Computes a stable 64-bit layout hash of an annotated type's resolved wire
    /// layout, rendered as 16 lowercase hexadecimal characters.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The hash covers everything that affects the bytes on the wire: member order,
    /// kinds, types, endianness, formats, length framing, fixed sizes, bit packing,
    /// count and condition sources, optionality, padding, text encoding and
    /// converters. Member <em>names</em> are deliberately excluded (except as
    /// <c>CountFrom</c>/<c>When</c> targets, where a rename breaks the reference),
    /// so renaming a member without changing its encoding keeps the hash.
    /// </para>
    /// <para>
    /// Record the hash in a test to detect accidental wire-format changes: any
    /// layout edit changes the hash, and changing it on purpose means bumping the
    /// protocol version. Nested types are covered by name only — hash nested models
    /// separately for full coverage.
    /// </para>
    /// </remarks>
    /// <typeparam name="T">The annotated type.</typeparam>
    /// <returns>16 lowercase hexadecimal characters (FNV-1a, 64-bit).</returns>
    /// <exception cref="ScribeSerializationException">The type is not usable for serialization.</exception>
    [global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(global::System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
    public static string LayoutHash<T>()
    {
        return LayoutHash(typeof(T));
    }

    /// <summary>
    /// Computes a stable 64-bit layout hash of an annotated type's resolved wire
    /// layout, rendered as 16 lowercase hexadecimal characters. See
    /// <see cref="LayoutHash{T}"/> for the covered properties and versioning use.
    /// </summary>
    /// <param name="type">The annotated type.</param>
    /// <returns>16 lowercase hexadecimal characters (FNV-1a, 64-bit).</returns>
    /// <exception cref="ScribeSerializationException">The type is not usable for serialization.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <c>null</c>.</exception>
    public static string LayoutHash(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var plan = ScribeSerializer.GetPlan(type);
        var output = new StringBuilder();
        output.Append(StableTypeName(plan.Type)).Append(';');
        if (plan.IsUnion)
        {
            output.Append("union|");
            foreach (var c in plan.UnionCases)
            {
                output.Append(c.Tag).Append(':').Append(StableTypeName(c.CaseType)).Append(';');
            }
        }
        foreach (var member in plan.Members)
        {
            output.Append(member.Order).Append('|');
            output.Append((int)member.Kind).Append('|');
            output.Append(StableTypeName(member.MemberType)).Append('|');
            output.Append(StableTypeName(member.CodecType)).Append('|');
            output.Append(member.IsEnum ? '1' : '0').Append('|');
            output.Append((int)member.Endian).Append('|');
            output.Append((int)member.Format).Append('|');
            output.Append((int)member.Prefix).Append('|');
            output.Append(member.FixedLength).Append('|');
            output.Append(member.BitOffset).Append('|');
            output.Append(member.BitWidth).Append('|');
            output.Append(member.CountFromName ?? "-").Append('|');
            output.Append(member.WhenSourceName ?? "-").Append('|');
            output.Append(member.IsOptional ? '1' : '0').Append('|');
            output.Append(member.PadAfter).Append('|');
            output.Append((int)member.TextEncoding).Append('|');
            output.Append(member.ConverterName is null ? member.Converter?.GetType().FullName ?? "-" : "named:" + member.ConverterName).Append(';');
        }

        return Fnv1a64(output.ToString());
    }

    private static string StableTypeName(Type type)
    {
        if (type.IsArray)
        {
            return StableTypeName(type.GetElementType()!) + "[]";
        }

        if (type.IsGenericType)
        {
            var definition = type.GetGenericTypeDefinition().FullName ?? type.Name;
            var tick = definition.IndexOf('`');
            var head = tick >= 0 ? definition.Substring(0, tick) : definition;
            var args = new StringBuilder();
            foreach (var argument in type.GetGenericArguments())
            {
                if (args.Length > 0)
                {
                    args.Append(',');
                }

                args.Append(StableTypeName(argument));
            }

            return head + "<" + args.ToString() + ">";
        }

        return type.FullName ?? type.Name;
    }

    private static string Fnv1a64(string text)
    {
        const ulong Offset = 14695981039346656037UL;
        const ulong Prime = 1099511628211UL;
        var hash = Offset;
        foreach (var b in System.Text.Encoding.UTF8.GetBytes(text))
        {
            hash ^= b;
            hash *= Prime;
        }

        return hash.ToString("x16");
    }
}
