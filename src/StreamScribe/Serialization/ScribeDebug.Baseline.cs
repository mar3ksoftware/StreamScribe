using System.Globalization;
using System.Text;
using StreamScribe.Stream;
using StreamScribe.Stream.Generic;
namespace StreamScribe.Serialization;

public static partial class ScribeDebug
{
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
}
