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
public sealed class ScribeGenerator : IIncrementalGenerator
{
    private const string SE = "global::StreamScribe.Stream.ScribeExtensions";
    private const string SW = "global::StreamScribe.Serialization.ScribeWire";
    private const string SS = "global::StreamScribe.Serialization.ScribeSerializer";
    private const string SX = "global::StreamScribe.Serialization.ScribeSerializationException";
    private const string SO = "global::StreamScribe.Serialization.ScribeSerializerOptions";
    private const string IWC = "global::StreamScribe.Stream.Generic.IWriteContext";
    private const string IRC = "global::StreamScribe.Stream.Generic.IReadContext";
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

    private static GenType? TryCreateUnionModel(
        INamedTypeSymbol type,
        System.Collections.Generic.List<(int Tag, Microsoft.CodeAnalysis.ITypeSymbol CaseType, Microsoft.CodeAnalysis.AttributeData Attr)> unionCases)
    {
        if (type.TypeKind != TypeKind.Class || type.IsStatic || !type.IsAbstract || type.IsGenericType)
        {
            return null;
        }

        var modelAccessibility = AccessibilityKeyword(type.DeclaredAccessibility);
        if (modelAccessibility is null || !IsPartial(type))
        {
            return null;
        }

        // Union roots carry no wire members; data lives on the case types.
        foreach (var m in type.GetMembers())
        {
            if (!SymbolEqualityComparer.Default.Equals(m.ContainingType, type))
            {
                continue;
            }

            if ((m is IFieldSymbol || m is IPropertySymbol) &&
                ScribeModel.HasAttribute(m, ScribeModel.FieldName))
            {
                return null;
            }
        }

        var seen = new System.Collections.Generic.HashSet<int>();
        var cases = new System.Collections.Generic.List<GenUnionCase>();
        foreach (var (tag, caseType, _) in unionCases)
        {
            if (tag < 0 || !seen.Add(tag))
            {
                return null;
            }

            if (caseType is not INamedTypeSymbol named ||
                named.TypeKind != TypeKind.Class ||
                named.IsAbstract ||
                named.IsStatic ||
                named.IsGenericType)
            {
                return null;
            }

            if (ScribeModel.FindAttribute(named, ScribeModel.SerializableName) is null)
            {
                return null;
            }

            if (ScribeModel.ReadUnionCases(named).Count > 0)
            {
                return null;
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
                return null;
            }

            cases.Add(new GenUnionCase
            {
                Tag = tag,
                CaseDisplay = named.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                CaseSymbol = named,
            });
        }

        cases.Sort((a, b) => a.Tag.CompareTo(b.Tag));
        var model = new GenType
        {
            Name = type.Name,
            Keyword = TypeKeyword(type),
            Accessibility = modelAccessibility,
            FullDisplay = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            IsUnion = true,
            UnionCases = cases,
        };

        if (!FillContainers(type, model))
        {
            return null;
        }

        model.HintName = HintName(type);
        return model;
    }

    private static GenType? TryCreateModel(INamedTypeSymbol type)
    {
        var unionCases = ScribeModel.ReadUnionCases(type);
        if (unionCases.Count > 0)
        {
            return TryCreateUnionModel(type, unionCases);
        }

        if (type.IsGenericType || type.IsStatic || type.IsAbstract || type.TypeKind == TypeKind.Interface)
        {
            return null;
        }

        if (!IsPartial(type))
        {
            return null;
        }

        if (type.TypeKind != TypeKind.Class && type.TypeKind != TypeKind.Struct)
        {
            return null;
        }

        var classAttr = ScribeModel.FindAttribute(type, ScribeModel.SerializableName);
        if (classAttr is null)
        {
            return null;
        }

        var classOptions = ScribeModel.ReadClassOptions(classAttr);
        if (ScribeModel.EndianName(classOptions.DefaultEndian) is null)
        {
            return null;
        }

        // No attributed members may live in a base type: generated code inside the
        // derived type could not reach private base members.
        for (var b = type.BaseType; b is not null && b.SpecialType != SpecialType.System_Object; b = b.BaseType)
        {
            foreach (var m in b.GetMembers())
            {
                if (!SymbolEqualityComparer.Default.Equals(m.ContainingType, b))
                {
                    continue;
                }

                if ((m is IFieldSymbol || m is IPropertySymbol) &&
                    ScribeModel.HasAttribute(m, ScribeModel.FieldName))
                {
                    return null;
                }
            }
        }

        if (!type.IsValueType)
        {
            var hasEmptyCtor = false;
            foreach (var ctor in type.Constructors)
            {
                if (!ctor.IsStatic && ctor.Parameters.Length == 0)
                {
                    hasEmptyCtor = true;
                    break;
                }
            }

            if (!hasEmptyCtor)
            {
                return null;
            }
        }

        var members = new System.Collections.Generic.List<GenMember>();
        foreach (var m in type.GetMembers())
        {
            if (!SymbolEqualityComparer.Default.Equals(m.ContainingType, type))
            {
                continue;
            }

            ITypeSymbol? memberType = null;
            if (m is IFieldSymbol field)
            {
                if (field.IsStatic || field.IsReadOnly || field.IsRequired)
                {
                    return null;
                }

                memberType = field.Type;
            }
            else if (m is IPropertySymbol property)
            {
                if (property.IsStatic || property.IsIndexer || property.IsRequired)
                {
                    return null;
                }

                var getter = property.GetMethod;
                var setter = property.SetMethod;
                if (getter is null || setter is null || setter.IsInitOnly)
                {
                    return null;
                }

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

            if (ScribeModel.HasAttribute(m, ScribeModel.IgnoreName))
            {
                return null;
            }

            if (memberType is null || memberType is IErrorTypeSymbol)
            {
                return null;
            }

            var options = ScribeModel.ReadFieldOptions(attr);
            var converterAttr = ScribeModel.FindAttribute(m, ScribeModel.ConverterName);
            string? converterDisplay = null;
            string? converterName = null;
            if (converterAttr is not null)
            {
                converterDisplay = ScribeModel.ConverterTypeDisplay(converterAttr);
                converterName = ScribeModel.ConverterNameDisplay(converterAttr);
                if (converterDisplay is null && converterName is null)
                {
                    return null;
                }
            }

            var facts = ScribeModel.Classify(memberType);
            if (facts.Kind == ScribeKind.Unsupported)
            {
                return null;
            }

            var member = new GenMember
            {
                Name = m.Name,
                Facts = facts,
                Options = options,
                ConverterDisplay = converterDisplay,
                ConverterName = converterName,
                MemberType = memberType,
                MemberIsValueType = memberType.IsValueType,
                IsBitField = options.IsBitField,
                CountFrom = options.CountFrom,
                When = options.When,
            };

            if (!FillTypeDetails(member))
            {
                return null;
            }

            if ((facts.Kind == ScribeKind.Array || facts.Kind == ScribeKind.List) && memberType is not null)
            {
                var elementType = GetElementSymbol(memberType);
                if (elementType is not null)
                {
                    member.ElementIsValueType = elementType.IsValueType;
                    if (elementType is INamedTypeSymbol elementNamed && elementType.TypeKind == TypeKind.Enum)
                    {
                        member.ElementCodecSymbol = elementNamed.EnumUnderlyingType;
                    }
                    else
                    {
                        member.ElementCodecSymbol = elementType;
                    }
                }
            }

            members.Add(member);
        }

        if (members.Count == 0)
        {
            return null;
        }

        if (!ValidateMembers(members, classOptions))
        {
            return null;
        }

        members.Sort(static (a, b) => a.Options.Order.CompareTo(b.Options.Order));

        var modelAccessibility = AccessibilityKeyword(type.DeclaredAccessibility);
        if (modelAccessibility is null)
        {
            return null;
        }

        var model = new GenType
        {
            Name = type.Name,
            Keyword = TypeKeyword(type),
            Accessibility = modelAccessibility,
            FullDisplay = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            Members = members,
        };

        foreach (var member in members)
        {
            member.ResolvedEndian = member.Options.HasEndian ? member.Options.Endian : classOptions.DefaultEndian;
            member.EndianName = ScribeModel.EndianName(member.ResolvedEndian) ?? string.Empty;
            if (member.EndianName.Length == 0)
            {
                return null;
            }

            member.FormatName = ScribeModel.FormatName(member.Options.Format) ?? string.Empty;
            member.EncodingName = ScribeModel.EncodingName(member.Options.Encoding) ?? string.Empty;
            if (member.FormatName.Length == 0 || member.EncodingName.Length == 0)
            {
                return null;
            }

            var resolvedPrefix = member.Options.Prefix != 0
                ? member.Options.Prefix
                : (classOptions.DefaultPrefix != 0 ? classOptions.DefaultPrefix : 5);
            member.ResolvedPrefix = resolvedPrefix;
            member.PrefixName = ScribeModel.PrefixName(resolvedPrefix) ?? string.Empty;
            if (member.PrefixName.Length == 0)
            {
                return null;
            }

            if (member.Options.Optional)
            {
                model.HasOptional = true;
            }

            // Variable-size members need a real framing prefix; None only works
            // with FixedLength or CountFrom (validated separately above).
            if (member.Options.FixedLength == 0 && member.CountFrom is null && member.ResolvedPrefix == 1)
            {
                switch (member.Facts.Kind)
                {
                    case ScribeKind.String:
                    case ScribeKind.Bytes:
                    case ScribeKind.Array:
                    case ScribeKind.List:
                        return null;
                }
            }
        }

        var bitGroups = BuildBitGroups(members);
        if (bitGroups is null)
        {
            return null;
        }

        model.BitGroups = bitGroups;

        if (!FillContainers(type, model))
        {
            return null;
        }

        model.HintName = HintName(type);
        return model;
    }

    private static bool FillTypeDetails(GenMember member)
    {
        var memberType = member.MemberType;
        if (memberType is null)
        {
            return false;
        }

        if (member.Facts.IsEnum && memberType is INamedTypeSymbol enumType)
        {
            member.CodecSymbol = enumType.EnumUnderlyingType;
        }
        else if (member.Facts.Kind == ScribeKind.Primitive)
        {
            member.CodecSymbol = memberType;
        }

        member.PrimitiveId = PrimitiveId(memberType, member.Facts);
        if (member.Facts.Kind == ScribeKind.Primitive && member.PrimitiveId.Length == 0)
        {
            return false;
        }

        if ((member.Facts.Kind == ScribeKind.Array || member.Facts.Kind == ScribeKind.List) &&
            member.Facts.Element is not null && member.Facts.Element.Kind == ScribeKind.Primitive)
        {
            member.ElementPrimitiveId = PrimitiveIdFromDisplay(member.Facts.Element.CodecDisplay, member.Facts.Element.IsEnum);
        }

        return true;
    }

    private static ITypeSymbol? GetElementSymbol(ITypeSymbol memberType)
    {
        if (memberType is IArrayTypeSymbol array)
        {
            return array.ElementType;
        }

        if (memberType is INamedTypeSymbol named &&
            named.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.List<T>" &&
            named.TypeArguments.Length == 1)
        {
            return named.TypeArguments[0];
        }

        return null;
    }

    private static string PrimitiveId(ITypeSymbol type, TypeFacts facts)
    {
        if (facts.IsEnum)
        {
            return "enum";
        }

        switch (type.SpecialType)
        {
            case SpecialType.System_Boolean: return "bool";
            case SpecialType.System_Char: return "char";
            case SpecialType.System_SByte: return "sbyte";
            case SpecialType.System_Byte: return "byte";
            case SpecialType.System_Int16: return "short";
            case SpecialType.System_UInt16: return "ushort";
            case SpecialType.System_Int32: return "int";
            case SpecialType.System_UInt32: return "uint";
            case SpecialType.System_Int64: return "long";
            case SpecialType.System_UInt64: return "ulong";
            case SpecialType.System_Single: return "float";
            case SpecialType.System_Double: return "double";
        }

        if (type is INamedTypeSymbol named)
        {
            switch (named.Name)
            {
                case "Half": return "half";
                case "Guid": return "guid";
                case "DateTime": return "datetime";
                case "TimeSpan": return "timespan";
                case "DateTimeOffset": return "datetimeoffset";
                case "Decimal": return "decimal";
            }
        }

        return string.Empty;
    }

    private static string CanonicalCodecDisplay(string codecDisplay)
    {
        var d = codecDisplay.Trim();
        if (d.StartsWith("global::"))
        {
            d = d.Substring(8);
        }

        return d;
    }

    private static string PrimitiveIdFromDisplay(string codecDisplay, bool isEnum)
    {
        if (isEnum)
        {
            return "enum";
        }

        // NOTE: SymbolDisplayFormat.FullyQualifiedFormat sets UseSpecialTypes,
        // so special types arrive as C# keywords ("int") rather than
        // "global::System.Int32". Accept every spelling.
        var d = CanonicalCodecDisplay(codecDisplay);
        if (d == "bool" || d == "System.Boolean") return "bool";
        if (d == "char" || d == "System.Char") return "char";
        if (d == "sbyte" || d == "System.SByte") return "sbyte";
        if (d == "byte" || d == "System.Byte") return "byte";
        if (d == "short" || d == "System.Int16") return "short";
        if (d == "ushort" || d == "System.UInt16") return "ushort";
        if (d == "int" || d == "System.Int32") return "int";
        if (d == "uint" || d == "System.UInt32") return "uint";
        if (d == "long" || d == "System.Int64") return "long";
        if (d == "ulong" || d == "System.UInt64") return "ulong";
        if (d == "float" || d == "System.Single") return "float";
        if (d == "double" || d == "System.Double") return "double";
        if (d == "Half" || d == "System.Half") return "half";
        if (d == "Guid" || d == "System.Guid") return "guid";
        if (d == "DateTime" || d == "System.DateTime") return "datetime";
        if (d == "TimeSpan" || d == "System.TimeSpan") return "timespan";
        if (d == "DateTimeOffset" || d == "System.DateTimeOffset") return "datetimeoffset";
        if (d == "decimal" || d == "Decimal" || d == "System.Decimal") return "decimal";
        return string.Empty;
    }

    private static bool ValidateMembers(
        System.Collections.Generic.List<GenMember> members,
        ClassOptions classOptions)
    {
        foreach (var member in members)
        {
            if (member.Options.Order < 0 || member.Options.FixedLength < 0 || member.Options.PadAfter < 0)
            {
                return false;
            }

            if (member.Options.BitOffset < 0 || member.Options.BitWidth < 0)
            {
                return false;
            }
        }

        var byOrder = new System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<GenMember>>();
        foreach (var member in members)
        {
            if (!byOrder.ContainsKey(member.Options.Order))
            {
                byOrder[member.Options.Order] = new System.Collections.Generic.List<GenMember>();
            }

            byOrder[member.Options.Order].Add(member);
        }

        foreach (var pair in byOrder)
        {
            var group = pair.Value;
            if (group.Count <= 1)
            {
                continue;
            }

            var bits = 0;
            foreach (var m in group)
            {
                if (m.IsBitField) bits++;
            }

            if (bits != 0 && bits != group.Count)
            {
                return false;
            }

            if (bits == 0)
            {
                return false;
            }
        }

        foreach (var member in members)
        {
            if (!ValidateMember(member))
            {
                return false;
            }
        }

        var indexByName = new System.Collections.Generic.Dictionary<string, int>(System.StringComparer.Ordinal);
        for (var i = 0; i < members.Count; i++)
        {
            indexByName[members[i].Name] = i;
        }

        for (var i = 0; i < members.Count; i++)
        {
            var member = members[i];
            if (member.CountFrom is null)
            {
                continue;
            }

            if (!indexByName.TryGetValue(member.CountFrom, out var sourceIndex))
            {
                return false;
            }

            var source = members[sourceIndex];
            if (source.Options.Order >= member.Options.Order)
            {
                return false;
            }

            if (source.Facts.Kind != ScribeKind.Primitive || source.CodecSymbol is null ||
                !ScribeModel.IsIntegralCodec(source.CodecSymbol))
            {
                return false;
            }
        }

        if (!ValidateConditionals(members))
        {
            return false;
        }

        var seenOptional = false;
        foreach (var member in members)
        {
            if (member.Options.Optional)
            {
                if (member.IsBitField)
                {
                    return false;
                }

                seenOptional = true;
            }
            else if (seenOptional)
            {
                return false;
            }
        }

        return true;
    }

    private static bool ValidateConditionals(System.Collections.Generic.List<GenMember> members)
    {
        var indexByName = new System.Collections.Generic.Dictionary<string, int>(System.StringComparer.Ordinal);
        for (var i = 0; i < members.Count; i++)
        {
            // Duplicate member names are rejected by the analyzer (SS1012 path);
            // the generator only needs a lookup, first wins.
            if (!indexByName.ContainsKey(members[i].Name))
            {
                indexByName[members[i].Name] = i;
            }
        }

        for (var i = 0; i < members.Count; i++)
        {
            var member = members[i];
            if (member.When is null)
            {
                continue;
            }

            var parsed = ScribeModel.ParseWhenSyntax(member.When);
            if (parsed is null)
            {
                return false;
            }

            if (!indexByName.TryGetValue(parsed.Name, out var sourceIndex) || sourceIndex == i)
            {
                return false;
            }

            var source = members[sourceIndex];
            if (source.Options.Order >= member.Options.Order)
            {
                return false;
            }

            var sourceType = source.MemberType;
            var isBool = sourceType is not null && sourceType.SpecialType == SpecialType.System_Boolean;
            var isEnum = sourceType is not null && sourceType.TypeKind == TypeKind.Enum;
            var isIntegral = sourceType is not null && !isEnum && ScribeModel.IsIntegralCodec(sourceType);
            if (sourceType is null || (!isBool && !isEnum && !isIntegral))
            {
                return false;
            }

            if (source.Options.Optional)
            {
                return false;
            }

            string literal;
            var op = parsed.Op;
            if (isBool)
            {
                if (op == 0)
                {
                    literal = "true";
                }
                else if (parsed.Literal is null || !bool.TryParse(parsed.Literal, out var boolLiteral))
                {
                    return false;
                }
                else
                {
                    literal = boolLiteral ? "true" : "false";
                }
            }
            else
            {
                if (op == 0)
                {
                    // Bare enum/integral member: present when non-zero.
                    op = 2;
                }

                var lit = parsed.Literal ?? (op == 2 && parsed.Op == 0 ? "0" : null);
                if (lit is null)
                {
                    return false;
                }

                if (isEnum && TryEnumLiteral(sourceType, lit, out var enumLiteral))
                {
                    literal = enumLiteral;
                }
                else if (!ScribeModel.TryParseWhenInteger(lit, out literal))
                {
                    return false;
                }
            }

            member.WhenSourceName = parsed.Name;
            member.WhenOp = op;
            member.WhenLiteral = literal;
            member.WhenSourceDisplay = source.Facts.SelfDisplay;
            member.WhenSourceIsBool = isBool;

            if (member.IsBitField || member.Options.Optional)
            {
                return false;
            }

            foreach (var other in members)
            {
                if (other.CountFrom == member.Name)
                {
                    return false;
                }
            }

            if (member.CountFrom is not null)
            {
                if (!indexByName.TryGetValue(member.CountFrom, out var countIndex))
                {
                    return false;
                }

                if (members[countIndex].When is not null)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool ValidateMember(GenMember member)
    {
        var o = member.Options;
        if (member.IsBitField)
        {
            if (o.BitWidth < 1)
            {
                return false;
            }

            if (o.Format != 0 || o.Prefix != 0 || o.FixedLength != 0 || o.CountFrom is not null ||
                o.PadAfter != 0 || o.Optional || o.Encoding != 0 || o.When is not null || member.ConverterDisplay is not null || member.ConverterName is not null)
            {
                return false;
            }

            if (member.PrimitiveId == "char" || member.PrimitiveId.Length == 0)
            {
                return false;
            }

            if (member.PrimitiveId == "bool")
            {
                return o.BitWidth == 1;
            }

            if (member.CodecSymbol is null || !ScribeModel.IsIntegralCodec(member.CodecSymbol))
            {
                return false;
            }

            if (o.BitWidth > ScribeModel.CodecCapacity(member.CodecSymbol))
            {
                return false;
            }

            return o.BitOffset + o.BitWidth <= 64;
        }

        if (member.ConverterDisplay is not null || member.ConverterName is not null)
        {
            return o.Format == 0 && o.Prefix == 0 && o.FixedLength == 0 && o.CountFrom is null &&
                   o.Encoding == 0;
        }

        switch (member.Facts.Kind)
        {
            case ScribeKind.Primitive:
                if (o.CountFrom is not null || o.Prefix != 0 || o.FixedLength != 0 || o.Encoding != 0)
                {
                    return false;
                }

                return member.CodecSymbol is not null && ScribeModel.IsValidFormat(o.Format, member.CodecSymbol);
            case ScribeKind.String:
                if (o.Format != 0)
                {
                    return false;
                }

                return ValidateVariableFraming(o);
            case ScribeKind.Bytes:
                if (o.Format != 0 || o.Encoding != 0)
                {
                    return false;
                }

                return ValidateVariableFraming(o);
            case ScribeKind.Array:
            case ScribeKind.List:
                return ValidateCollection(member);
            case ScribeKind.Nested:
                return o.Format == 0 && o.Prefix == 0 && o.FixedLength == 0 && o.CountFrom is null &&
                       o.Encoding == 0;
            default:
                return false;
        }
    }

    private static bool ValidateVariableFraming(FieldOptions o)
    {
        if (o.FixedLength > 0)
        {
            // Explicit concrete prefixes are rejected alongside FixedLength.
            if (o.Prefix != 0 && o.Prefix != 1)
            {
                return false;
            }

            return o.CountFrom is null;
        }

        if (o.CountFrom is not null)
        {
            return o.Prefix == 0 || o.Prefix == 1;
        }

        return true;
    }

    private static bool ValidateCollection(GenMember member)
    {
        var o = member.Options;
        if (o.Encoding != 0)
        {
            return false;
        }

        var element = member.Facts.Element;
        if (element is null)
        {
            return false;
        }

        if (element.Kind == ScribeKind.String || element.Kind == ScribeKind.Nested)
        {
            if (o.Format != 0)
            {
                return false;
            }
        }
        else if (element.Kind == ScribeKind.Primitive)
        {
            if (member.ElementCodecSymbol is null ||
                !ScribeModel.IsValidFormat(o.Format, member.ElementCodecSymbol))
            {
                return false;
            }
        }
        else
        {
            return false;
        }

        if (o.FixedLength > 0)
        {
            if (element.Kind == ScribeKind.String && o.Prefix == 1)
            {
                return false;
            }

            return o.CountFrom is null;
        }

        if (o.CountFrom is not null)
        {
            return o.Prefix == 0 || o.Prefix == 1;
        }

        return true;
    }

    private static System.Collections.Generic.List<GenBitGroup>? BuildBitGroups(
        System.Collections.Generic.List<GenMember> members)
    {
        var groups = new System.Collections.Generic.List<GenBitGroup>();
        var byOrder = new System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<GenMember>>();
        foreach (var member in members)
        {
            if (!member.IsBitField)
            {
                continue;
            }

            if (!byOrder.ContainsKey(member.Options.Order))
            {
                byOrder[member.Options.Order] = new System.Collections.Generic.List<GenMember>();
            }

            byOrder[member.Options.Order].Add(member);
        }

        foreach (var pair in byOrder)
        {
            var list = pair.Value;
            list.Sort(static (a, b) => a.Options.BitOffset.CompareTo(b.Options.BitOffset));

            var endian = list[0].ResolvedEndian;
            foreach (var m in list)
            {
                if (m.ResolvedEndian != endian)
                {
                    return null;
                }
            }

            for (var i = 1; i < list.Count; i++)
            {
                if (list[i].Options.BitOffset < list[i - 1].Options.BitOffset + list[i - 1].Options.BitWidth)
                {
                    return null;
                }
            }

            var highest = 0;
            foreach (var m in list)
            {
                var end = m.Options.BitOffset + m.Options.BitWidth;
                if (end > highest) highest = end;
            }

            if (highest > 64)
            {
                return null;
            }

            var storage = highest <= 8 ? 8 : highest <= 16 ? 16 : highest <= 32 ? 32 : 64;
            groups.Add(new GenBitGroup
            {
                Order = pair.Key,
                StorageBits = storage,
                ResolvedEndian = endian,
                EndianName = ScribeModel.EndianName(endian) ?? "Little",
                Members = list,
            });
        }

        return groups;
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

    private static string TypeKeyword(INamedTypeSymbol type)
    {
        if (type.IsRecord)
        {
            return type.IsValueType ? "record struct" : "record";
        }

        return type.IsValueType ? "struct" : "class";
    }

    private static string? AccessibilityKeyword(Accessibility accessibility)
    {
        switch (accessibility)
        {
            case Accessibility.Public: return "public";
            case Accessibility.Internal: return "internal";
            case Accessibility.Private: return "private";
            case Accessibility.Protected: return "protected";
            case Accessibility.ProtectedOrInternal: return "protected internal";
            case Accessibility.ProtectedAndInternal: return "private protected";
            default: return null;
        }
    }

    private static bool FillContainers(INamedTypeSymbol type, GenType model)
    {
        var chain = new System.Collections.Generic.List<GenContainer>();
        for (var current = type.ContainingType; current is not null; current = current.ContainingType)
        {
            if (current.IsGenericType)
            {
                return false;
            }

            var accessibility = AccessibilityKeyword(current.DeclaredAccessibility);
            if (accessibility is null || !IsPartial(current))
            {
                return false;
            }

            chain.Add(new GenContainer
            {
                Name = current.Name,
                Keyword = TypeKeyword(current),
                Accessibility = accessibility,
            });
        }

        chain.Reverse();
        model.Containers = chain;

        var ns = type.ContainingNamespace;
        if (ns is not null && !ns.IsGlobalNamespace)
        {
            model.HasNamespace = true;
            model.Namespace = ns.ToDisplayString();
        }

        return true;
    }

    private static string HintName(INamedTypeSymbol type)
    {
        var full = type.ToDisplayString();
        var builder = new System.Text.StringBuilder("Scribe_");
        foreach (var ch in full)
        {
            builder.Append(char.IsLetterOrDigit(ch) ? ch : '_');
        }

        builder.Append(".g.cs");
        return builder.ToString();
    }

    private static string EndianExpr(GenMember member)
    {
        return "global::StreamScribe.Stream.Generic.Endian." + member.EndianName;
    }

    private static string EndianExpr(GenBitGroup group)
    {
        return "global::StreamScribe.Stream.Generic.Endian." + group.EndianName;
    }

    private static string FormatExpr(GenMember member)
    {
        return "global::StreamScribe.Serialization.ScribeFormat." + member.FormatName;
    }

    private static string PrefixExpr(GenMember member)
    {
        return "global::StreamScribe.Serialization.ScribeLengthPrefix." + member.PrefixName;
    }

    private static string EncodingExpr(GenMember member)
    {
        return "global::StreamScribe.Serialization.ScribeTextEncoding." + member.EncodingName;
    }

    private static string FieldAttributeExpr(FieldOptions options)
    {
        string Number(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string Literal(string? value) => value is null ? "null" : Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(value, quote: true);
        const string ns = "global::StreamScribe.Serialization.";
        return "new " + ns + "ScribeFieldAttribute(" + Number(options.Order) + ") { "
            + (options.HasEndian ? "Endian = (global::StreamScribe.Stream.Generic.Endian)" + Number(options.Endian) + ", " : string.Empty)
            + "Format = (" + ns + "ScribeFormat)" + Number(options.Format)
            + ", LengthPrefix = (" + ns + "ScribeLengthPrefix)" + Number(options.Prefix)
            + ", TextEncoding = (" + ns + "ScribeTextEncoding)" + Number(options.Encoding)
            + ", FixedLength = " + Number(options.FixedLength)
            + ", BitOffset = " + Number(options.BitOffset)
            + ", BitWidth = " + Number(options.BitWidth)
            + ", CountFrom = " + Literal(options.CountFrom)
            + ", When = " + Literal(options.When)
            + ", Optional = " + (options.Optional ? "true" : "false")
            + ", PadAfter = " + Number(options.PadAfter) + " }";
    }

    private static string Emit(GenType model, bool hidesGeneratedMethods, System.Collections.Generic.HashSet<ISymbol> emittedTypes)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("// <auto-generated/>");
        sb.AppendLine("// StreamScribe source-generated serialization. Byte-identical to ScribeSerializer.");
        sb.AppendLine("#nullable enable");
        if (model.HasNamespace)
        {
            sb.AppendLine("namespace " + model.Namespace);
            sb.AppendLine("{");
        }

        foreach (var container in model.Containers)
        {
            sb.AppendLine("    " + container.Accessibility + " partial " + container.Keyword + " " + container.Name);
            sb.AppendLine("    {");
        }

        var indent = new string(' ', model.Containers.Count * 4 + 4);
        var inner = new string(' ', model.Containers.Count * 4 + 8);
        sb.AppendLine(indent + model.Accessibility + " partial " + model.Keyword + " " + model.Name);
        sb.AppendLine(indent + "{");
        sb.AppendLine(inner + "/// <summary>Writes this value to the stream (source-generated fast path).</summary>");
        sb.AppendLine(inner + "/// <param name=\"s\">The stream to write to.</param>");
        var hidingModifier = hidesGeneratedMethods ? "new " : string.Empty;
        sb.AppendLine(inner + "internal " + hidingModifier + "void ScribeWriteTo(" + IWC + " s)");
        sb.AppendLine(inner + "{");
        if (model.IsUnion)
        {
            EmitWriteUnionBody(model, sb, inner + "    ", emittedTypes);
        }
        else
        {
            EmitWriteBody(model, sb, inner + "    ", emittedTypes);
        }

        sb.AppendLine(inner + "}");
        sb.AppendLine(inner + "/// <summary>Reads a value from the stream (source-generated fast path).</summary>");
        sb.AppendLine(inner + "/// <param name=\"s\">The stream to read from.</param>");
        sb.AppendLine(inner + "/// <param name=\"options\">Safety limits, or <c>null</c> for the defaults.</param>");
        sb.AppendLine(inner + "/// <returns>The decoded value.</returns>");
        sb.AppendLine(inner + "internal " + hidingModifier + "static " + model.Name + " ScribeReadFrom(" + IRC + " s, " + SO + "? options = null)");
        sb.AppendLine(inner + "{");
        if (model.IsUnion)
        {
            EmitReadUnionBody(model, sb, inner + "    ", emittedTypes);
        }
        else
        {
            EmitReadBody(model, sb, inner + "    ", emittedTypes);
        }

        sb.AppendLine(inner + "}");
        sb.AppendLine(inner + "/// <summary>Serializes this value to a byte array (source-generated span fast path).</summary>");
        sb.AppendLine(inner + "/// <returns>The encoded bytes.</returns>");
        sb.AppendLine(inner + "public " + hidingModifier + "byte[] ScribeSerialize() => " + SS + ".SerializeGenerated(this, static (s, self) => self.ScribeWriteTo(s));");
        sb.AppendLine(inner + "/// <summary>Appends this value's wire bytes to a buffer writer (source-generated span fast path).</summary>");
        sb.AppendLine(inner + "/// <param name=\"destination\">The buffer writer to append to.</param>");
        sb.AppendLine(inner + "public " + hidingModifier + "void ScribeSerializeTo(global::System.Buffers.IBufferWriter<byte> destination) => " + SS + ".SerializeGeneratedTo(this, destination, static (s, self) => self.ScribeWriteTo(s));");
        sb.AppendLine(inner + "/// <summary>Deserializes a value from a byte array (source-generated span fast path).</summary>");
        sb.AppendLine(inner + "/// <param name=\"data\">The encoded bytes.</param>");
        sb.AppendLine(inner + "/// <param name=\"options\">Safety limits, or <c>null</c> for the defaults.</param>");
        sb.AppendLine(inner + "/// <returns>The decoded value.</returns>");
        sb.AppendLine(inner + "public " + hidingModifier + "static " + model.Name + " ScribeDeserialize(byte[] data, " + SO + "? options = null) => " + SS + ".DeserializeGenerated(data, options, static (s, o) => " + model.Name + ".ScribeReadFrom(s, o));");
        sb.AppendLine(inner + "/// <summary>Deserializes a value from read-only memory (source-generated span fast path).</summary>");
        sb.AppendLine(inner + "/// <param name=\"data\">The encoded bytes.</param>");
        sb.AppendLine(inner + "/// <param name=\"options\">Safety limits, or <c>null</c> for the defaults.</param>");
        sb.AppendLine(inner + "/// <returns>The decoded value.</returns>");
        sb.AppendLine(inner + "public " + hidingModifier + "static " + model.Name + " ScribeDeserializeMemory(global::System.ReadOnlyMemory<byte> data, " + SO + "? options = null) => " + SS + ".DeserializeGeneratedMemory(data, options, static (s, o) => " + model.Name + ".ScribeReadFrom(s, o));");
        sb.AppendLine(inner + "/// <summary>Serializes this value directly into a destination span and returns the bytes written (source-generated span fast path).</summary>");
        sb.AppendLine(inner + "/// <param name=\"destination\">The destination span. Must be large enough for the encoded form.</param>");
        sb.AppendLine(inner + "/// <returns>The number of bytes written.</returns>");
        sb.AppendLine(inner + "public " + hidingModifier + "int ScribeSerializeToSpan(global::System.Span<byte> destination) => " + SS + ".SerializeGeneratedToSpan(this, destination, static (s, self) => self.ScribeWriteTo(s));");
        sb.AppendLine(inner + "/// <summary>Deserializes a value from a span (source-generated span fast path).</summary>");
        sb.AppendLine(inner + "/// <param name=\"data\">The encoded bytes.</param>");
        sb.AppendLine(inner + "/// <param name=\"options\">Safety limits, or <c>null</c> for the defaults.</param>");
        sb.AppendLine(inner + "/// <returns>The decoded value.</returns>");
        sb.AppendLine(inner + "public " + hidingModifier + "static " + model.Name + " ScribeDeserializeSpan(global::System.ReadOnlySpan<byte> data, " + SO + "? options = null) => " + SS + ".DeserializeGeneratedSpan(data, options, static (s, o) => " + model.Name + ".ScribeReadFrom(s, o));");
        sb.AppendLine(indent + "}");

        foreach (var container in model.Containers)
        {
            sb.Append("    ");
            for (var i = 1; i < model.Containers.Count; i++)
            {
                sb.Append("    ");
            }

            sb.AppendLine("}");
        }

        if (model.HasNamespace)
        {
            sb.AppendLine("}");
        }

        return sb.ToString();
    }

    private static bool IsEmitted(System.Collections.Generic.HashSet<ISymbol> emittedTypes, ISymbol? symbol)
    {
        return symbol is not null && emittedTypes.Contains(symbol);
    }

    private static string WhenConditionExpr(GenMember member, string receiver)
    {
        var access = receiver + ".@" + member.WhenSourceName;
        if (member.WhenSourceIsBool)
        {
            if (member.WhenOp == 0)
            {
                return access;
            }

            return access + (member.WhenOp == 1 ? " == " : " != ") + member.WhenLiteral;
        }

        return access + (member.WhenOp == 1 ? " == (" : " != (") + member.WhenSourceDisplay + ")" + member.WhenLiteral;
    }

    private static bool TryEnumLiteral(ITypeSymbol enumType, string text, out string canonical)
    {
        canonical = string.Empty;
        if (enumType is not INamedTypeSymbol named)
        {
            return false;
        }

        foreach (var m in named.GetMembers())
        {
            if (m is IFieldSymbol { IsStatic: true, ConstantValue: not null } field &&
                string.Equals(field.Name, text, System.StringComparison.Ordinal))
            {
                canonical = System.Convert.ToString(field.ConstantValue, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
                return canonical.Length > 0;
            }
        }

        return false;
    }

    // The discriminator uses the shared ScribeWire primitives (existing generated
    // code never calls stream extensions directly: the .g.cs file has no usings).
    private const string UnionEndian = "global::StreamScribe.Stream.Generic.Endian.Little";
    private const string VarUInt32Format = "global::StreamScribe.Serialization.ScribeFormat.VarUInt32";

    private static void EmitWriteUnionBody(GenType model, System.Text.StringBuilder sb, string indent, System.Collections.Generic.HashSet<ISymbol> emittedTypes)
    {
        sb.AppendLine(indent + "switch (this)");
        sb.AppendLine(indent + "{");
        foreach (var c in model.UnionCases)
        {
            sb.AppendLine(indent + "    case " + c.CaseDisplay + " c" + c.Tag + ":");
            sb.AppendLine(indent + "        " + SW + ".WriteUInt32(s, " + c.Tag + "u, " + UnionEndian + ", " + VarUInt32Format + ", \"" + model.Name + "\");");
            sb.AppendLine(indent + "        " + (IsEmitted(emittedTypes, c.CaseSymbol) ? "c" + c.Tag + ".ScribeWriteTo(s);" : SS + ".Serialize(c" + c.Tag + ", s);"));
            sb.AppendLine(indent + "        break;");
        }

        sb.AppendLine(indent + "    default:");
        sb.AppendLine(indent + "        throw new " + SX + "(\"Cannot serialize '\" + this.GetType().FullName + \"' as union '" + model.FullDisplay + "': no [ScribeUnionCase] matches this runtime type.\");");
        sb.AppendLine(indent + "}");
    }

    private static void EmitReadUnionBody(GenType model, System.Text.StringBuilder sb, string indent, System.Collections.Generic.HashSet<ISymbol> emittedTypes)
    {
        sb.AppendLine(indent + "var tag = " + SW + ".ReadUInt32(s, " + UnionEndian + ", " + VarUInt32Format + ");");
        sb.AppendLine(indent + "switch (tag)");
        sb.AppendLine(indent + "{");
        foreach (var c in model.UnionCases)
        {
            sb.AppendLine(indent + "    case " + c.Tag + "u:");
            sb.AppendLine(indent + "        return " + (IsEmitted(emittedTypes, c.CaseSymbol) ? c.CaseDisplay + ".ScribeReadFrom(s, options);" : SS + ".Deserialize<" + c.CaseDisplay + ">(s, options);"));
        }

        sb.AppendLine(indent + "    default:");
        sb.AppendLine(indent + "        throw new " + SX + "(\"Unknown union tag '\" + tag + \"' for '" + model.FullDisplay + "'. The peer speaks a newer protocol version.\");");
        sb.AppendLine(indent + "}");
    }

    private static void EmitWriteBody(GenType model, System.Text.StringBuilder sb, string indent, System.Collections.Generic.HashSet<ISymbol> emittedTypes)
    {
        var bitByOrder = new System.Collections.Generic.Dictionary<int, GenBitGroup>();
        foreach (var group in model.BitGroups)
        {
            bitByOrder[group.Order] = group;
        }

        var index = 0;
        while (index < model.Members.Count)
        {
            var member = model.Members[index];
            if (member.IsBitField)
            {
                var group = bitByOrder[member.Options.Order];
                EmitWriteBitGroup(group, sb, indent);
                while (index < model.Members.Count && model.Members[index].Options.Order == member.Options.Order)
                {
                    index++;
                }
            }
            else
            {
                EmitWriteMember(member, index, sb, indent, emittedTypes);
                index++;
            }
        }
    }

    private static void EmitWriteMember(GenMember member, int index, System.Text.StringBuilder sb, string indent, System.Collections.Generic.HashSet<ISymbol> emittedTypes)
    {
        if (member.When is not null)
        {
            sb.AppendLine(indent + "if (" + WhenConditionExpr(member, "this") + ")");
            sb.AppendLine(indent + "{");
            EmitWriteMemberCore(member, index, sb, indent + "    ", emittedTypes);
            sb.AppendLine(indent + "}");
            return;
        }

        EmitWriteMemberCore(member, index, sb, indent, emittedTypes);
    }

    private static void EmitWriteMemberCore(GenMember member, int index, System.Text.StringBuilder sb, string indent, System.Collections.Generic.HashSet<ISymbol> emittedTypes)
    {
        var v = "this.@" + member.Name;
        if (member.ConverterDisplay is not null)
        {
            sb.AppendLine(indent + SW + ".WriteConverted(s, " + v + ", " + EndianExpr(member) + ", typeof(" + member.ConverterDisplay + "), typeof(" + member.Facts.SelfDisplay + "), \"" + member.Name + "\");");
        }
        else if (member.ConverterName is not null)
        {
            sb.AppendLine(indent + SW + ".WriteConvertedNamed(s, " + v + ", " + EndianExpr(member) + ", \"" + EscapeLiteral(member.ConverterName) + "\", typeof(" + member.Facts.SelfDisplay + "), \"" + member.Name + "\", " + FieldAttributeExpr(member.Options) + ");");
        }
        else
        {
            switch (member.Facts.Kind)
            {
                case ScribeKind.Primitive:
                    sb.AppendLine(indent + WritePrimitiveExpr(member, v, "s") + ";");
                    break;
                case ScribeKind.String:
                    sb.AppendLine(indent + SW + ".WriteString(s, " + v + ", " + EndianExpr(member) + ", " + PrefixExpr(member) + ", " + member.Options.FixedLength + ", " + EncodingExpr(member) + ", " + WriteCountExpr(member, "this") + ", \"" + member.Name + "\");");
                    break;
                case ScribeKind.Bytes:
                    sb.AppendLine(indent + SW + ".WriteBytes(s, " + v + ", " + EndianExpr(member) + ", " + PrefixExpr(member) + ", " + member.Options.FixedLength + ", " + WriteCountExpr(member, "this") + ", \"" + member.Name + "\");");
                    break;
                case ScribeKind.Array:
                case ScribeKind.List:
                    EmitWriteCollection(member, index, sb, indent, emittedTypes);
                    break;
                case ScribeKind.Nested:
                    if (!member.MemberIsValueType)
                    {
                        sb.AppendLine(indent + "if (" + v + " is null) throw new " + SX + "(\"Member '" + member.Name + "' is null. Nested [ScribeSerializable] members must be non-null when serializing.\");");
                    }

                    if (IsEmitted(emittedTypes, member.Facts.SelfSymbol))
                    {
                        sb.AppendLine(indent + v + ".ScribeWriteTo(s);");
                    }
                    else
                    {
                        sb.AppendLine(indent + SS + ".Serialize(" + v + ", s);");
                    }
                    break;
            }
        }

        if (member.Options.PadAfter > 0)
        {
            sb.AppendLine(indent + SE + ".WritePadding(s, " + member.Options.PadAfter + ");");
        }
    }

    private static string WriteCountExpr(GenMember member, string receiver)
    {
        if (member.CountFrom is null)
        {
            return "-1";
        }

        return SW + ".ToCount(" + receiver + ".@" + member.CountFrom + ", \"" + member.Name + "\")";
    }

    private static string WritePrimitiveExpr(GenMember member, string value, string stream)
    {
        var e = EndianExpr(member);
        var f = FormatExpr(member);
        var label = "\"" + member.Name + "\"";
        if (member.Facts.IsEnum)
        {
            var cast = "(" + member.Facts.CodecDisplay + ")" + value;
            switch (member.CodecSymbol?.SpecialType)
            {
                case SpecialType.System_Byte: return stream + ".WriteUInt8(" + cast + ")";
                case SpecialType.System_SByte: return stream + ".WriteInt8(" + cast + ")";
                case SpecialType.System_Int16: return SE + ".WriteInt16(" + stream + ", " + cast + ", " + e + ")";
                case SpecialType.System_UInt16: return SE + ".WriteUInt16(" + stream + ", " + cast + ", " + e + ")";
                case SpecialType.System_Int32: return SW + ".WriteInt32(" + stream + ", " + cast + ", " + e + ", " + f + ", " + label + ")";
                case SpecialType.System_UInt32: return SW + ".WriteUInt32(" + stream + ", " + cast + ", " + e + ", " + f + ", " + label + ")";
                case SpecialType.System_Int64: return SW + ".WriteInt64(" + stream + ", " + cast + ", " + e + ", " + f + ", " + label + ")";
                default: return SW + ".WriteUInt64(" + stream + ", " + cast + ", " + e + ", " + f + ", " + label + ")";
            }
        }

        switch (member.PrimitiveId)
        {
            case "bool": return SE + ".WriteBoolean(" + stream + ", " + value + ")";
            case "char": return SE + ".WriteUInt16(" + stream + ", " + value + ", " + e + ")";
            case "sbyte": return stream + ".WriteInt8(" + value + ")";
            case "byte": return stream + ".WriteUInt8(" + value + ")";
            case "short": return SE + ".WriteInt16(" + stream + ", " + value + ", " + e + ")";
            case "ushort": return SE + ".WriteUInt16(" + stream + ", " + value + ", " + e + ")";
            case "int": return SW + ".WriteInt32(" + stream + ", " + value + ", " + e + ", " + f + ", " + label + ")";
            case "uint": return SW + ".WriteUInt32(" + stream + ", " + value + ", " + e + ", " + f + ", " + label + ")";
            case "long": return SW + ".WriteInt64(" + stream + ", " + value + ", " + e + ", " + f + ", " + label + ")";
            case "ulong": return SW + ".WriteUInt64(" + stream + ", " + value + ", " + e + ", " + f + ", " + label + ")";
            case "float": return SE + ".WriteSingle(" + stream + ", " + value + ", " + e + ")";
            case "double": return SE + ".WriteDouble(" + stream + ", " + value + ", " + e + ")";
            case "half": return SE + ".WriteHalf(" + stream + ", " + value + ", " + e + ")";
            case "guid": return SE + ".WriteGuid(" + stream + ", " + value + ")";
            case "datetime": return SE + ".WriteDateTimeUtc(" + stream + ", " + value + ", " + e + ")";
            case "timespan": return SE + ".WriteInt64(" + stream + ", " + value + ".Ticks, " + e + ")";
            case "datetimeoffset": return SW + ".WriteDateTimeOffset(" + stream + ", " + value + ", " + e + ")";
            default: return SW + ".WriteDecimal(" + stream + ", " + value + ", " + e + ")";
        }
    }

    // Bulk element method names on ScribeWire (Default-format fixed-size
    // primitive elements), or null when the per-element loop must be used.
    private static string? BulkArrayMethod(GenMember member, TypeFacts element, bool read)
    {
        if (element.Kind != ScribeKind.Primitive || element.IsEnum || member.Options.Format != 0)
        {
            return null;
        }

        var prefix = read ? "Read" : "Write";
        switch (member.ElementPrimitiveId)
        {
            case "int": return prefix + "Int32Array";
            case "uint": return prefix + "UInt32Array";
            case "long": return prefix + "Int64Array";
            case "ulong": return prefix + "UInt64Array";
            case "short": return prefix + "Int16Array";
            case "ushort": return prefix + "UInt16Array";
            case "float": return prefix + "SingleArray";
            case "double": return prefix + "DoubleArray";
            case "bool": return prefix + "BooleanArray";
            case "sbyte": return prefix + "SByteArray";
            case "byte": return read ? "ReadByteElements" : "WriteByteElements";
            default: return null;
        }
    }

    private static void EmitWriteCollection(GenMember member, int index, System.Text.StringBuilder sb, string indent, System.Collections.Generic.HashSet<ISymbol> emittedTypes)
    {
        var isArray = member.Facts.Kind == ScribeKind.Array;
        var element = member.Facts.Element;
        if (element is null)
        {
            return;
        }

        var itemType = element.SelfDisplay;
        sb.AppendLine(indent + "{");
        var inner = indent + "    ";
        sb.AppendLine(inner + "var __m" + index + " = this.@" + member.Name + ";");
        if (isArray)
        {
            sb.AppendLine(inner + "if (__m" + index + " is null) __m" + index + " = global::System.Array.Empty<" + itemType + ">();");
        }
        else
        {
            sb.AppendLine(inner + "if (__m" + index + " is null) __m" + index + " = new global::System.Collections.Generic.List<" + itemType + ">();");
        }

        var len = "__m" + index + (isArray ? ".Length" : ".Count");
        if (member.Options.FixedLength > 0)
        {
            sb.AppendLine(inner + "if (" + len + " != " + member.Options.FixedLength + ") throw new " + SX + "(\"Member '" + member.Name + "' expects exactly " + member.Options.FixedLength + " elements but has \" + " + len + " + \".\");");
        }
        else if (member.CountFrom is not null)
        {
            sb.AppendLine(inner + "int __c" + index + " = " + SW + ".ToCount(this.@" + member.CountFrom + ", \"" + member.Name + "\");");
            sb.AppendLine(inner + "if (" + len + " != __c" + index + ") throw new " + SX + "(\"Member '" + member.Name + "' has \" + " + len + " + \" elements but count source '" + member.CountFrom + "' declares \" + __c" + index + " + \".\");");
        }
        else
        {
            sb.AppendLine(inner + SW + ".WriteCountPrefix(s, " + len + ", " + PrefixExpr(member) + ", " + EndianExpr(member) + ", \"" + member.Name + "\");");
        }

        var bulkWriteMethod = BulkArrayMethod(member, element, read: false);
        if (bulkWriteMethod is not null)
        {
            var spanExpr = isArray
                ? "__m" + index
                : "global::System.Runtime.InteropServices.CollectionsMarshal.AsSpan(__m" + index + ")";
            var endianArg = bulkWriteMethod == "WriteBooleanArray" || bulkWriteMethod == "WriteSByteArray" || bulkWriteMethod == "WriteByteElements"
                ? string.Empty
                : ", " + EndianExpr(member);
            sb.AppendLine(inner + SW + "." + bulkWriteMethod + "(s, " + spanExpr + endianArg + ");");
        }
        else
        {
            sb.AppendLine(inner + "foreach (var __e" + index + " in __m" + index + ")");
            sb.AppendLine(inner + "{");
            var body = inner + "    ";
            if (element.Kind == ScribeKind.String)
            {
                sb.AppendLine(body + SW + ".WriteStringElement(s, __e" + index + ", " + EndianExpr(member) + ", " + PrefixExpr(member) + ", " + EncodingExpr(member) + ", \"" + member.Name + "\");");
            }
            else if (element.Kind == ScribeKind.Nested)
            {
                if (!member.ElementIsValueType)
                {
                    sb.AppendLine(body + "if (__e" + index + " is null) throw new " + SX + "(\"Member '" + member.Name + "' contains a null element. Nested elements must be non-null when serializing.\");");
                }

                if (IsEmitted(emittedTypes, element.SelfSymbol))
                {
                    sb.AppendLine(body + "__e" + index + ".ScribeWriteTo(s);");
                }
                else
                {
                    sb.AppendLine(body + SS + ".Serialize(__e" + index + ", s);");
                }
            }
            else
            {
                sb.AppendLine(body + WriteElementPrimitiveExpr(member, element, "__e" + index, "s") + ";");
            }

            sb.AppendLine(inner + "}");
        }

        sb.AppendLine(indent + "}");
    }

    private static string WriteElementPrimitiveExpr(GenMember member, TypeFacts element, string value, string stream)
    {
        var e = EndianExpr(member);
        var f = FormatExpr(member);
        var label = "\"" + member.Name + "\"";
        var primitiveId = member.ElementPrimitiveId;
        if (element.IsEnum)
        {
            var cast = "(" + element.CodecDisplay + ")" + value;
            switch (PrimitiveIdFromDisplay(element.CodecDisplay, false))
            {
                case "int": return SW + ".WriteInt32(" + stream + ", " + cast + ", " + e + ", " + f + ", " + label + ")";
                case "uint": return SW + ".WriteUInt32(" + stream + ", " + cast + ", " + e + ", " + f + ", " + label + ")";
                case "long": return SW + ".WriteInt64(" + stream + ", " + cast + ", " + e + ", " + f + ", " + label + ")";
                case "ulong": return SW + ".WriteUInt64(" + stream + ", " + cast + ", " + e + ", " + f + ", " + label + ")";
                case "short": return SE + ".WriteInt16(" + stream + ", " + cast + ", " + e + ")";
                case "ushort": return SE + ".WriteUInt16(" + stream + ", " + cast + ", " + e + ")";
                case "sbyte": return stream + ".WriteInt8(" + cast + ")";
                default: return stream + ".WriteUInt8(" + cast + ")";
            }
        }

        switch (primitiveId)
        {
            case "bool": return SE + ".WriteBoolean(" + stream + ", " + value + ")";
            case "char": return SE + ".WriteUInt16(" + stream + ", " + value + ", " + e + ")";
            case "sbyte": return stream + ".WriteInt8(" + value + ")";
            case "byte": return stream + ".WriteUInt8(" + value + ")";
            case "short": return SE + ".WriteInt16(" + stream + ", " + value + ", " + e + ")";
            case "ushort": return SE + ".WriteUInt16(" + stream + ", " + value + ", " + e + ")";
            case "int": return SW + ".WriteInt32(" + stream + ", " + value + ", " + e + ", " + f + ", " + label + ")";
            case "uint": return SW + ".WriteUInt32(" + stream + ", " + value + ", " + e + ", " + f + ", " + label + ")";
            case "long": return SW + ".WriteInt64(" + stream + ", " + value + ", " + e + ", " + f + ", " + label + ")";
            case "ulong": return SW + ".WriteUInt64(" + stream + ", " + value + ", " + e + ", " + f + ", " + label + ")";
            case "float": return SE + ".WriteSingle(" + stream + ", " + value + ", " + e + ")";
            case "double": return SE + ".WriteDouble(" + stream + ", " + value + ", " + e + ")";
            case "half": return SE + ".WriteHalf(" + stream + ", " + value + ", " + e + ")";
            case "guid": return SE + ".WriteGuid(" + stream + ", " + value + ")";
            case "datetime": return SE + ".WriteDateTimeUtc(" + stream + ", " + value + ", " + e + ")";
            case "timespan": return SE + ".WriteInt64(" + stream + ", " + value + ".Ticks, " + e + ")";
            case "datetimeoffset": return SW + ".WriteDateTimeOffset(" + stream + ", " + value + ", " + e + ")";
            default: return SW + ".WriteDecimal(" + stream + ", " + value + ", " + e + ")";
        }
    }

    private static void EmitWriteBitGroup(GenBitGroup group, System.Text.StringBuilder sb, string indent)
    {
        sb.AppendLine(indent + "{");
        var inner = indent + "    ";
        sb.AppendLine(inner + "ulong __g" + group.Order + " = 0UL;");
        foreach (var member in group.Members)
        {
            var isEnum = member.Facts.IsEnum ? "true" : "false";
            sb.AppendLine(inner + "__g" + group.Order + " |= " + SW + ".EncodeBits(this.@" + member.Name + ", typeof(" + member.Facts.CodecDisplay + "), " + isEnum + ", " + member.Options.BitWidth + ", \"" + member.Name + "\") << " + member.Options.BitOffset + ";");
        }

        sb.AppendLine(inner + SW + ".WriteBitUnit(s, __g" + group.Order + ", " + group.StorageBits + ", " + EndianExpr(group) + ");");
        sb.AppendLine(indent + "}");
    }

    private static void EmitReadBody(GenType model, System.Text.StringBuilder sb, string indent, System.Collections.Generic.HashSet<ISymbol> emittedTypes)
    {
        sb.AppendLine(indent + "options ??= " + SO + ".Default;");
        sb.AppendLine(indent + SW + ".EnterDepth(options, 0, \"" + model.FullDisplay + "\");");
        sb.AppendLine(indent + "var __result = new " + model.Name + "();");

        var bitByOrder = new System.Collections.Generic.Dictionary<int, GenBitGroup>();
        foreach (var group in model.BitGroups)
        {
            bitByOrder[group.Order] = group;
        }

        var index = 0;
        while (index < model.Members.Count)
        {
            var member = model.Members[index];
            if (member.IsBitField)
            {
                var group = bitByOrder[member.Options.Order];
                EmitReadBitGroup(group, sb, indent);
                while (index < model.Members.Count && model.Members[index].Options.Order == member.Options.Order)
                {
                    index++;
                }
            }
            else
            {
                if (member.Options.Optional)
                {
                    sb.AppendLine(indent + "if (s is " + ISC + " __o" + index + " && __o" + index + ".Remaining == 0) { goto __scribe_done; }");
                }

                EmitReadMember(member, index, sb, indent, emittedTypes);
                index++;
            }
        }

        if (model.HasOptional)
        {
            sb.AppendLine(indent + "__scribe_done: ;");
        }

        sb.AppendLine(indent + "return __result;");
    }

    private static void EmitReadMember(GenMember member, int index, System.Text.StringBuilder sb, string indent, System.Collections.Generic.HashSet<ISymbol> emittedTypes)
    {
        if (member.When is not null)
        {
            var target = "__result.@" + member.Name;
            sb.AppendLine(indent + "if (" + WhenConditionExpr(member, "__result") + ")");
            sb.AppendLine(indent + "{");
            EmitReadMemberCore(member, index, sb, indent + "    ", emittedTypes);
            sb.AppendLine(indent + "}");
            sb.AppendLine(indent + "else");
            sb.AppendLine(indent + "{");
            sb.AppendLine(indent + "    " + target + " = default!;");
            sb.AppendLine(indent + "}");
            return;
        }

        EmitReadMemberCore(member, index, sb, indent, emittedTypes);
    }

    private static void EmitReadMemberCore(GenMember member, int index, System.Text.StringBuilder sb, string indent, System.Collections.Generic.HashSet<ISymbol> emittedTypes)
    {
        var target = "__result.@" + member.Name;
        if (member.ConverterDisplay is not null)
        {
            sb.AppendLine(indent + target + " = (" + member.Facts.SelfDisplay + ")" + SW + ".ReadConverted(s, " + EndianExpr(member) + ", typeof(" + member.ConverterDisplay + "), typeof(" + member.Facts.SelfDisplay + "), \"" + member.Name + "\")!;");
        }
        else if (member.ConverterName is not null)
        {
            sb.AppendLine(indent + target + " = (" + member.Facts.SelfDisplay + ")" + SW + ".ReadConvertedNamed(s, " + EndianExpr(member) + ", \"" + EscapeLiteral(member.ConverterName) + "\", typeof(" + member.Facts.SelfDisplay + "), \"" + member.Name + "\", " + FieldAttributeExpr(member.Options) + ")!;");
        }
        else
        {
            switch (member.Facts.Kind)
            {
                case ScribeKind.Primitive:
                    sb.AppendLine(indent + target + " = " + ReadPrimitiveExpr(member, "s") + ";");
                    break;
                case ScribeKind.String:
                    sb.AppendLine(indent + target + " = " + SW + ".ReadString(s, " + EndianExpr(member) + ", " + PrefixExpr(member) + ", " + member.Options.FixedLength + ", " + EncodingExpr(member) + ", options, " + ReadCountExpr(member, "__result") + ", \"" + member.Name + "\");");
                    break;
                case ScribeKind.Bytes:
                    sb.AppendLine(indent + target + " = " + SW + ".ReadBytes(s, " + EndianExpr(member) + ", " + PrefixExpr(member) + ", " + member.Options.FixedLength + ", options, " + ReadCountExpr(member, "__result") + ", \"" + member.Name + "\");");
                    break;
                case ScribeKind.Array:
                case ScribeKind.List:
                    EmitReadCollection(member, index, sb, indent, emittedTypes);
                    break;
                case ScribeKind.Nested:
                    if (IsEmitted(emittedTypes, member.Facts.SelfSymbol))
                    {
                        sb.AppendLine(indent + target + " = " + member.Facts.SelfDisplay + ".ScribeReadFrom(s, options);");
                    }
                    else
                    {
                        sb.AppendLine(indent + target + " = " + SS + ".Deserialize<" + member.Facts.SelfDisplay + ">(s, options);");
                    }
                    break;
            }
        }

        if (member.Options.PadAfter > 0)
        {
            sb.AppendLine(indent + SE + ".SkipBytes(s, " + member.Options.PadAfter + ");");
        }
    }

    private static string ReadCountExpr(GenMember member, string receiver)
    {
        if (member.CountFrom is null)
        {
            return "-1";
        }

        return SW + ".ToCount(" + receiver + ".@" + member.CountFrom + ", \"" + member.Name + "\")";
    }

    private static string ReadPrimitiveExpr(GenMember member, string stream)
    {
        var e = EndianExpr(member);
        var f = FormatExpr(member);
        if (member.Facts.IsEnum)
        {
            var read = ReadCodecExpr(member, stream);
            return "(" + member.Facts.SelfDisplay + ")(" + read + ")";
        }

        switch (member.PrimitiveId)
        {
            case "bool": return SE + ".ReadBoolean(" + stream + ")";
            case "char": return "(char)" + SE + ".ReadUInt16(" + stream + ", " + e + ")";
            case "sbyte": return stream + ".ReadInt8()";
            case "byte": return stream + ".ReadUInt8()";
            case "short": return SE + ".ReadInt16(" + stream + ", " + e + ")";
            case "ushort": return SE + ".ReadUInt16(" + stream + ", " + e + ")";
            case "int": return SW + ".ReadInt32(" + stream + ", " + e + ", " + f + ")";
            case "uint": return SW + ".ReadUInt32(" + stream + ", " + e + ", " + f + ")";
            case "long": return SW + ".ReadInt64(" + stream + ", " + e + ", " + f + ")";
            case "ulong": return SW + ".ReadUInt64(" + stream + ", " + e + ", " + f + ")";
            case "float": return SE + ".ReadSingle(" + stream + ", " + e + ")";
            case "double": return SE + ".ReadDouble(" + stream + ", " + e + ")";
            case "half": return SE + ".ReadHalf(" + stream + ", " + e + ")";
            case "guid": return SE + ".ReadGuid(" + stream + ")";
            case "datetime": return SE + ".ReadDateTimeUtc(" + stream + ", " + e + ")";
            case "timespan": return "new global::System.TimeSpan(" + SE + ".ReadInt64(" + stream + ", " + e + "))";
            case "datetimeoffset": return SW + ".ReadDateTimeOffset(" + stream + ", " + e + ")";
            default: return SW + ".ReadDecimal(" + stream + ", " + e + ")";
        }
    }

    private static string ReadCodecExpr(GenMember member, string stream)
    {
        var e = EndianExpr(member);
        var f = FormatExpr(member);
        switch (member.CodecSymbol?.SpecialType)
        {
            case SpecialType.System_Byte: return stream + ".ReadUInt8()";
            case SpecialType.System_SByte: return stream + ".ReadInt8()";
            case SpecialType.System_Int16: return SE + ".ReadInt16(" + stream + ", " + e + ")";
            case SpecialType.System_UInt16: return SE + ".ReadUInt16(" + stream + ", " + e + ")";
            case SpecialType.System_Int32: return SW + ".ReadInt32(" + stream + ", " + e + ", " + f + ")";
            case SpecialType.System_UInt32: return SW + ".ReadUInt32(" + stream + ", " + e + ", " + f + ")";
            case SpecialType.System_Int64: return SW + ".ReadInt64(" + stream + ", " + e + ", " + f + ")";
            default: return SW + ".ReadUInt64(" + stream + ", " + e + ", " + f + ")";
        }
    }

    private static void EmitReadCollection(GenMember member, int index, System.Text.StringBuilder sb, string indent, System.Collections.Generic.HashSet<ISymbol> emittedTypes)
    {
        var isArray = member.Facts.Kind == ScribeKind.Array;
        var element = member.Facts.Element;
        if (element is null)
        {
            return;
        }

        var itemType = element.SelfDisplay;
        if (member.Options.FixedLength > 0)
        {
            sb.AppendLine(indent + "int __c" + index + " = " + member.Options.FixedLength + ";");
            sb.AppendLine(indent + SW + ".CheckLengthLimit(__c" + index + ", options, \"" + member.Name + "\");");
        }
        else if (member.CountFrom is not null)
        {
            sb.AppendLine(indent + "int __c" + index + " = " + SW + ".ToCount(__result.@" + member.CountFrom + ", \"" + member.Name + "\");");
            sb.AppendLine(indent + SW + ".CheckLengthLimit(__c" + index + ", options, \"" + member.Name + "\");");
        }
        else
        {
            sb.AppendLine(indent + "int __c" + index + " = " + SW + ".ReadCountPrefix(s, " + PrefixExpr(member) + ", " + EndianExpr(member) + ", options, \"" + member.Name + "\");");
        }

        var bulkReadMethod = BulkArrayMethod(member, element, read: true);
        if (bulkReadMethod is not null)
        {
            var endianArg = bulkReadMethod == "ReadBooleanArray" || bulkReadMethod == "ReadSByteArray" || bulkReadMethod == "ReadByteElements"
                ? string.Empty
                : ", " + EndianExpr(member);
            if (isArray)
            {
                sb.AppendLine(indent + "__result.@" + member.Name + " = " + SW + "." + bulkReadMethod + "(s, __c" + index + endianArg + ");");
            }
            else
            {
                sb.AppendLine(indent + "__result.@" + member.Name + " = new global::System.Collections.Generic.List<" + itemType + ">(" + SW + "." + bulkReadMethod + "(s, __c" + index + endianArg + "));");
            }
        }
        else if (isArray)
        {
            sb.AppendLine(indent + "var __a" + index + " = new " + itemType + "[__c" + index + "];");
            sb.AppendLine(indent + "for (int __i" + index + " = 0; __i" + index + " < __c" + index + "; __i" + index + "++)");
            sb.AppendLine(indent + "{");
            sb.AppendLine(indent + "    __a" + index + "[__i" + index + "] = " + ReadElementExpr(member, element, "s", emittedTypes) + ";");
            sb.AppendLine(indent + "}");
            sb.AppendLine(indent + "__result.@" + member.Name + " = __a" + index + ";");
        }
        else
        {
            sb.AppendLine(indent + "var __l" + index + " = new global::System.Collections.Generic.List<" + itemType + ">(__c" + index + ");");
            sb.AppendLine(indent + "for (int __i" + index + " = 0; __i" + index + " < __c" + index + "; __i" + index + "++)");
            sb.AppendLine(indent + "{");
            sb.AppendLine(indent + "    __l" + index + ".Add(" + ReadElementExpr(member, element, "s", emittedTypes) + ");");
            sb.AppendLine(indent + "}");
            sb.AppendLine(indent + "__result.@" + member.Name + " = __l" + index + ";");
        }
    }

    private static string ReadElementExpr(GenMember member, TypeFacts element, string stream, System.Collections.Generic.HashSet<ISymbol> emittedTypes)
    {
        var e = EndianExpr(member);
        if (element.Kind == ScribeKind.String)
        {
            return SW + ".ReadStringElement(" + stream + ", " + e + ", " + PrefixExpr(member) + ", " + EncodingExpr(member) + ", options, \"" + member.Name + "\")";
        }

        if (element.Kind == ScribeKind.Nested)
        {
            return IsEmitted(emittedTypes, element.SelfSymbol)
                ? element.SelfDisplay + ".ScribeReadFrom(" + stream + ", options)"
                : SS + ".Deserialize<" + element.SelfDisplay + ">(" + stream + ", options)";
        }

        var primitiveId = member.ElementPrimitiveId;
        var f = FormatExpr(member);
        if (element.IsEnum)
        {
            string read;
            switch (PrimitiveIdFromDisplay(element.CodecDisplay, false))
            {
                case "int": read = SW + ".ReadInt32(" + stream + ", " + e + ", " + f + ")"; break;
                case "uint": read = SW + ".ReadUInt32(" + stream + ", " + e + ", " + f + ")"; break;
                case "long": read = SW + ".ReadInt64(" + stream + ", " + e + ", " + f + ")"; break;
                case "ulong": read = SW + ".ReadUInt64(" + stream + ", " + e + ", " + f + ")"; break;
                case "short": read = SE + ".ReadInt16(" + stream + ", " + e + ")"; break;
                case "ushort": read = SE + ".ReadUInt16(" + stream + ", " + e + ")"; break;
                case "sbyte": read = stream + ".ReadInt8()"; break;
                default: read = stream + ".ReadUInt8()"; break;
            }

            return "(" + element.SelfDisplay + ")(" + read + ")";
        }

        switch (primitiveId)
        {
            case "bool": return SE + ".ReadBoolean(" + stream + ")";
            case "char": return "(char)" + SE + ".ReadUInt16(" + stream + ", " + e + ")";
            case "sbyte": return stream + ".ReadInt8()";
            case "byte": return stream + ".ReadUInt8()";
            case "short": return SE + ".ReadInt16(" + stream + ", " + e + ")";
            case "ushort": return SE + ".ReadUInt16(" + stream + ", " + e + ")";
            case "int": return SW + ".ReadInt32(" + stream + ", " + e + ", " + f + ")";
            case "uint": return SW + ".ReadUInt32(" + stream + ", " + e + ", " + f + ")";
            case "long": return SW + ".ReadInt64(" + stream + ", " + e + ", " + f + ")";
            case "ulong": return SW + ".ReadUInt64(" + stream + ", " + e + ", " + f + ")";
            case "float": return SE + ".ReadSingle(" + stream + ", " + e + ")";
            case "double": return SE + ".ReadDouble(" + stream + ", " + e + ")";
            case "half": return SE + ".ReadHalf(" + stream + ", " + e + ")";
            case "guid": return SE + ".ReadGuid(" + stream + ")";
            case "datetime": return SE + ".ReadDateTimeUtc(" + stream + ", " + e + ")";
            case "timespan": return "new global::System.TimeSpan(" + SE + ".ReadInt64(" + stream + ", " + e + "))";
            case "datetimeoffset": return SW + ".ReadDateTimeOffset(" + stream + ", " + e + ")";
            default: return SW + ".ReadDecimal(" + stream + ", " + e + ")";
        }
    }

    private static void EmitReadBitGroup(GenBitGroup group, System.Text.StringBuilder sb, string indent)
    {
        sb.AppendLine(indent + "{");
        var inner = indent + "    ";
        sb.AppendLine(inner + "ulong __p" + group.Order + " = " + SW + ".ReadBitUnit(s, " + group.StorageBits + ", " + EndianExpr(group) + ");");
        foreach (var member in group.Members)
        {
            var isEnum = member.Facts.IsEnum ? "true" : "false";
            sb.AppendLine(inner + "__result.@" + member.Name + " = (" + member.Facts.SelfDisplay + ")" + SW + ".DecodeBits(__p" + group.Order + ", " + member.Options.BitOffset + ", " + member.Options.BitWidth + ", typeof(" + member.Facts.CodecDisplay + "), " + isEnum + ", typeof(" + member.Facts.SelfDisplay + "), \"" + member.Name + "\");");
        }

        sb.AppendLine(indent + "}");
    }
}
