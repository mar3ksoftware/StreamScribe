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
public sealed partial class ScribeAnalyzer : DiagnosticAnalyzer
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

    private static readonly DiagnosticDescriptor InvalidUnionCase = new DiagnosticDescriptor(
        "SS1015",
        "Invalid union case",
        "{0}",
        "StreamScribe.Serialization",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor UnionRootMembers = new DiagnosticDescriptor(
        "SS1016",
        "Union root declares members",
        "Union root '{0}' must not declare [ScribeField] members; put the data on the case types",
        "StreamScribe.Serialization",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor BaselineDrift = new DiagnosticDescriptor(
        "SS1014",
        "Wire baseline drift",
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
        BadCondition,
        InvalidUnionCase,
        UnionRootMembers,
        BaselineDrift);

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
        internal string? ConverterName;
        internal ITypeSymbol MemberType = null!;
        internal TypeFacts Facts = new TypeFacts();
        internal bool DeclaredHere;
    }
}
