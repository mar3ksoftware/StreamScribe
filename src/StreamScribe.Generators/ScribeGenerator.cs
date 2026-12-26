// Roslyn source generator for StreamScribe attribute-driven serialization.
//
// For every partial [ScribeSerializable] type with a clean model it emits
// ScribeWriteTo / ScribeReadFrom methods that call ScribeWire directly, so the
// fast path is trim-safe and needs no runtime reflection. Anything unusual
// (non-partial types, base-type members, invalid models) is silently skipped:
// the reflection serializer and the analyzer own those cases.
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Threading;

namespace StreamScribe.Generators;

/// <summary>
/// Generates trim-safe <c>ScribeWriteTo</c>/<c>ScribeReadFrom</c> methods for
/// partial types marked with <c>[ScribeSerializable]</c>.
/// </summary>
/// <remarks>
/// The generator only handles clean models. Types that are not partial, declare
/// members in a base type, or fail validation are skipped without diagnostics;
/// they keep working through the reflection serializer, and the analyzer
/// explains any model problems.
/// </remarks>
[Generator]
public sealed partial class ScribeGenerator : IIncrementalGenerator
{
    private const string SE = "global::StreamScribe.Stream.ScribeExtensions";

    private const string SW = "global::StreamScribe.Serialization.ScribeWire";

    private const string SS = "global::StreamScribe.Serialization.ScribeSerializer";

    private const string SX = "global::StreamScribe.Serialization.ScribeSerializationException";

    private const string SO = "global::StreamScribe.Serialization.ScribeSerializerOptions";

    private const string IWC = "global::StreamScribe.Stream.Generic.IWriteContext";

    private const string IRC = "global::StreamScribe.Stream.Generic.IReadContext";

    private const string SCW = "global::StreamScribe.Serialization.ScribeSpanWriter";

    private const string SCR = "global::StreamScribe.Serialization.ScribeSpanReader";

    private const string ISC = "global::StreamScribe.Stream.Generic.IStreamContext";

    private static string EscapeLiteral(string value)
    {
        return value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r");
    }

    /// <summary>
    /// Registers the syntax provider and the source output.
    /// </summary>
    /// <param name="context">The generator initialization context.</param>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var candidates = context.SyntaxProvider.CreateSyntaxProvider(
            predicate: static (node, _) => node is TypeDeclarationSyntax typed && typed.AttributeLists.Count > 0,
            transform: static (ctx, ct) => GetCandidate(ctx, ct)).Where(static m => m is not null);

        var combined = context.CompilationProvider.Combine(candidates.Collect());
        context.RegisterSourceOutput(combined, static (spc, pair) => Execute(pair.Left, pair.Right, spc));
    }

    private static INamedTypeSymbol? GetCandidate(GeneratorSyntaxContext context, CancellationToken cancellationToken)
    {
        var declaration = (TypeDeclarationSyntax)context.Node;
        foreach (var list in declaration.AttributeLists)
        {
            foreach (var attribute in list.Attributes)
            {
                var name = attribute.Name.ToString();
                if (IsName(name, "ScribeSerializable") || IsName(name, "ScribeSerializableAttribute"))
                {
                    var symbol = context.SemanticModel.GetDeclaredSymbol(declaration, cancellationToken) as INamedTypeSymbol;
                    if (symbol is null)
                    {
                        return null;
                    }

                    if (!ScribeModel.HasAttribute(symbol, ScribeModel.SerializableName))
                    {
                        return null;
                    }

                    return symbol;
                }
            }
        }

        return null;
    }

    private static bool IsName(string name, string identifier)
    {
        if (name == identifier)
        {
            return true;
        }

        return name.EndsWith("." + identifier, System.StringComparison.Ordinal);
    }

    private static void Execute(
        Compilation compilation,
        System.Collections.Generic.IEnumerable<INamedTypeSymbol?> symbols,
        SourceProductionContext context)
    {
        var seen = new System.Collections.Generic.HashSet<ISymbol>(SymbolEqualityComparer.Default);
        var models = new System.Collections.Generic.List<(INamedTypeSymbol Symbol, GenType Model)>();
        var emittedTypes = new System.Collections.Generic.HashSet<ISymbol>(SymbolEqualityComparer.Default);
        foreach (var symbol in symbols)
        {
            if (symbol is null)
            {
                continue;
            }

            if (!seen.Add(symbol))
            {
                continue;
            }

            var model = TryCreateModel(symbol);
            if (model is null)
            {
                continue;
            }

            models.Add((symbol, model));
            emittedTypes.Add(symbol);
        }

        foreach (var (symbol, model) in models)
        {
            // Check the models actually emitted in this compilation. A base
            // type with only an attribute may use the reflection path instead.
            var hidesGeneratedMethods = false;
            for (var b = symbol.BaseType; b is not null; b = b.BaseType)
            {
                if (emittedTypes.Contains(b))
                {
                    hidesGeneratedMethods = true;
                    break;
                }
            }

            var text = Emit(model, hidesGeneratedMethods, emittedTypes);
            context.AddSource(model.HintName, text);
        }
    }

    private sealed class GenMember
    {
        internal string Name = string.Empty;
        internal TypeFacts Facts = new TypeFacts();
        internal FieldOptions Options = new FieldOptions();
        internal string? ConverterDisplay;
        internal string? ConverterName;
        internal ITypeSymbol? MemberType;
        internal ITypeSymbol? CodecSymbol;
        internal ITypeSymbol? ElementCodecSymbol;
        internal string PrimitiveId = string.Empty;
        internal string ElementPrimitiveId = string.Empty;
        internal bool MemberIsValueType;
        internal bool ElementIsValueType;
        internal string EndianName = "Little";
        internal string FormatName = "Default";
        internal string PrefixName = "VarUInt32";
        internal string EncodingName = "Utf8";
        internal int ResolvedEndian;
        internal int ResolvedPrefix = 5;
        internal bool IsBitField;
        internal string? CountFrom;
        internal string? When;
        internal string WhenSourceName = string.Empty;
        internal int WhenOp;
        internal string WhenLiteral = string.Empty;
        internal string WhenSourceDisplay = string.Empty;
        internal bool WhenSourceIsBool;
    }

    private sealed class GenContainer
    {
        internal string Name = string.Empty;
        internal string Keyword = "class";
        internal string Accessibility = "internal";
    }

    private sealed class GenType
    {
        internal string HintName = string.Empty;
        internal string Namespace = string.Empty;
        internal bool HasNamespace;
        internal System.Collections.Generic.List<GenContainer> Containers = new System.Collections.Generic.List<GenContainer>();
        internal string Name = string.Empty;
        internal string Keyword = "class";
        internal string Accessibility = "internal";
        internal string FullDisplay = string.Empty;
        internal System.Collections.Generic.List<GenMember> Members = new System.Collections.Generic.List<GenMember>();
        internal System.Collections.Generic.List<GenBitGroup> BitGroups = new System.Collections.Generic.List<GenBitGroup>();
        internal bool HasOptional;
        internal bool IsUnion;
        internal System.Collections.Generic.List<GenUnionCase> UnionCases = new System.Collections.Generic.List<GenUnionCase>();
    }

    private sealed class GenUnionCase
    {
        internal int Tag;
        internal string CaseDisplay = string.Empty;
        internal ISymbol? CaseSymbol;
    }

    private sealed class GenBitGroup
    {
        internal int Order;
        internal int StorageBits;
        internal string EndianName = "Little";
        internal int ResolvedEndian;
        internal System.Collections.Generic.List<GenMember> Members = new System.Collections.Generic.List<GenMember>();
    }
}
