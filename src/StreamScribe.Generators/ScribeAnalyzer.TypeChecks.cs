using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
namespace StreamScribe.Generators;

public sealed partial class ScribeAnalyzer : DiagnosticAnalyzer
{
    private static void AnalyzeTypeCore(SymbolAnalysisContext context)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        var classAttr = ScribeModel.FindAttribute(type, ScribeModel.SerializableName);
        if (classAttr is null)
        {
            return;
        }

        var classLocation = AttrLocation(classAttr, type);
        if (type.TypeKind != TypeKind.Class && type.TypeKind != TypeKind.Struct)
        {
            Report(context, UnsupportedModel, classLocation,
                $"Type '{type.ToDisplayString()}' is not a class or struct and cannot be serialized.");
            return;
        }

        var unionCases = ScribeModel.ReadUnionCases(type);
        if (unionCases.Count > 0)
        {
            CheckUnionRoot(context, type, unionCases);
            CheckBaseline(context, type, new List<Entry>(), unionCases);
            return;
        }

        if (type.IsAbstract)
        {
            Report(context, UnsupportedModel, classLocation,
                $"Type '{type.ToDisplayString()}' is abstract and cannot be serialized.");
            return;
        }

        var entries = CollectEntries(type);
        if (entries.Count == 0)
        {
            Report(context, UnsupportedModel, classLocation,
                $"Type '{type.ToDisplayString()}' has no members marked with [ScribeField].");
            return;
        }

        var hasErrors = false;
        foreach (var entry in entries)
        {
            hasErrors |= CheckMemberShape(context, entry);
        }

        foreach (var entry in entries)
        {
            if (entry.Options.Order < 0)
            {
                Report(context, UnsupportedModel, AttrLocation(entry.Attr, entry.Symbol),
                    $"Member '{type.ToDisplayString()}.{entry.Symbol.Name}' has no Order. Set [ScribeField(Order)] to a value >= 0.");
                hasErrors = true;
            }
        }

        CheckDuplicates(context, type, entries);
        CheckOptionalTrailing(context, type, entries);
        CheckCountSources(context, type, entries);
        CheckConditionalMembers(context, type, entries);

        foreach (var entry in entries)
        {
            if (entry.MemberType is IErrorTypeSymbol)
            {
                continue;
            }

            if (entry.Options.IsBitField)
            {
                CheckBitMember(context, type, entry);
            }
            else
            {
                CheckMemberOptions(context, type, entry);
            }
        }

        CheckNestedAttributes(context, type, entries);
        CheckGenerationFallback(context, type, entries);
        CheckBaseline(context, type, entries, new List<(int Tag, ITypeSymbol CaseType, AttributeData Attr)>());

        _ = hasErrors;
    }

    private static System.Collections.Generic.List<Entry> CollectEntries(INamedTypeSymbol type)
    {
        var entries = new System.Collections.Generic.List<Entry>();
        for (var level = type; level is not null && level.SpecialType != SpecialType.System_Object; level = level.BaseType)
        {
            foreach (var m in level.GetMembers())
            {
                if (!SymbolEqualityComparer.Default.Equals(m.ContainingType, level))
                {
                    continue;
                }

                ITypeSymbol? memberType = null;
                if (m is IFieldSymbol field)
                {
                    memberType = field.Type;
                }
                else if (m is IPropertySymbol property)
                {
                    memberType = property.Type;
                }
                else
                {
                    continue;
                }

                var attr = ScribeModel.FindAttribute(m, ScribeModel.FieldName);
                if (attr is null)
                {
                    continue;
                }

                var converterAttr = ScribeModel.FindAttribute(m, ScribeModel.ConverterName);
                entries.Add(new Entry
                {
                    Symbol = m,
                    Attr = attr,
                    Options = ScribeModel.ReadFieldOptions(attr),
                    ConverterDisplay = converterAttr is null ? null : ScribeModel.ConverterTypeDisplay(converterAttr),
                    ConverterName = converterAttr is null ? null : ScribeModel.ConverterNameDisplay(converterAttr),
                    MemberType = memberType,
                    Facts = ScribeModel.Classify(memberType),
                    DeclaredHere = SymbolEqualityComparer.Default.Equals(level, type),
                });
            }
        }

        return entries;
    }

    private static bool CheckMemberShape(SymbolAnalysisContext context, Entry entry)
    {
        var label = entry.Symbol.ContainingType.ToDisplayString() + "." + entry.Symbol.Name;
        var location = AttrLocation(entry.Attr, entry.Symbol);

        if (ScribeModel.HasAttribute(entry.Symbol, ScribeModel.IgnoreName))
        {
            Report(context, FieldAndIgnore, location, label);
            return true;
        }

        if (entry.Symbol.IsStatic)
        {
            Report(context, InvalidMember, location,
                $"Member '{label}' is static and cannot be serialized. Remove [ScribeField].");
            return true;
        }

        if (entry.Symbol is IFieldSymbol { IsRequired: true } or IPropertySymbol { IsRequired: true })
        {
            Report(context, InvalidMember, location,
                $"Member '{label}' is required, which the serializers do not support. Remove 'required' or [ScribeField].");
            return true;
        }

        if (entry.Symbol is IFieldSymbol field)
        {
            if (field.IsReadOnly)
            {
                Report(context, InvalidMember, location,
                    $"Member '{label}' is readonly and cannot be deserialized. Make it writable.");
                return true;
            }

            return false;
        }

        if (entry.Symbol is IPropertySymbol property)
        {
            if (property.IsIndexer)
            {
                Report(context, InvalidMember, location,
                    $"Member '{label}' is an indexer and cannot be serialized. Remove [ScribeField].");
                return true;
            }

            if (property.GetMethod is null)
            {
                Report(context, InvalidMember, location,
                    $"Member '{label}' has no getter and cannot be serialized.");
                return true;
            }

            if (property.SetMethod is null)
            {
                Report(context, InvalidMember, location,
                    $"Member '{label}' has no setter and cannot be deserialized. Add a setter (it may be private).");
                return true;
            }

            if (property.SetMethod.IsInitOnly)
            {
                Report(context, InvalidMember, location,
                    $"Member '{label}' is init-only and cannot be deserialized. Use a settable property.");
                return true;
            }

            return false;
        }

        return false;
    }

    private static void CheckDuplicates(
        SymbolAnalysisContext context,
        INamedTypeSymbol type,
        System.Collections.Generic.List<Entry> entries)
    {
        var byOrder = new System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<Entry>>();
        foreach (var entry in entries)
        {
            if (entry.Options.Order < 0)
            {
                continue;
            }

            if (!byOrder.ContainsKey(entry.Options.Order))
            {
                byOrder[entry.Options.Order] = new System.Collections.Generic.List<Entry>();
            }

            byOrder[entry.Options.Order].Add(entry);
        }

        var duplicates = new System.Collections.Generic.List<int>();
        foreach (var pair in byOrder)
        {
            var group = pair.Value;
            if (group.Count <= 1)
            {
                continue;
            }

            var bits = 0;
            foreach (var entry in group)
            {
                if (entry.Options.IsBitField)
                {
                    bits++;
                }
            }

            if (bits != 0 && bits != group.Count)
            {
                var first = group[0];
                Report(context, MixedBitGroup, AttrLocation(first.Attr, first.Symbol),
                    pair.Key.ToString(), type.ToDisplayString());
                continue;
            }

            if (bits == 0)
            {
                duplicates.Add(pair.Key);
                foreach (var entry in group)
                {
                    Report(context, DuplicateOrder, AttrLocation(entry.Attr, entry.Symbol),
                        type.ToDisplayString(), pair.Key.ToString());
                }
            }
        }

        _ = duplicates;
    }

    private static void CheckOptionalTrailing(
        SymbolAnalysisContext context,
        INamedTypeSymbol type,
        System.Collections.Generic.List<Entry> entries)
    {
        var ordered = new System.Collections.Generic.List<Entry>(entries);
        ordered.Sort(static (a, b) => a.Options.Order.CompareTo(b.Options.Order));

        var seenOptional = false;
        string previousOptional = string.Empty;
        foreach (var entry in ordered)
        {
            if (entry.Options.Optional)
            {
                // Optional bit fields are reported by CheckBitMember; here they
                // still count as optional for trailing-order purposes.
                seenOptional = true;
                previousOptional = entry.Symbol.Name;
            }
            else if (seenOptional)
            {
                Report(context, OptionalNotTrailing, AttrLocation(entry.Attr, entry.Symbol),
                    type.ToDisplayString() + "." + entry.Symbol.Name, previousOptional);
            }
        }
    }
}
