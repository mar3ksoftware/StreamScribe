// Roslyn analyzer for StreamScribe attribute-driven serialization.
// Reports model problems (duplicate orders, bad bit fields, unsupported types,
// ...) as compile-time diagnostics instead of runtime ScribeSerializationExceptions.
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace StreamScribe.Generators;

/// <summary>
/// Compile-time validation for <c>[ScribeSerializable]</c> models and
/// <c>[ScribeField]</c> members.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ScribeAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor DuplicateOrder = new DiagnosticDescriptor(
        "SS1001",
        "Duplicate Order",
        "Type '{0}' has duplicate [ScribeField] Order value(s): {1}",
        "StreamScribe.Serialization",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MixedBitGroup = new DiagnosticDescriptor(
        "SS1002",
        "Mixed bit group",
        "Order {0} in '{1}' mixes bit fields with whole members. Keep only bit fields at one Order value.",
        "StreamScribe.Serialization",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor FieldAndIgnore = new DiagnosticDescriptor(
        "SS1003",
        "Field and Ignore combined",
        "Member '{0}' has both [ScribeField] and [ScribeIgnore]. Remove one.",
        "StreamScribe.Serialization",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor OptionalNotTrailing = new DiagnosticDescriptor(
        "SS1004",
        "Optional member is not trailing",
        "Member '{0}' is required but follows optional member '{1}'. Optional members must be trailing.",
        "StreamScribe.Serialization",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor NestedMissingAttribute = new DiagnosticDescriptor(
        "SS1005",
        "Nested type is missing [ScribeSerializable]",
        "Member '{0}' has type '{1}', which is not marked with [ScribeSerializable]",
        "StreamScribe.Serialization",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor UnsupportedModel = new DiagnosticDescriptor(
        "SS1006",
        "Unsupported serialization model",
        "{0}",
        "StreamScribe.Serialization",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor BadCountFrom = new DiagnosticDescriptor(
        "SS1007",
        "Invalid CountFrom",
        "{0}",
        "StreamScribe.Serialization",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor BadBitField = new DiagnosticDescriptor(
        "SS1008",
        "Invalid bit field",
        "{0}",
        "StreamScribe.Serialization",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor FieldWithoutSerializable = new DiagnosticDescriptor(
        "SS1009",
        "Field without [ScribeSerializable]",
        "Member '{0}' is marked with [ScribeField] but its containing type is not marked with [ScribeSerializable]",
        "StreamScribe.Serialization",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor MakePartial = new DiagnosticDescriptor(
        "SS1010",
        "Type cannot use source generation",
        "Type '{0}' {1}; it falls back to the reflection serializer. Make the type (and any containing types) partial to enable the source-generated fast path.",
        "StreamScribe.Serialization",
        DiagnosticSeverity.Info,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor BaseMembersFallback = new DiagnosticDescriptor(
        "SS1011",
        "Base members fall back to reflection",
        "Type '{0}' inherits [ScribeField] members from a base type, so it uses the reflection serializer",
        "StreamScribe.Serialization",
        DiagnosticSeverity.Info,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor InvalidMember = new DiagnosticDescriptor(
        "SS1012",
        "Invalid serializable member",
        "{0}",
        "StreamScribe.Serialization",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor BadCondition = new DiagnosticDescriptor(
        "SS1013",
        "Invalid condition",
        "{0}",
        "StreamScribe.Serialization",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// <summary>
    /// Gets the supported diagnostics.
    /// </summary>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(
        DuplicateOrder,
        MixedBitGroup,
        FieldAndIgnore,
        OptionalNotTrailing,
        NestedMissingAttribute,
        UnsupportedModel,
        BadCountFrom,
        BadBitField,
        FieldWithoutSerializable,
        MakePartial,
        BaseMembersFallback,
        InvalidMember,
        BadCondition);

    /// <summary>
    /// Registers the symbol actions.
    /// </summary>
    /// <param name="context">The analysis context.</param>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(AnalyzeType, SymbolKind.NamedType);
        context.RegisterSymbolAction(AnalyzeMember, SymbolKind.Field, SymbolKind.Property);
    }

    private static void AnalyzeType(SymbolAnalysisContext context)
    {
        try
        {
            AnalyzeTypeCore(context);
        }
        catch
        {
            // Analyzers must never break the build; runtime validation remains.
        }
    }

    private static void AnalyzeMember(SymbolAnalysisContext context)
    {
        try
        {
            AnalyzeMemberCore(context);
        }
        catch
        {
            // Analyzers must never break the build; runtime validation remains.
        }
    }

    private sealed class Entry
    {
        internal ISymbol Symbol = null!;
        internal AttributeData Attr = null!;
        internal FieldOptions Options = new FieldOptions();
        internal string? ConverterDisplay;
        internal ITypeSymbol MemberType = null!;
        internal TypeFacts Facts = new TypeFacts();
        internal bool DeclaredHere;
    }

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
                    ConverterDisplay = converterAttr is null ? null : (ScribeModel.ConverterTypeDisplay(converterAttr) ?? string.Empty),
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
            Entry? source;
            if (!byName.TryGetValue(entry.Options.When!, out source) || source is null ||
                SymbolEqualityComparer.Default.Equals(source.Symbol, entry.Symbol))
            {
                Report(context, BadCondition, location,
                    $"Member '{label}' names unknown condition member '{entry.Options.When}'. Conditions reference an earlier bool member.");
                continue;
            }

            if (source.Options.Order >= entry.Options.Order)
            {
                Report(context, BadCondition, location,
                    $"Member '{label}' condition member '{source.Symbol.Name}' must come earlier (lower Order).");
                continue;
            }

            if (source.MemberType.SpecialType != SpecialType.System_Boolean)
            {
                Report(context, BadCondition, location,
                    $"Member '{label}' condition member '{source.Symbol.Name}' must be a bool member.");
                continue;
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

    private static void CheckBitMember(SymbolAnalysisContext context, INamedTypeSymbol type, Entry entry)
    {
        var label = type.ToDisplayString() + "." + entry.Symbol.Name;
        var location = AttrLocation(entry.Attr, entry.Symbol);
        var o = entry.Options;

        if (o.BitWidth < 1)
        {
            Report(context, BadBitField, location,
                $"Member '{label}' sets BitOffset without BitWidth. Bit fields need BitWidth >= 1.");
            return;
        }

        if (o.BitOffset < 0)
        {
            Report(context, BadBitField, location,
                $"Member '{label}' has BitOffset < 0. Offsets count from the least significant bit (0).");
            return;
        }

        if (o.Format != 0 || o.Prefix != 0 || o.FixedLength != 0 || o.CountFrom is not null ||
            o.PadAfter != 0 || o.Optional || o.Encoding != 0 || entry.ConverterDisplay is not null)
        {
            Report(context, BadBitField, location,
                $"Member '{label}' is a bit field, which takes no Format/LengthPrefix/FixedLength/CountFrom/PadAfter/Optional/TextEncoding/Converter options.");
            return;
        }

        if (entry.MemberType.SpecialType == SpecialType.System_Char)
        {
            Report(context, BadBitField, location,
                $"Member '{label}' is a char, which cannot be a bit field. Use an integral type, bool, or enum.");
            return;
        }

        if (entry.MemberType.SpecialType == SpecialType.System_Boolean)
        {
            if (o.BitWidth != 1)
            {
                Report(context, BadBitField, location,
                    $"Member '{label}' is a bool bit field, which must be exactly 1 bit wide.");
            }

            return;
        }

        var codec = CodecSymbol(entry);
        if (codec is null || !ScribeModel.IsIntegralCodec(codec))
        {
            Report(context, BadBitField, location,
                $"Member '{label}' has type '{entry.MemberType.ToDisplayString()}', which cannot be a bit field. Bit fields support byte/sbyte/short/ushort/int/uint/long/ulong, bool, and enums.");
            return;
        }

        if (o.BitWidth > ScribeModel.CodecCapacity(codec))
        {
            Report(context, BadBitField, location,
                $"Member '{label}' is {o.BitWidth} bits wide but '{entry.MemberType.Name}' holds at most {ScribeModel.CodecCapacity(codec)} bits.");
        }
        else if (o.BitOffset + o.BitWidth > 64)
        {
            Report(context, BadBitField, location,
                $"Member '{label}' reaches bit {o.BitOffset + o.BitWidth}, but one bit group holds at most 64 bits.");
        }
    }

    private static void CheckMemberOptions(SymbolAnalysisContext context, INamedTypeSymbol type, Entry entry)
    {
        var label = type.ToDisplayString() + "." + entry.Symbol.Name;
        var location = AttrLocation(entry.Attr, entry.Symbol);
        var o = entry.Options;

        if (entry.ConverterDisplay is not null)
        {
            if (o.Format != 0 || o.Prefix != 0 || o.FixedLength != 0 || o.CountFrom is not null || o.Encoding != 0)
            {
                Report(context, UnsupportedModel, location,
                    $"Member '{label}' uses a custom converter, which owns the member's bytes. Format/LengthPrefix/FixedLength/CountFrom/TextEncoding are not valid here.");
            }

            if (entry.ConverterDisplay.Length == 0)
            {
                Report(context, UnsupportedModel, location,
                    $"Member '{label}' names an invalid converter type.");
            }

            return;
        }

        switch (entry.Facts.Kind)
        {
            case ScribeKind.Primitive:
                if (o.CountFrom is not null || o.Prefix != 0 || o.FixedLength != 0 || o.Encoding != 0)
                {
                    Report(context, UnsupportedModel, location,
                        $"Member '{label}' is fixed-size, so CountFrom/LengthPrefix/FixedLength/TextEncoding are not valid.");
                    return;
                }

                var codec = CodecSymbol(entry);
                if (codec is null || !ScribeModel.IsValidFormat(o.Format, codec))
                {
                    Report(context, UnsupportedModel, location,
                        $"Member '{label}' uses Format value {o.Format}, which is not valid for '{entry.MemberType.ToDisplayString()}'.");
                }

                break;
            case ScribeKind.String:
                if (o.Format != 0)
                {
                    Report(context, UnsupportedModel, location,
                        $"Member '{label}' is variable-size, so Format is not valid.");
                }

                CheckVariableFraming(context, type, entry);
                break;
            case ScribeKind.Bytes:
                if (o.Format != 0 || o.Encoding != 0)
                {
                    Report(context, UnsupportedModel, location,
                        $"Member '{label}' is variable-size, so Format/TextEncoding are not valid.");
                }

                CheckVariableFraming(context, type, entry);
                break;
            case ScribeKind.Array:
            case ScribeKind.List:
                CheckCollection(context, type, entry);
                break;
            case ScribeKind.Nested:
                if (o.Format != 0 || o.Prefix != 0 || o.FixedLength != 0 || o.CountFrom is not null || o.Encoding != 0)
                {
                    Report(context, UnsupportedModel, location,
                        $"Member '{label}' is a nested [ScribeSerializable] type, which takes no Format/LengthPrefix/FixedLength/CountFrom/TextEncoding options.");
                }

                break;
            default:
                if (entry.MemberType.TypeKind == TypeKind.Class || entry.MemberType.TypeKind == TypeKind.Struct)
                {
                    Report(context, NestedMissingAttribute, location, label, entry.MemberType.ToDisplayString());
                }
                else
                {
                    Report(context, UnsupportedModel, location,
                        $"Member '{label}' has unsupported type '{entry.MemberType.ToDisplayString()}'.");
                }

                break;
        }
    }

    private static void CheckVariableFraming(SymbolAnalysisContext context, INamedTypeSymbol type, Entry entry)
    {
        var label = type.ToDisplayString() + "." + entry.Symbol.Name;
        var location = AttrLocation(entry.Attr, entry.Symbol);
        var o = entry.Options;

        if (o.FixedLength > 0)
        {
            if ((o.Prefix != 0 && o.Prefix != 1) || o.CountFrom is not null)
            {
                Report(context, UnsupportedModel, location,
                    $"Member '{label}' has both FixedLength and a length prefix or CountFrom. Fixed-size members carry no prefix.");
            }

            return;
        }

        if (o.CountFrom is not null)
        {
            if (o.Prefix != 0 && o.Prefix != 1)
            {
                Report(context, UnsupportedModel, location,
                    $"Member '{label}' combines CountFrom with a length prefix. No prefix is written when the count comes from '{o.CountFrom}'.");
            }
        }
    }

    private static void CheckCollection(SymbolAnalysisContext context, INamedTypeSymbol type, Entry entry)
    {
        var label = type.ToDisplayString() + "." + entry.Symbol.Name;
        var location = AttrLocation(entry.Attr, entry.Symbol);
        var o = entry.Options;
        var element = entry.Facts.Element;

        if (o.Encoding != 0)
        {
            Report(context, UnsupportedModel, location,
                $"Member '{label}' sets TextEncoding, which is only valid for string members (and string collection elements).");
        }

        if (element is null)
        {
            Report(context, UnsupportedModel, location,
                $"Member '{label}' has unsupported collection elements. Supported elements: primitives, enums, string, and nested [ScribeSerializable] types.");
            return;
        }

        if (element.Kind == ScribeKind.String || element.Kind == ScribeKind.Nested)
        {
            if (o.Format != 0)
            {
                Report(context, UnsupportedModel, location,
                    $"Member '{label}' has collection elements of type '{element.SelfDisplay}', so Format is not valid.");
            }
        }

        if (o.FixedLength > 0)
        {
            if (element.Kind == ScribeKind.String && o.Prefix == 1)
            {
                Report(context, UnsupportedModel, location,
                    $"Member '{label}' has string elements, which need a LengthPrefix even with a fixed count.");
            }

            if (o.CountFrom is not null)
            {
                Report(context, UnsupportedModel, location,
                    $"Member '{label}' combines CountFrom with FixedLength. The count comes from '{o.CountFrom}'.");
            }

            return;
        }

        if (o.CountFrom is not null)
        {
            if (o.Prefix != 0 && o.Prefix != 1)
            {
                Report(context, UnsupportedModel, location,
                    $"Member '{label}' combines CountFrom with a length prefix. No prefix is written when the count comes from '{o.CountFrom}'.");
            }
        }
    }

    private static void CheckNestedAttributes(
        SymbolAnalysisContext context,
        INamedTypeSymbol type,
        System.Collections.Generic.List<Entry> entries)
    {
        foreach (var entry in entries)
        {
            if (entry.Facts.Kind == ScribeKind.Nested)
            {
                continue;
            }

            if (entry.Facts.Element is not null && entry.Facts.Element.Kind == ScribeKind.Nested)
            {
                continue;
            }

            if (entry.Facts.Kind != ScribeKind.Unsupported)
            {
                continue;
            }

            var memberType = entry.MemberType;
            if ((memberType.TypeKind == TypeKind.Class || memberType.TypeKind == TypeKind.Struct) &&
                memberType is INamedTypeSymbol &&
                !ScribeModel.IsNullable(memberType))
            {
                // Source-defined types are missing the attribute; BCL types such
                // as Dictionary<,> simply cannot be serialized.
                if (memberType.DeclaringSyntaxReferences.Length > 0)
                {
                    Report(context, NestedMissingAttribute, AttrLocation(entry.Attr, entry.Symbol),
                        type.ToDisplayString() + "." + entry.Symbol.Name, memberType.ToDisplayString());
                }
                else
                {
                    Report(context, UnsupportedModel, AttrLocation(entry.Attr, entry.Symbol),
                        $"Member '{type.ToDisplayString()}.{entry.Symbol.Name}' has unsupported type '{memberType.ToDisplayString()}'.");
                }
            }
            else if (!(memberType is IErrorTypeSymbol))
            {
                Report(context, UnsupportedModel, AttrLocation(entry.Attr, entry.Symbol),
                    $"Member '{type.ToDisplayString()}.{entry.Symbol.Name}' has unsupported type '{memberType.ToDisplayString()}'.");
            }
        }
    }

    private static void CheckGenerationFallback(
        SymbolAnalysisContext context,
        INamedTypeSymbol type,
        System.Collections.Generic.List<Entry> entries)
    {
        var hasBaseMembers = false;
        foreach (var entry in entries)
        {
            if (!entry.DeclaredHere)
            {
                hasBaseMembers = true;
                break;
            }
        }

        if (hasBaseMembers)
        {
            Report(context, BaseMembersFallback, type.Locations.Length > 0 ? type.Locations[0] : Location.None,
                type.ToDisplayString());
        }

        var blocker = NonPartialName(type);
        if (blocker is not null)
        {
            Report(context, MakePartial, type.Locations.Length > 0 ? type.Locations[0] : Location.None,
                type.ToDisplayString(), "or a containing type ('" + blocker + "') is not partial");
        }
        else if (type.IsGenericType)
        {
            Report(context, MakePartial, type.Locations.Length > 0 ? type.Locations[0] : Location.None,
                type.ToDisplayString(), "is generic");
        }
    }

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
