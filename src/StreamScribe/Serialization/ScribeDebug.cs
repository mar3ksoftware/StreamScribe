using System.Globalization;
using System.Text;

using StreamScribe.Stream;
using StreamScribe.Stream.Generic;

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

    /// <summary>
    /// Dumps the wire baseline for protocol entry points: one line per member
    /// (<c>Type.Member: Order</c>) and one per union case (<c>Type#tag: Case</c>),
    /// sorted, with nested and case types followed transitively.
    /// </summary>
    /// <remarks>
    /// Check the output into source control (e.g. <c>ScribeBaseline.txt</c>) and
    /// verify it in a test with <see cref="VerifyBaseline(string,System.Type[])"/>.
    /// Regenerate only for intentional protocol changes and review the diff:
    /// any other change means the wire format drifted by accident.
    /// </remarks>
    /// <param name="roots">Protocol entry-point model types.</param>
    /// <returns>The sorted baseline text (LF line endings, no trailing newline).</returns>
    /// <exception cref="ScribeSerializationException">A type is not a usable model.</exception>
    public static string DumpBaseline(params Type[] roots)
    {
        return DumpBaseline((System.Collections.Generic.IEnumerable<Type>)roots);
    }

    /// <summary>
    /// Dumps the wire baseline for protocol entry points. See
    /// <see cref="DumpBaseline(System.Type[])"/>.
    /// </summary>
    /// <param name="roots">Protocol entry-point model types.</param>
    /// <returns>The sorted baseline text (LF line endings, no trailing newline).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="roots"/> is <c>null</c>.</exception>
    /// <exception cref="ScribeSerializationException">A type is not a usable model.</exception>
    public static string DumpBaseline(System.Collections.Generic.IEnumerable<Type> roots)
    {
        ArgumentNullException.ThrowIfNull(roots);
        var ordered = new System.Collections.Generic.List<ScribeTypePlan>();
        var seen = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);
        foreach (var root in roots)
        {
            ArgumentNullException.ThrowIfNull(root);
            var plan = ScribeSerializer.GetPlan(root);
            if (plan.Type.FullName is string name && seen.Add(name))
            {
                ordered.Add(plan);
                CollectBaselinePlans(plan, ordered, seen);
            }
        }

        ordered.Sort((a, b) => System.StringComparer.Ordinal.Compare(
            a.Type.FullName ?? a.Type.Name, b.Type.FullName ?? b.Type.Name));

        var output = new StringBuilder();
        output.AppendLine("# StreamScribe wire baseline v1. Lines: 'Type.Member: Order' and 'Type#tag: Case'.");
        output.AppendLine("# Regenerate with ScribeDebug.DumpBaseline() only for intentional protocol changes and review the diff.");
        foreach (var plan in ordered)
        {
            var typeName = plan.Type.FullName ?? plan.Type.Name;
            var members = new System.Collections.Generic.List<ScribeMemberPlan>(plan.Members);
            members.Sort((a, b) =>
            {
                var order = a.Order.CompareTo(b.Order);
                return order != 0 ? order : System.StringComparer.Ordinal.Compare(a.Name, b.Name);
            });

            foreach (var member in members)
            {
                output.Append(typeName).Append('.').Append(member.Name).Append(": ").AppendLine(member.Order.ToString());
            }

            foreach (var c in plan.UnionCases)
            {
                output.Append(typeName).Append('#').Append(c.Tag).Append(": ").AppendLine(c.CaseType.FullName ?? c.CaseType.Name);
            }
        }

        return output.ToString().TrimEnd('\n', '\r');
    }

    /// <summary>
    /// Verifies the checked-in wire baseline against the current models.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The evolution policy: removing a type or member, changing an order or a
    /// union case set, and adding a <em>required</em> member all break the wire
    /// format and throw. Adding an <em>optional</em> member is the one safe
    /// extension (trailing-optional reads stay compatible). New model types are
    /// allowed — they cannot change existing bytes; reachability flows through
    /// members, which are checked themselves.
    /// </para>
    /// </remarks>
    /// <param name="baselineText">The checked-in baseline (see <see cref="DumpBaseline(System.Type[])"/>).</param>
    /// <param name="roots">The same protocol entry points the baseline was dumped from.</param>
    /// <exception cref="ArgumentNullException"><paramref name="baselineText"/> or <paramref name="roots"/> is <c>null</c>.</exception>
    /// <exception cref="ScribeSerializationException">The baseline is malformed or the wire layout drifted.</exception>
    public static void VerifyBaseline(string baselineText, params Type[] roots)
    {
        VerifyBaseline(baselineText, (System.Collections.Generic.IEnumerable<Type>)roots);
    }

    /// <summary>
    /// Verifies the checked-in wire baseline against the current models. See
    /// <see cref="VerifyBaseline(string,System.Type[])"/>.
    /// </summary>
    /// <param name="baselineText">The checked-in baseline.</param>
    /// <param name="roots">The protocol entry points.</param>
    /// <exception cref="ArgumentNullException"><paramref name="baselineText"/> or <paramref name="roots"/> is <c>null</c>.</exception>
    /// <exception cref="ScribeSerializationException">The baseline is malformed or the wire layout drifted.</exception>
    public static void VerifyBaseline(string baselineText, System.Collections.Generic.IEnumerable<Type> roots)
    {
        ArgumentNullException.ThrowIfNull(baselineText);
        ArgumentNullException.ThrowIfNull(roots);

        var baseline = ParseBaseline(baselineText);
        var current = new System.Collections.Generic.Dictionary<string, ScribeTypePlan>(System.StringComparer.Ordinal);
        foreach (var root in roots)
        {
            ArgumentNullException.ThrowIfNull(root);
            var plan = ScribeSerializer.GetPlan(root);
            if (plan.Type.FullName is string name && current.TryAdd(name, plan))
            {
                CollectBaselinePlans(plan, current);
            }
        }

        var problems = new System.Collections.Generic.List<string>();
        foreach (var (typeName, baseEntry) in baseline)
        {
            if (!current.TryGetValue(typeName, out var plan))
            {
                problems.Add($"Type '{typeName}' is in the baseline but no longer reachable from the protocol roots.");
                continue;
            }

            var byName = new System.Collections.Generic.Dictionary<string, ScribeMemberPlan>(System.StringComparer.Ordinal);
            foreach (var member in plan.Members)
            {
                byName[member.Name] = member;
            }

            foreach (var (memberName, baseOrder) in baseEntry.Members)
            {
                if (!byName.TryGetValue(memberName, out var member))
                {
                    problems.Add($"Member '{typeName}.{memberName}' was removed (baseline order {baseOrder}).");
                }
                else if (member.Order != baseOrder)
                {
                    problems.Add($"Member '{typeName}.{memberName}' moved from order {baseOrder} to {member.Order}. Renumbering breaks the wire format.");
                }
            }

            foreach (var member in plan.Members)
            {
                if (!baseEntry.Members.ContainsKey(member.Name) && !member.IsOptional)
                {
                    problems.Add($"Member '{typeName}.{member.Name}' (order {member.Order}) is new and required. Only optional members may be added.");
                }
            }

            var baseCases = new System.Collections.Generic.Dictionary<int, string>();
            foreach (var (tag, caseName) in baseEntry.Cases)
            {
                baseCases[tag] = caseName;
            }

            var currentCases = new System.Collections.Generic.Dictionary<int, string>();
            foreach (var c in plan.UnionCases)
            {
                currentCases[c.Tag] = c.CaseType.FullName ?? c.CaseType.Name;
            }

            if (!DictionariesEqual(baseCases, currentCases))
            {
                problems.Add($"Union '{typeName}' changed case set (baseline [{FormatCases(baseCases)}], now [{FormatCases(currentCases)}]). Case changes break the wire format.");
            }
        }

        if (problems.Count > 0)
        {
            throw new ScribeSerializationException(
                "Wire baseline drift detected:\n- " + string.Join("\n- ", problems));
        }
    }

    private static void CollectBaselinePlans(ScribeTypePlan plan, System.Collections.Generic.List<ScribeTypePlan> ordered, System.Collections.Generic.HashSet<string> seen)
    {
        var queue = new System.Collections.Generic.Queue<ScribeTypePlan>();
        queue.Enqueue(plan);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var member in current.Members)
            {
                var nested = member.NestedPlan ?? member.ElementNestedPlan;
                if (nested?.Type.FullName is string name && seen.Add(name))
                {
                    ordered.Add(nested);
                    queue.Enqueue(nested);
                }
            }

            foreach (var c in current.UnionCases)
            {
                if (c.CasePlan.Type.FullName is string caseName && seen.Add(caseName))
                {
                    ordered.Add(c.CasePlan);
                    queue.Enqueue(c.CasePlan);
                }
            }
        }
    }

    private static void CollectBaselinePlans(ScribeTypePlan plan, System.Collections.Generic.Dictionary<string, ScribeTypePlan> map)
    {
        var seen = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);
        if (plan.Type.FullName is string root)
        {
            seen.Add(root);
        }

        var queue = new System.Collections.Generic.Queue<ScribeTypePlan>();
        queue.Enqueue(plan);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var member in current.Members)
            {
                var nested = member.NestedPlan ?? member.ElementNestedPlan;
                if (nested?.Type.FullName is string name && map.TryAdd(name, nested) && seen.Add(name))
                {
                    queue.Enqueue(nested);
                }
            }

            foreach (var c in current.UnionCases)
            {
                if (c.CasePlan.Type.FullName is string caseName && map.TryAdd(caseName, c.CasePlan) && seen.Add(caseName))
                {
                    queue.Enqueue(c.CasePlan);
                }
            }
        }
    }

    /// <summary>Checks whether two saved baselines describe the same recorded member orders and union case sets.</summary>
    /// <param name="expected">The reference baseline text.</param>
    /// <param name="actual">The candidate baseline text.</param>
    /// <returns><c>true</c> when both baselines record the same member orders and union case sets.</returns>
    /// <exception cref="ScribeSerializationException">Either baseline is malformed.</exception>
    /// <remarks>Ignores line order and comments. Additions count as differences because saved baselines do not record optionality.</remarks>
    public static bool BaselinesMatch(string expected, string actual)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);
        var left = ParseBaseline(expected);
        var right = ParseBaseline(actual);
        return left.Count == right.Count && left.All(type =>
            right.TryGetValue(type.Key, out var entry) &&
            type.Value.Members.Count == entry.Members.Count &&
            type.Value.Members.All(member => entry.Members.TryGetValue(member.Key, out var order) && order == member.Value) &&
            type.Value.Cases.OrderBy(c => c.Tag).ThenBy(c => c.CaseName, StringComparer.Ordinal)
                .SequenceEqual(entry.Cases.OrderBy(c => c.Tag).ThenBy(c => c.CaseName, StringComparer.Ordinal)));
    }

    private sealed class BaselineTypeEntry
    {
        internal readonly System.Collections.Generic.Dictionary<string, int> Members = new(System.StringComparer.Ordinal);
        internal readonly System.Collections.Generic.List<(int Tag, string CaseName)> Cases = new();
    }

    private static System.Collections.Generic.Dictionary<string, BaselineTypeEntry> ParseBaseline(string text)
    {
        var result = new System.Collections.Generic.Dictionary<string, BaselineTypeEntry>(System.StringComparer.Ordinal);
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line.Length == 0 || line.StartsWith("#", System.StringComparison.Ordinal))
            {
                continue;
            }

            var colon = line.LastIndexOf(':');
            if (colon < 0)
            {
                throw new ScribeSerializationException($"Malformed baseline line {i + 1}: '{line}'.");
            }

            var left = line.Substring(0, colon).Trim();
            var right = line.Substring(colon + 1).Trim();
            var hash = left.IndexOf('#');
            if (hash >= 0)
            {
                var unionTypeName = left.Substring(0, hash);
                if (!int.TryParse(left.Substring(hash + 1), out var tag) || right.Length == 0)
                {
                    throw new ScribeSerializationException($"Malformed baseline line {i + 1}: '{line}'.");
                }

                if (!result.TryGetValue(unionTypeName, out var unionEntry))
                {
                    unionEntry = new BaselineTypeEntry();
                    result[unionTypeName] = unionEntry;
                }

                unionEntry.Cases.Add((tag, right));
            }
            else
            {
                var dot = left.LastIndexOf('.');
                if (dot < 0 || !int.TryParse(right, out var order))
                {
                    throw new ScribeSerializationException($"Malformed baseline line {i + 1}: '{line}'.");
                }

                var memberTypeName = left.Substring(0, dot);
                var memberName = left.Substring(dot + 1);
                if (!result.TryGetValue(memberTypeName, out var memberEntry))
                {
                    memberEntry = new BaselineTypeEntry();
                    result[memberTypeName] = memberEntry;
                }

                memberEntry.Members[memberName] = order;
            }
        }

        return result;
    }

    private static bool DictionariesEqual(
        System.Collections.Generic.Dictionary<int, string> a,
        System.Collections.Generic.Dictionary<int, string> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        foreach (var (key, value) in a)
        {
            if (!b.TryGetValue(key, out var other) || other != value)
            {
                return false;
            }
        }

        return true;
    }

    private static string FormatCases(System.Collections.Generic.Dictionary<int, string> cases)
    {
        var tags = new System.Collections.Generic.List<int>(cases.Keys);
        tags.Sort();
        var parts = new System.Collections.Generic.List<string>();
        foreach (var tag in tags)
        {
            parts.Add(tag + ":" + cases[tag]);
        }

        return string.Join(",", parts);
    }

    /// <summary>
    /// Decodes <paramref name="data"/> as <typeparamref name="T"/> and describes
    /// every member's byte span, encoding and decoded value, one line per member.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The output is an annotated hex-dump: each line shows the byte range
    /// (<c>start..end</c> in hex), the dotted member path, what was decoded and
    /// the raw bytes (lowercase hex, capped at 16 bytes per line). Absent trailing
    /// <c>Optional</c> members and skipped <c>When</c> members appear as
    /// <c>&lt;absent: ...&gt;</c> markers consuming zero bytes; truncated input
    /// ends the dump with a <c>&lt;truncated: ...&gt;</c> marker instead of
    /// throwing. Anything else invalid (bad model, unknown union tag, exceeded
    /// limits) throws exactly like the serializer.
    /// </para>
    /// <para>
    /// At most 20,000 lines are emitted; longer payloads (e.g. huge collections)
    /// end with a <c>&lt;... truncated: too many entries&gt;</c> marker.
    /// </para>
    /// </remarks>
    /// <typeparam name="T">The annotated type the bytes were written as.</typeparam>
    /// <param name="data">The encoded bytes.</param>
    /// <returns>The annotated hex-dump (LF line endings, no trailing newline).</returns>
    /// <exception cref="ScribeSerializationException">The type is not usable for serialization, or the data violates it.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is <c>null</c>.</exception>
    public static string Inspect<T>(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return Inspect(typeof(T), (ReadOnlyMemory<byte>)data);
    }

    /// <summary>
    /// Decodes <paramref name="data"/> as <paramref name="type"/> and describes
    /// every member's byte span, encoding and decoded value. See
    /// <see cref="Inspect{T}(byte[])"/>.
    /// </summary>
    /// <param name="type">The annotated type the bytes were written as.</param>
    /// <param name="data">The encoded bytes.</param>
    /// <returns>The annotated hex-dump (LF line endings, no trailing newline).</returns>
    /// <exception cref="ScribeSerializationException">The type is not usable for serialization, or the data violates it.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> or <paramref name="data"/> is <c>null</c>.</exception>
    public static string Inspect(Type type, byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return Inspect(type, (ReadOnlyMemory<byte>)data);
    }

    /// <summary>
    /// Decodes <paramref name="data"/> as <typeparamref name="T"/> and describes
    /// every member's byte span, encoding and decoded value. See
    /// <see cref="Inspect{T}(byte[])"/>.
    /// </summary>
    /// <typeparam name="T">The annotated type the bytes were written as.</typeparam>
    /// <param name="data">The encoded bytes.</param>
    /// <returns>The annotated hex-dump (LF line endings, no trailing newline).</returns>
    /// <exception cref="ScribeSerializationException">The type is not usable for serialization, or the data violates it.</exception>
    public static string Inspect<T>(ReadOnlyMemory<byte> data)
    {
        return Inspect(typeof(T), data);
    }

    /// <summary>
    /// Decodes <paramref name="data"/> as <paramref name="type"/> and describes
    /// every member's byte span, encoding and decoded value. See
    /// <see cref="Inspect{T}(byte[])"/>.
    /// </summary>
    /// <param name="type">The annotated type the bytes were written as.</param>
    /// <param name="data">The encoded bytes.</param>
    /// <returns>The annotated hex-dump (LF line endings, no trailing newline).</returns>
    /// <exception cref="ScribeSerializationException">The type is not usable for serialization, or the data violates it.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <c>null</c>.</exception>
    public static string Inspect(Type type, ReadOnlyMemory<byte> data)
    {
        ArgumentNullException.ThrowIfNull(type);
        var label = type.FullName ?? type.Name;
        var plan = ScribeSerializer.GetPlan(type);
        using var stream = StreamBuilder.CreateImmutable(data);
        if (stream is not IStreamContext cursor)
        {
            throw new ScribeSerializationException(
                $"Cannot inspect '{label}': the stream does not expose positions.");
        }

        var walk = new InspectWalk(stream, cursor, data, ScribeSerializerOptions.Default);
        var incomplete = false;
        try
        {
            walk.Plan(plan, label, 0);
        }
        catch (EndOfStreamException ex)
        {
            walk.Marker(label, "truncated: " + ex.Message);
            incomplete = true;
        }
        catch (FormatException ex)
        {
            walk.Marker(label, "malformed: " + ex.Message);
            incomplete = true;
        }

        if (!incomplete && !walk.Capped && cursor.Remaining > 0)
        {
            walk.Line(cursor.Position, data.Length, label + ".<end>", "trailing " + cursor.Remaining + " byte(s) ignored", null);
        }

        return walk.Output.ToString().TrimEnd('\n', '\r');
    }

    private const int MaxInspectLines = 20000;
    private const int MaxInspectHexBytes = 16;
    private const int MaxInspectPreviewChars = 48;

    private sealed class InspectWalk
    {
        internal readonly IReadContext Stream;
        internal readonly IStreamContext Cursor;
        internal readonly ReadOnlyMemory<byte> Data;
        internal readonly ScribeSerializerOptions Options;
        internal readonly StringBuilder Output = new();
        internal int Lines;
        internal bool Capped;

        internal InspectWalk(IReadContext stream, IStreamContext cursor, ReadOnlyMemory<byte> data, ScribeSerializerOptions options)
        {
            Stream = stream;
            Cursor = cursor;
            Data = data;
            Options = options;
        }

        internal void Plan(ScribeTypePlan plan, string path, int depth)
        {
            if (depth > Options.MaxDepth)
            {
                throw new ScribeSerializationException(
                    $"Maximum deserialization depth {Options.MaxDepth} exceeded at '{path}'. The data is nested deeper than allowed.");
            }

            if (plan.IsUnion)
            {
                Union(plan, path, depth);
                return;
            }

            var values = new object?[plan.Members.Length];
            for (var i = 0; i < plan.Members.Length; i++)
            {
                var member = plan.Members[i];
                if (member.IsBitField)
                {
                    var group = plan.BitGroups[member.Order];
                    var start = Cursor.Position;
                    var packed = ScribeWire.ReadBitUnit(Stream, group.StorageBits, group.Endian);
                    var end = Cursor.Position;
                    for (var k = 0; k < group.Members.Length; k++)
                    {
                        var field = group.Members[k];
                        var fieldValue = ScribeWire.DecodeBits(packed, field.BitOffset, field.BitWidth, field.CodecType, field.IsEnum, field.MemberType, field.Name);
                        values[i + k] = fieldValue;
                        Line(start, end, path + "." + field.Name, $"bits {field.BitOffset}+{field.BitWidth} of {group.StorageBits} ({group.Endian})", Preview(fieldValue));
                    }

                    while (i + 1 < plan.Members.Length && plan.Members[i + 1].Order == member.Order)
                    {
                        i++;
                    }

                    continue;
                }

                if (member.IsOptional && Cursor.Remaining == 0)
                {
                    Marker(path + "." + member.Name, "absent: end of input");
                    break;
                }

                if (member.WhenSourceIndex >= 0 && !member.EvaluateWhen(values[member.WhenSourceIndex]))
                {
                    var whenText = member.WhenOp == 0
                        ? "absent: When '" + member.WhenSourceName + "' was not true"
                        : "absent: condition '" + member.WhenSourceName + "' was not satisfied";
                    Marker(path + "." + member.Name, whenText);
                    continue;
                }

                values[i] = Member(member, path, values, depth);
                if (member.PadAfter > 0)
                {
                    var padStart = Cursor.Position;
                    Stream.SkipBytes(member.PadAfter);
                    Line(padStart, Cursor.Position, path + "." + member.Name, $"pad {member.PadAfter}", null);
                }
            }
        }

        internal void Union(ScribeTypePlan plan, string path, int depth)
        {
            var start = Cursor.Position;
            var tag = (int)Stream.ReadVarUInt32();
            var end = Cursor.Position;
            foreach (var c in plan.UnionCases)
            {
                if (c.Tag != tag)
                {
                    continue;
                }

                Line(start, end, path, "union tag", tag + " (" + (c.CaseType.FullName ?? c.CaseType.Name) + ")");
                Plan(c.CasePlan, path, depth + 1);
                return;
            }

            throw new ScribeSerializationException(
                $"Unknown union tag {tag} for '{plan.Type.FullName}'. The peer speaks a newer protocol version; update this end.");
        }

        internal object? Member(ScribeMemberPlan member, string path, object?[] values, int depth)
        {
            var at = path + "." + member.Name;
            if (member.ConverterName != null)
            {
                var namedStart = Cursor.Position;
                var named = ScribeConverters.Resolve(member.ConverterName, member.MemberType, member.Name).Read(Stream, member.Attr!, member.Endian);
                Line(namedStart, Cursor.Position, at, "inline converter '" + member.ConverterName + "'", Preview(named));
                return named;
            }

            if (member.Converter != null)
            {
                var converterStart = Cursor.Position;
                var converted = member.Converter.Read(Stream, member.Attr!, member.Endian);
                var converterEnd = Cursor.Position;
                Line(converterStart, converterEnd, at, "converter " + member.Converter.GetType().FullName, Preview(converted));
                return converted;
            }

            switch (member.Kind)
            {
                case ScribeMemberKind.Primitive:
                {
                    var start = Cursor.Position;
                    var value = ScribeSerializer.ReadPrimitiveValue(Stream, member.CodecType, member.IsEnum, member.MemberType, member.Endian, member.Format);
                    Line(start, Cursor.Position, at, DescribePrimitive(member), Preview(value));
                    return value;
                }

                case ScribeMemberKind.String:
                {
                    var start = Cursor.Position;
                    var count = member.CountFromIndex >= 0 ? ScribeWire.ToCount(values[member.CountFromIndex], member.Name) : -1;
                    var value = ScribeWire.ReadString(Stream, member.Endian, member.Prefix, member.FixedLength, member.TextEncoding, Options, count, member.Name);
                    Line(start, Cursor.Position, at, $"string ({member.TextEncoding}, {DescribeFraming(member)})", Preview(value));
                    return value;
                }

                case ScribeMemberKind.Bytes:
                {
                    var start = Cursor.Position;
                    var count = member.CountFromIndex >= 0 ? ScribeWire.ToCount(values[member.CountFromIndex], member.Name) : -1;
                    var value = ScribeWire.ReadBytes(Stream, member.Endian, member.Prefix, member.FixedLength, Options, count, member.Name);
                    Line(start, Cursor.Position, at, $"bytes ({DescribeFraming(member)})", Preview(value));
                    return value;
                }

                case ScribeMemberKind.Array:
                case ScribeMemberKind.List:
                {
                    if (depth + 1 > Options.MaxDepth)
                    {
                        throw new ScribeSerializationException(
                            $"Maximum deserialization depth {Options.MaxDepth} exceeded at '{at}'. The data is nested deeper than allowed.");
                    }

                    var countStart = Cursor.Position;
                    int count;
                    if (member.FixedLength > 0)
                    {
                        count = member.FixedLength;
                    }
                    else if (member.CountFromIndex >= 0)
                    {
                        count = ScribeWire.ToCount(values[member.CountFromIndex], member.Name);
                        ScribeWire.CheckLengthLimit(count, Options, member.Name);
                    }
                    else
                    {
                        count = ScribeWire.ReadCountPrefix(Stream, member.Prefix, member.Endian, Options, member.Name);
                    }

                    var kind = member.Kind == ScribeMemberKind.Array ? "array" : "list";
                    Line(countStart, Cursor.Position, at, $"{kind} of {DescribeElement(member)} [{count}]", null);
                    for (var n = 0; n < count; n++)
                    {
                        Element(member, at + "[" + n + "]", depth + 1);
                    }

                    return null;
                }

                default:
                {
                    Line(Cursor.Position, Cursor.Position, at, "nested " + (member.NestedPlan!.Type.FullName ?? member.NestedPlan.Type.Name), null);
                    Plan(member.NestedPlan, at, depth + 1);
                    return null;
                }
            }
        }

        internal void Element(ScribeMemberPlan member, string path, int depth)
        {
            if (member.ElementNestedPlan != null)
            {
                Line(Cursor.Position, Cursor.Position, path, "nested " + (member.ElementNestedPlan.Type.FullName ?? member.ElementNestedPlan.Type.Name), null);
                Plan(member.ElementNestedPlan, path, depth);
                return;
            }

            if (member.ElementType == typeof(string))
            {
                var start = Cursor.Position;
                var text = ScribeWire.ReadStringElement(Stream, member.Endian, member.Prefix, member.TextEncoding, Options, member.Name);
                Line(start, Cursor.Position, path, "string element", Preview(text));
                return;
            }

            var elementStart = Cursor.Position;
            var value = ScribeSerializer.ReadPrimitiveValue(Stream, member.ElementCodecType, member.ElementIsEnum, member.ElementType, member.Endian, member.Format);
            var format = member.Format != ScribeFormat.Default ? ", " + member.Format : string.Empty;
            var description = DescribeElement(member) + " (" + member.Endian + format + ")";
            Line(elementStart, Cursor.Position, path, description, Preview(value));
        }

        internal void Line(int start, int end, string path, string description, string? preview)
        {
            if (Capped)
            {
                return;
            }

            if (Lines >= MaxInspectLines)
            {
                Capped = true;
                Output.AppendLine("<... truncated: too many entries>");
                return;
            }

            Lines++;
            Output.Append(start.ToString("x4")).Append("..").Append(end.ToString("x4")).Append("  ").Append(path).Append(" : ").Append(description);
            if (preview is not null)
            {
                Output.Append(" = ").Append(preview);
            }

            var hex = HexSpan(start, end);
            if (hex.Length > 0)
            {
                Output.Append("  | ").Append(hex);
            }

            Output.AppendLine();
        }

        internal void Marker(string path, string note)
        {
            if (Capped)
            {
                return;
            }

            if (Lines >= MaxInspectLines)
            {
                Capped = true;
                Output.AppendLine("<... truncated: too many entries>");
                return;
            }

            Lines++;
            Output.Append("----..----  ").Append(path).Append(" : <").Append(note).AppendLine(">");
        }

        internal string HexSpan(int start, int end)
        {
            var from = Math.Min(start, Data.Length);
            var to = Math.Min(end, Data.Length);
            if (to <= from)
            {
                return string.Empty;
            }

            var slice = Data.Span.Slice(from, to - from);
            if (slice.Length > MaxInspectHexBytes)
            {
                return Convert.ToHexString(slice.Slice(0, MaxInspectHexBytes)).ToLowerInvariant() + "…";
            }

            return Convert.ToHexString(slice).ToLowerInvariant();
        }
    }

    private static string DescribePrimitive(ScribeMemberPlan member)
    {
        var codec = member.IsEnum
            ? "enum " + member.MemberType.Name + " as " + member.CodecType.Name
            : member.CodecType.Name;
        var format = member.Format != ScribeFormat.Default ? ", " + member.Format : string.Empty;
        return codec + " (" + member.Endian + format + ")";
    }

    private static string DescribeFraming(ScribeMemberPlan member)
    {
        if (member.FixedLength > 0)
        {
            return "fixed " + member.FixedLength;
        }

        if (member.CountFromName is not null)
        {
            return "count from " + member.CountFromName;
        }

        return "prefix " + member.Prefix;
    }

    private static string DescribeElement(ScribeMemberPlan member)
    {
        if (member.ElementNestedPlan != null)
        {
            return member.ElementNestedPlan.Type.FullName ?? member.ElementNestedPlan.Type.Name;
        }

        if (member.ElementType == typeof(string))
        {
            return "string";
        }

        return member.ElementIsEnum
            ? "enum " + member.ElementType.Name + " as " + member.ElementCodecType.Name
            : member.ElementCodecType.Name;
    }

    private static string Preview(object? value)
    {
        switch (value)
        {
            case null:
                return "null";
            case string text:
                return "\"" + TruncatePreview(text.Replace("\\", "\\\\").Replace("\"", "\\\"")) + "\"";
            case byte[] bytes:
                return "byte[" + bytes.Length + "] " + HexPreview(bytes);
            case IFormattable formattable:
                return TruncatePreview(formattable.ToString(null, CultureInfo.InvariantCulture) ?? "?");
            default:
                return TruncatePreview(value.ToString() ?? "?");
        }
    }

    private static string TruncatePreview(string text)
    {
        if (text.Length > MaxInspectPreviewChars)
        {
            return text.Substring(0, MaxInspectPreviewChars) + "…";
        }

        return text;
    }

    private static string HexPreview(byte[] bytes)
    {
        if (bytes.Length == 0)
        {
            return "<empty>";
        }

        var shown = bytes.Length > 8 ? bytes.AsSpan(0, 8) : bytes.AsSpan();
        var hex = Convert.ToHexString(shown).ToLowerInvariant();
        return bytes.Length > 8 ? hex + "…" : hex;
    }
}
