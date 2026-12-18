using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
namespace StreamScribe.Generators;

public sealed partial class ScribeAnalyzer : DiagnosticAnalyzer
{
    private static void CheckCountSources(
        SymbolAnalysisContext context,
        INamedTypeSymbol type,
        System.Collections.Generic.List<Entry> entries)
    {
        var byName = new System.Collections.Generic.Dictionary<string, Entry>(System.StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            byName[entry.Symbol.Name] = entry;
        }

        foreach (var entry in entries)
        {
            if (entry.Options.CountFrom is null)
            {
                continue;
            }

            var label = type.ToDisplayString() + "." + entry.Symbol.Name;
            var location = AttrLocation(entry.Attr, entry.Symbol);
            Entry? source;
            if (!byName.TryGetValue(entry.Options.CountFrom!, out source) || source is null)
            {
                Report(context, BadCountFrom, location,
                    $"Member '{label}' names unknown count source '{entry.Options.CountFrom}'.");
                continue;
            }

            if (source.Options.Order >= entry.Options.Order)
            {
                Report(context, BadCountFrom, location,
                    $"Member '{label}' count source '{source.Symbol.Name}' must come earlier (lower Order).");
                continue;
            }

            if (source.Facts.Kind != ScribeKind.Primitive || !IsIntegralFacts(source))
            {
                Report(context, BadCountFrom, location,
                    $"Member '{label}' count source '{source.Symbol.Name}' must be an integral member (byte/sbyte/short/ushort/int/uint/long/ulong or enum).");
            }
        }
    }

    private static void CheckUnionRoot(
        SymbolAnalysisContext context,
        INamedTypeSymbol type,
        System.Collections.Generic.List<(int Tag, ITypeSymbol CaseType, AttributeData Attr)> unionCases)
    {
        var label = type.ToDisplayString();
        var classLocation = AttrLocation(
            ScribeModel.FindAttribute(type, ScribeModel.SerializableName)!, type);

        if (type.TypeKind != TypeKind.Class || type.IsStatic)
        {
            Report(context, InvalidUnionCase, classLocation,
                $"Union root '{label}' must be a class. Unions are nominal hierarchies, not structs or interfaces");
            return;
        }

        if (!type.IsAbstract)
        {
            Report(context, InvalidUnionCase, classLocation,
                $"Union root '{label}' must be abstract. Concrete data lives on the case types");
        }

        if (type.IsGenericType)
        {
            Report(context, InvalidUnionCase, classLocation,
                $"Union root '{label}' must not be generic");
        }

        foreach (var m in type.GetMembers())
        {
            if (!SymbolEqualityComparer.Default.Equals(m.ContainingType, type))
            {
                continue;
            }

            if ((m is IFieldSymbol || m is IPropertySymbol) &&
                ScribeModel.HasAttribute(m, ScribeModel.FieldName))
            {
                Report(context, UnionRootMembers, AttrLocation(
                    ScribeModel.FindAttribute(m, ScribeModel.FieldName)!, m), label);
            }
        }

        var seen = new System.Collections.Generic.HashSet<int>();
        foreach (var (tag, caseType, attr) in unionCases)
        {
            var location = AttrLocation(attr, type);
            if (tag < 0)
            {
                Report(context, InvalidUnionCase, location,
                    $"Union root '{label}' has a negative union tag {tag}. Tags must be >= 0");
                continue;
            }

            if (!seen.Add(tag))
            {
                Report(context, InvalidUnionCase, location,
                    $"Union root '{label}' has duplicate union tag {tag}. Tags must be unique within one union");
            }

            if (caseType is IErrorTypeSymbol)
            {
                continue;
            }

            if (caseType is not INamedTypeSymbol named ||
                named.TypeKind != TypeKind.Class ||
                named.IsAbstract ||
                named.IsStatic ||
                named.IsGenericType)
            {
                Report(context, InvalidUnionCase, location,
                    $"Union case '{caseType.ToDisplayString()}' must be a concrete, non-generic class");
                continue;
            }

            if (ScribeModel.FindAttribute(named, ScribeModel.SerializableName) is null)
            {
                Report(context, InvalidUnionCase, location,
                    $"Union case '{caseType.ToDisplayString()}' is not marked with [ScribeSerializable]");
            }

            if (ScribeModel.ReadUnionCases(named).Count > 0)
            {
                Report(context, InvalidUnionCase, location,
                    $"Union case '{caseType.ToDisplayString()}' is itself a union. Nested unions are not supported");
            }

            var assignable = false;
            for (var b = named.BaseType; b is not null; b = b.BaseType)
            {
                if (SymbolEqualityComparer.Default.Equals(b, type))
                {
                    assignable = true;
                    break;
                }
            }

            if (!assignable)
            {
                Report(context, InvalidUnionCase, location,
                    $"Union case '{caseType.ToDisplayString()}' must derive from union root '{label}'");
            }
        }
    }

    private static void CheckConditionalMembers(
        SymbolAnalysisContext context,
        INamedTypeSymbol type,
        System.Collections.Generic.List<Entry> entries)
    {
        var byName = new System.Collections.Generic.Dictionary<string, Entry>(System.StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            byName[entry.Symbol.Name] = entry;
        }

        foreach (var entry in entries)
        {
            if (entry.Options.When is null)
            {
                continue;
            }

            var label = type.ToDisplayString() + "." + entry.Symbol.Name;
            var location = AttrLocation(entry.Attr, entry.Symbol);
            var parsed = ScribeModel.ParseWhenSyntax(entry.Options.When);
            if (parsed is null)
            {
                Report(context, BadCondition, location,
                    $"Member '{label}' has malformed condition '{entry.Options.When}'. Use 'Member', 'Member == literal' or 'Member != literal'.");
                continue;
            }

            Entry? source;
            if (!byName.TryGetValue(parsed.Name, out source) || source is null ||
                SymbolEqualityComparer.Default.Equals(source.Symbol, entry.Symbol))
            {
                Report(context, BadCondition, location,
                    $"Member '{label}' names unknown condition member '{parsed.Name}'. Conditions reference an earlier bool, enum or integral member.");
                continue;
            }

            if (source.Options.Order >= entry.Options.Order)
            {
                Report(context, BadCondition, location,
                    $"Member '{label}' condition member '{source.Symbol.Name}' must come earlier (lower Order).");
                continue;
            }

            var isBool = source.MemberType.SpecialType == SpecialType.System_Boolean;
            var isEnum = source.MemberType.TypeKind == TypeKind.Enum;
            var isIntegral = !isEnum && ScribeModel.IsIntegralCodec(source.MemberType);
            if (!isBool && !isEnum && !isIntegral)
            {
                Report(context, BadCondition, location,
                    $"Member '{label}' condition member '{source.Symbol.Name}' must be a bool, enum or integral member.");
                continue;
            }

            if (isBool)
            {
                if (parsed.Op != 0 && (parsed.Literal is null || !bool.TryParse(parsed.Literal, out _)))
                {
                    Report(context, BadCondition, location,
                        $"Member '{label}' condition literal '{parsed.Literal}' is not a bool literal for member '{source.Symbol.Name}'.");
                    continue;
                }
            }
            else
            {
                var lit = parsed.Literal ?? "0";
                var literalOk = (isEnum && HasEnumMember(source.MemberType, lit)) ||
                                ScribeModel.TryParseWhenInteger(lit, out _);
                if (!literalOk)
                {
                    Report(context, BadCondition, location,
                        $"Member '{label}' condition literal '{lit}' is not valid for member '{source.Symbol.Name}'.");
                    continue;
                }
            }

            if (source.Options.Optional)
            {
                Report(context, BadCondition, location,
                    $"Member '{label}' condition member '{source.Symbol.Name}' must always be present (it cannot be Optional).");
            }

            if (entry.Options.IsBitField)
            {
                Report(context, BadCondition, location,
                    $"Member '{label}' is a conditional bit field, which is not supported. Conditions apply to whole members.");
            }

            if (entry.Options.Optional)
            {
                Report(context, BadCondition, location,
                    $"Member '{label}' combines When with Optional. Use one presence mechanism.");
            }

            foreach (var other in entries)
            {
                if (other.Options.CountFrom == entry.Symbol.Name)
                {
                    Report(context, BadCondition, location,
                        $"Member '{label}' is conditional, so it cannot serve as a CountFrom source for '{type.ToDisplayString()}.{other.Symbol.Name}'.");
                }
            }

            if (entry.Options.CountFrom is not null &&
                byName.TryGetValue(entry.Options.CountFrom!, out var countSource) && countSource is not null &&
                countSource.Options.When is not null)
            {
                Report(context, BadCondition, location,
                    $"Member '{label}' count source '{countSource.Symbol.Name}' is conditional and may be absent. Count sources must be unconditional.");
            }
        }
    }

    private static bool HasEnumMember(ITypeSymbol enumType, string name)
    {
        if (enumType is not INamedTypeSymbol named)
        {
            return false;
        }

        foreach (var m in named.GetMembers())
        {
            if (m is IFieldSymbol { IsStatic: true } field &&
                string.Equals(field.Name, name, System.StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
