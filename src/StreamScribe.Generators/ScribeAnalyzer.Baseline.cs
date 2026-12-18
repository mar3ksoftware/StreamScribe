using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
namespace StreamScribe.Generators;

public sealed partial class ScribeAnalyzer : DiagnosticAnalyzer
{
    private static void AnalyzeMemberCore(SymbolAnalysisContext context)
    {
        var member = context.Symbol;
        if (ScribeModel.FindAttribute(member, ScribeModel.FieldName) is null)
        {
            return;
        }

        var container = member.ContainingType;
        if (container is null || ScribeModel.HasAttribute(container, ScribeModel.SerializableName))
        {
            return;
        }

        Report(context, FieldWithoutSerializable, AttrLocation(
            ScribeModel.FindAttribute(member, ScribeModel.FieldName)!, member),
            container.ToDisplayString() + "." + member.Name);
    }

    private static ITypeSymbol? CodecSymbol(Entry entry)
    {
        if (entry.Facts.IsEnum && entry.MemberType is INamedTypeSymbol enumType)
        {
            return enumType.EnumUnderlyingType;
        }

        if (entry.Facts.Kind == ScribeKind.Primitive)
        {
            return entry.MemberType;
        }

        return null;
    }

    private static bool IsIntegralFacts(Entry entry)
    {
        var codec = CodecSymbol(entry);
        return codec is not null && ScribeModel.IsIntegralCodec(codec);
    }

    private static string? NonPartialName(INamedTypeSymbol type)
    {
        if (!IsPartial(type))
        {
            return type.Name;
        }

        for (var current = type.ContainingType; current is not null; current = current.ContainingType)
        {
            if (!IsPartial(current))
            {
                return current.Name;
            }
        }

        return null;
    }

    private static bool IsPartial(INamedTypeSymbol type)
    {
        var found = false;
        foreach (var reference in type.DeclaringSyntaxReferences)
        {
            var syntax = reference.GetSyntax();
            if (syntax is TypeDeclarationSyntax declaration)
            {
                found = true;
                var partial = false;
                foreach (var modifier in declaration.Modifiers)
                {
                    if (modifier.IsKind(SyntaxKind.PartialKeyword))
                    {
                        partial = true;
                        break;
                    }
                }

                if (!partial)
                {
                    return false;
                }
            }
            else
            {
                return false;
            }
        }

        return found;
    }

    private sealed class BaselineTypeEntry
    {
        internal readonly Dictionary<string, int> Members = new(System.StringComparer.Ordinal);
        internal readonly List<(int Tag, string CaseName)> Cases = new();
    }

    private static void CheckBaseline(
        SymbolAnalysisContext context,
        INamedTypeSymbol type,
        List<Entry> entries,
        List<(int Tag, ITypeSymbol CaseType, AttributeData Attr)> unionCases)
    {
        // The runtime ScribeDebug.VerifyBaseline is the authority and reports
        // precise errors; the analyzer only flags drift early. Any problem
        // reading the baseline disables just this check — analyzers must
        // never break the build.
        var baseline = TryReadBaseline(context);
        if (baseline is null)
        {
            return;
        }

        var fullName = FullTypeName(type);
        if (fullName is null || !baseline.TryGetValue(fullName, out var baseEntry))
        {
            // Generic types have no stable baseline name; types missing from
            // the baseline are new protocol entry points, which are allowed.
            return;
        }

        var classAttr = ScribeModel.FindAttribute(type, ScribeModel.SerializableName);
        var location = classAttr is null
            ? (type.Locations.Length > 0 ? type.Locations[0] : Location.None)
            : AttrLocation(classAttr, type);

        var current = new Dictionary<string, (int Order, bool Optional)>(System.StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            current[entry.Symbol.Name] = (entry.Options.Order, entry.Options.Optional);
        }

        foreach (var baselineMember in baseEntry.Members)
        {
            var name = baselineMember.Key;
            var baseOrder = baselineMember.Value;
            if (!current.TryGetValue(name, out var member))
            {
                Report(context, BaselineDrift, location,
                    $"Member '{fullName}.{name}' was removed (baseline order {baseOrder}). Removing members breaks the wire format.");
            }
            else if (member.Order != baseOrder)
            {
                Report(context, BaselineDrift, location,
                    $"Member '{fullName}.{name}' moved from order {baseOrder} to {member.Order}. Renumbering breaks the wire format.");
            }
        }

        foreach (var entry in entries)
        {
            if (!baseEntry.Members.ContainsKey(entry.Symbol.Name) && !entry.Options.Optional)
            {
                Report(context, BaselineDrift, location,
                    $"Member '{fullName}.{entry.Symbol.Name}' (order {entry.Options.Order}) is new and required. Only optional members may be added without breaking the wire format.");
            }
        }

        if (unionCases.Count > 0 || baseEntry.Cases.Count > 0)
        {
            var currentCases = new Dictionary<int, string>();
            foreach (var (tag, caseType, _) in unionCases)
            {
                var caseName = caseType is INamedTypeSymbol named ? FullTypeName(named) : null;
                if (caseName is null)
                {
                    // Unresolvable or generic case: other rules already fired.
                    return;
                }

                currentCases[tag] = caseName;
            }

            if (!BaselineCasesEqual(baseEntry.Cases, currentCases))
            {
                Report(context, BaselineDrift, location,
                    $"Union '{fullName}' changed case set (baseline [{FormatBaselineCases(baseEntry.Cases)}], now [{FormatBaselineCases(currentCases)}]). Case changes break the wire format.");
            }
        }
    }

    private static Dictionary<string, BaselineTypeEntry>? TryReadBaseline(SymbolAnalysisContext context)
    {
        try
        {
            foreach (var file in context.Options.AdditionalFiles)
            {
                string? text;
                try
                {
                    if (!string.Equals(System.IO.Path.GetFileName(file.Path), "ScribeBaseline.txt", System.StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    text = file.GetText(context.CancellationToken)?.ToString();
                }
                catch
                {
                    continue;
                }

                if (text is null || text.Length == 0)
                {
                    continue;
                }

                // A malformed baseline disables the check; the runtime
                // VerifyBaseline reports the precise error instead.
                return ParseBaselineText(text);
            }
        }
        catch
        {
            // Fall through to "no baseline".
        }

        return null;
    }

    private static Dictionary<string, BaselineTypeEntry>? ParseBaselineText(string text)
    {
        var result = new Dictionary<string, BaselineTypeEntry>(System.StringComparer.Ordinal);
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
                return null;
            }

            var left = line.Substring(0, colon).Trim();
            var right = line.Substring(colon + 1).Trim();
            var hash = left.IndexOf('#');
            if (hash >= 0)
            {
                if (!int.TryParse(left.Substring(hash + 1), out var tag) || right.Length == 0)
                {
                    return null;
                }

                var unionName = left.Substring(0, hash);
                if (!result.TryGetValue(unionName, out var unionEntry))
                {
                    unionEntry = new BaselineTypeEntry();
                    result[unionName] = unionEntry;
                }

                unionEntry.Cases.Add((tag, right));
            }
            else
            {
                var dot = left.LastIndexOf('.');
                if (dot < 0 || !int.TryParse(right, out var order))
                {
                    return null;
                }

                var memberName = left.Substring(dot + 1);
                var memberType = left.Substring(0, dot);
                if (!result.TryGetValue(memberType, out var memberEntry))
                {
                    memberEntry = new BaselineTypeEntry();
                    result[memberType] = memberEntry;
                }

                memberEntry.Members[memberName] = order;
            }
        }

        return result;
    }

    private static bool BaselineCasesEqual(
        List<(int Tag, string CaseName)> baseline,
        Dictionary<int, string> current)
    {
        if (baseline.Count != current.Count)
        {
            return false;
        }

        foreach (var (tag, name) in baseline)
        {
            if (!current.TryGetValue(tag, out var other) || other != name)
            {
                return false;
            }
        }

        return true;
    }

    private static string FormatBaselineCases(System.Collections.Generic.IEnumerable<(int Tag, string CaseName)> cases)
    {
        var parts = new List<string>();
        foreach (var (tag, name) in cases)
        {
            parts.Add(tag + ":" + name);
        }

        parts.Sort(System.StringComparer.Ordinal);
        return string.Join(", ", parts);
    }

    private static string FormatBaselineCases(Dictionary<int, string> cases)
    {
        var parts = new List<string>();
        foreach (var entry in cases)
        {
            parts.Add(entry.Key + ":" + entry.Value);
        }

        parts.Sort(System.StringComparer.Ordinal);
        return string.Join(", ", parts);
    }

    private static string? FullTypeName(INamedTypeSymbol type)
    {
        // Mirrors Type.FullName for non-generic types: namespace plus
        // '+'-separated nesting chain. Generic types have no stable
        // baseline spelling, so the check skips them.
        if (type.IsGenericType)
        {
            return null;
        }

        var chain = new Stack<string>();
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (current.IsGenericType)
            {
                return null;
            }

            var name = current.Name;
            var tick = name.IndexOf('`');
            chain.Push(tick >= 0 ? name.Substring(0, tick) : name);
        }

        var ns = type.ContainingNamespace;
        var prefix = ns is null || ns.IsGlobalNamespace ? "" : ns.ToDisplayString() + ".";
        return prefix + string.Join("+", chain);
    }

    private static Location AttrLocation(AttributeData attr, ISymbol fallback)
    {
        try
        {
            var syntax = attr.ApplicationSyntaxReference?.GetSyntax();
            if (syntax is not null)
            {
                return syntax.GetLocation();
            }
        }
        catch
        {
            // Fall through to the symbol location.
        }

        if (fallback.Locations.Length > 0)
        {
            return fallback.Locations[0];
        }

        return Location.None;
    }

    private static void Report(
        SymbolAnalysisContext context,
        DiagnosticDescriptor descriptor,
        Location location,
        params string[] messageArgs)
    {
        context.ReportDiagnostic(Diagnostic.Create(descriptor, location, messageArgs));
    }
}
