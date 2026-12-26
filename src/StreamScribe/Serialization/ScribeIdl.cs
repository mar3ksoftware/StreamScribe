using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using StreamScribe.Stream.Generic;

namespace StreamScribe.Serialization;

/// <summary>
/// Parses the StreamScribe schema IDL (a small text format) into model
/// descriptors and can materialize them as real CLR types carrying the usual
/// <see cref="ScribeSerializableAttribute"/>/<see cref="ScribeFieldAttribute"/>
/// annotations, so every existing schema generator and the reflection
/// serializer work on IDL-defined models.
/// </summary>
/// <remarks>
/// <para>
/// Grammar (see <c>docs/SCHEMA-IDL.md</c> in the repository for the full
/// reference): declarations are <c>enum Name : underlying { A = 1, B = 2 }</c>,
/// <c>model Name { order: type name (options); ... }</c> and
/// <c>union Name { tag: CaseModel; ... }</c>. Semicolons are optional, <c>#</c>
/// starts a line comment. Field types are the scalar names (<c>bool</c>,
/// <c>byte</c>, <c>sbyte</c>, <c>short</c>, <c>ushort</c>, <c>int</c>, <c>uint</c>,
/// <c>long</c>, <c>ulong</c>, <c>float</c>, <c>double</c>, <c>half</c>, <c>char</c>,
/// <c>string</c>, <c>bytes</c>, <c>guid</c>, <c>datetime</c>, <c>timespan</c>,
/// <c>datetimeoffset</c>, <c>decimal</c>; <c>int32</c>-style aliases also
/// accepted), a declared enum/model/union name, <c>T[]</c> for arrays or
/// <c>list&lt;T&gt;</c> for lists. Field options mirror
/// <see cref="ScribeFieldAttribute"/> properties: <c>format</c>, <c>endian</c>
/// (<c>little</c>/<c>big</c>), <c>prefix</c>, <c>encoding</c>, <c>fixedLength</c>,
/// <c>countFrom</c>, <c>when</c> (quoted), <c>optional</c>, <c>padAfter</c>,
/// <c>bitOffset</c>, <c>bitWidth</c>.
/// </para>
/// <para>
/// All parse and validation failures throw <see cref="ScribeSerializationException"/>
/// with the line number in the message. <see cref="EmitTypes"/> materializes
/// types in a fresh dynamic assembly per call (ephemeral; meant for tooling,
/// CLI code generation and tests, not for long-lived application models —
/// prefer hand-written annotated classes in shipped code).
/// </para>
/// </remarks>
public static class ScribeIdl
{
    private static readonly Dictionary<string, Type> ScalarTypes = new Dictionary<string, Type>(StringComparer.Ordinal)
    {
        ["bool"] = typeof(bool),
        ["byte"] = typeof(byte),
        ["sbyte"] = typeof(sbyte),
        ["short"] = typeof(short),
        ["int16"] = typeof(short),
        ["ushort"] = typeof(ushort),
        ["uint16"] = typeof(ushort),
        ["int"] = typeof(int),
        ["int32"] = typeof(int),
        ["uint"] = typeof(uint),
        ["uint32"] = typeof(uint),
        ["long"] = typeof(long),
        ["int64"] = typeof(long),
        ["ulong"] = typeof(ulong),
        ["uint64"] = typeof(ulong),
        ["float"] = typeof(float),
        ["double"] = typeof(double),
#if !STREAMSCRIBE_NETSTANDARD21
        ["half"] = typeof(Half),
#endif
        ["char"] = typeof(char),
        ["string"] = typeof(string),
        ["guid"] = typeof(Guid),
        ["datetime"] = typeof(DateTime),
        ["timespan"] = typeof(TimeSpan),
        ["datetimeoffset"] = typeof(DateTimeOffset),
        ["decimal"] = typeof(decimal),
    };

    private static readonly HashSet<string> IntegralScalars = new HashSet<string>(StringComparer.Ordinal)
    {
        "byte", "sbyte", "short", "int16", "ushort", "uint16", "int", "int32", "uint", "uint32", "long", "int64", "ulong", "uint64",
    };

    /// <summary>Parses IDL text into a validated document descriptor.</summary>
    /// <param name="text">The IDL source text.</param>
    /// <returns>The parsed document (declarations in source order per kind).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <c>null</c>.</exception>
    /// <exception cref="ScribeSerializationException">Syntax error, unknown type or option, duplicate declaration/order, or invalid enum/union shape. Messages carry the line number.</exception>
    public static ScribeIdlDocument Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var parser = new Parser(Tokenize(text));
        return parser.ParseDocument();
    }

    /// <summary>
    /// Materializes every declared enum, model and union as a CLR type in a
    /// fresh dynamic assembly, annotated exactly as if hand-written.
    /// </summary>
    /// <remarks>Union cases are also registered with the planner keyed by the emitted union type: .NET cannot load a dynamically emitted assembly by name, so materializing case attributes from metadata would fail — the emitted attributes are still present for metadata readers.</remarks>
    /// <param name="document">A document produced by <see cref="Parse"/>.</param>
    /// <returns>The created types in declaration order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is <c>null</c>.</exception>
    /// <exception cref="ScribeSerializationException">The document is inconsistent (unknown names, a model used as case of two unions).</exception>
    public static IReadOnlyList<Type> EmitTypes(ScribeIdlDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("StreamScribe.Idl.Models"), AssemblyBuilderAccess.Run);
        var module = assembly.DefineDynamicModule("Main");

        var unionOfModel = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var union in document.Unions)
        {
            foreach (var unionCase in union.Cases)
            {
                if (unionOfModel.TryGetValue(unionCase.TypeName, out var existing))
                {
                    throw new ScribeSerializationException($"IDL model '{unionCase.TypeName}' is a case of both '{existing}' and '{union.Name}'.");
                }

                unionOfModel[unionCase.TypeName] = union.Name;
            }
        }

        var builders = new Dictionary<string, TypeBuilder>(StringComparer.Ordinal);
        var enumBuilders = new Dictionary<string, EnumBuilder>(StringComparer.Ordinal);

        foreach (var union in document.Unions)
        {
            builders[union.Name] = module.DefineType(
                union.Name,
                TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Abstract | TypeAttributes.AnsiClass,
                typeof(object));
        }

        foreach (var model in document.Models)
        {
            var parent = unionOfModel.TryGetValue(model.Name, out var unionName) ? builders[unionName] : typeof(object);
            builders[model.Name] = module.DefineType(
                model.Name,
                TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Sealed | TypeAttributes.AnsiClass,
                parent);
        }

        foreach (var enumDecl in document.Enums)
        {
            var underlying = ScalarTypes[enumDecl.Underlying];
            enumBuilders[enumDecl.Name] = module.DefineEnum(enumDecl.Name, TypeAttributes.Public, underlying);
        }

        Type Resolve(string typeName)
        {
            if (typeName == "bytes")
            {
                return typeof(byte[]);
            }

            if (ScalarTypes.TryGetValue(typeName, out var scalar))
            {
                return scalar;
            }

            if (builders.TryGetValue(typeName, out var builder))
            {
                return builder;
            }

            if (enumBuilders.TryGetValue(typeName, out var enumBuilder))
            {
                return enumBuilder;
            }

            throw new ScribeSerializationException($"IDL type '{typeName}' is not declared.");
        }

        Type ResolveFieldType(ScribeIdlField field)
        {
            var element = Resolve(field.TypeName);
            if (!field.IsCollection)
            {
                return element;
            }

            return field.IsList ? typeof(List<>).MakeGenericType(element) : element.MakeArrayType();
        }

        var serializableCtor = typeof(ScribeSerializableAttribute).GetConstructor(Type.EmptyTypes)!;
        foreach (var union in document.Unions)
        {
            var builder = builders[union.Name];
            builder.SetCustomAttribute(new CustomAttributeBuilder(serializableCtor, Array.Empty<object>()));
            var caseCtor = typeof(ScribeUnionCaseAttribute).GetConstructor([typeof(int), typeof(Type)])!;
            foreach (var unionCase in union.Cases)
            {
                builder.SetCustomAttribute(new CustomAttributeBuilder(
                    caseCtor,
                    new object[] { unionCase.Tag, builders[unionCase.TypeName] }));
            }
        }

        var fieldCtor = typeof(ScribeFieldAttribute).GetConstructor([typeof(int)])!;
        foreach (var model in document.Models)
        {
            var builder = builders[model.Name];
            builder.SetCustomAttribute(new CustomAttributeBuilder(serializableCtor, Array.Empty<object>()));
            foreach (var field in model.Fields)
            {
                var fieldBuilder = builder.DefineField(field.Name, ResolveFieldType(field), FieldAttributes.Public);
                var namedProps = new List<PropertyInfo>();
                var namedValues = new List<object?>();
                foreach (var option in field.Options)
                {
                    AddNamedOption(option, namedProps, namedValues);
                }

                fieldBuilder.SetCustomAttribute(new CustomAttributeBuilder(
                    fieldCtor,
                    new object[] { field.Order },
                    namedProps.ToArray(),
                    namedValues.ToArray()));
            }
        }

        foreach (var enumDecl in document.Enums)
        {
            var underlying = ScalarTypes[enumDecl.Underlying];
            var enumBuilder = enumBuilders[enumDecl.Name];
            foreach (var (valueName, value) in enumDecl.Values)
            {
                object boxed;
                try
                {
                    boxed = underlying == typeof(ulong)
                        ? Convert.ChangeType(ulong.Parse(value, CultureInfo.InvariantCulture), underlying, CultureInfo.InvariantCulture)
                        : Convert.ChangeType(long.Parse(value, CultureInfo.InvariantCulture), underlying, CultureInfo.InvariantCulture);
                }
                catch (Exception ex) when (ex is FormatException or OverflowException)
                {
                    throw new ScribeSerializationException($"IDL enum '{enumDecl.Name}' value '{valueName} = {value}' does not fit '{enumDecl.Underlying}'.", ex);
                }

                enumBuilder.DefineLiteral(valueName, boxed);
            }
        }

        var created = new Dictionary<string, Type>(StringComparer.Ordinal);
        foreach (var enumDecl in document.Enums)
        {
            created[enumDecl.Name] = CreateEnumType(enumBuilders[enumDecl.Name]);
        }

        foreach (var union in document.Unions)
        {
            created[union.Name] = builders[union.Name].CreateType()!;
        }

        foreach (var model in document.Models)
        {
            created[model.Name] = builders[model.Name].CreateType()!;
        }

        // Materializing [ScribeUnionCase] attributes on dynamically emitted
        // types would make the runtime try to load the emit assembly by
        // name, which .NET does not support; the planner reads emitted union
        // cases from this registry instead (the attributes are still emitted
        // for metadata readers).
        foreach (var union in document.Unions)
        {
            ScribeTypePlan.RegisterEmittedUnionCases(
                created[union.Name],
                union.Cases.Select(unionCase => (unionCase.Tag, created[unionCase.TypeName])).ToList());
        }

        var result = new List<Type>(document.DeclarationOrder.Count);
        foreach (var name in document.DeclarationOrder)
        {
            result.Add(created[name]);
        }

        return result;
    }

    private static Type CreateEnumType(EnumBuilder enumBuilder)
    {
#if STREAMSCRIBE_NETSTANDARD21
        // The netstandard2.1 reference assembly declares EnumBuilder without
        // CreateType (and not derived from TypeBuilder), but every runtime
        // implementation (Mono/Unity, .NET Core) provides it — resolve it
        // through reflection so this TFM compiles against the reference.
        var createType = enumBuilder.GetType().GetMethod("CreateType")
            ?? throw new ScribeSerializationException("EnumBuilder.CreateType is not available on this runtime.");
        return (Type)createType.Invoke(enumBuilder, null)!;
#else
        return enumBuilder.CreateType()!;
#endif
    }

    private static void AddNamedOption(ScribeIdlOption option, List<PropertyInfo> props, List<object?> values)
    {
        PropertyInfo Prop(string name) => typeof(ScribeFieldAttribute).GetProperty(name)!;
        switch (option.Name)
        {
            case "format":
                props.Add(Prop(nameof(ScribeFieldAttribute.Format)));
                values.Add(Enum.Parse<ScribeFormat>(option.Value, ignoreCase: true));
                break;
            case "endian":
                props.Add(Prop(nameof(ScribeFieldAttribute.Endian)));
                values.Add(string.Equals(option.Value, "big", StringComparison.OrdinalIgnoreCase) ? Endian.Big : Endian.Little);
                break;
            case "prefix":
                props.Add(Prop(nameof(ScribeFieldAttribute.LengthPrefix)));
                values.Add(Enum.Parse<ScribeLengthPrefix>(option.Value, ignoreCase: true));
                break;
            case "encoding":
                props.Add(Prop(nameof(ScribeFieldAttribute.TextEncoding)));
                values.Add(Enum.Parse<ScribeTextEncoding>(option.Value, ignoreCase: true));
                break;
            case "fixedLength":
                props.Add(Prop(nameof(ScribeFieldAttribute.FixedLength)));
                values.Add(ParseIntOption(option));
                break;
            case "countFrom":
                props.Add(Prop(nameof(ScribeFieldAttribute.CountFrom)));
                values.Add(option.Value);
                break;
            case "when":
                props.Add(Prop(nameof(ScribeFieldAttribute.When)));
                values.Add(option.Value);
                break;
            case "optional":
                props.Add(Prop(nameof(ScribeFieldAttribute.Optional)));
                values.Add(string.Equals(option.Value, "true", StringComparison.OrdinalIgnoreCase));
                break;
            case "padAfter":
                props.Add(Prop(nameof(ScribeFieldAttribute.PadAfter)));
                values.Add(ParseIntOption(option));
                break;
            case "bitOffset":
                props.Add(Prop(nameof(ScribeFieldAttribute.BitOffset)));
                values.Add(ParseIntOption(option));
                break;
            case "bitWidth":
                props.Add(Prop(nameof(ScribeFieldAttribute.BitWidth)));
                values.Add(ParseIntOption(option));
                break;
            default:
                throw new ScribeSerializationException($"IDL option '{option.Name}' is not recognized.");
        }
    }

    internal static int ParseIntValue(string text, string context)
    {
        try
        {
            return text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                ? Convert.ToInt32(text[2..], 16)
                : int.Parse(text, CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is FormatException or OverflowException)
        {
            throw new ScribeSerializationException($"IDL {context} '{text}' is not a valid integer.", ex);
        }
    }

    private static int ParseIntOption(ScribeIdlOption option) => ParseIntValue(option.Value, $"option '{option.Name}'");

    // ------------------------------------------------------------- tokenizer

    private enum TokenKind
    {
        Identifier,
        Integer,
        StringLiteral,
        Symbol,
        End,
    }

    private readonly record struct Token(TokenKind Kind, string Text, int Line);

    private static List<Token> Tokenize(string text)
    {
        var tokens = new List<Token>();
        var line = 1;
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '\n')
            {
                line++;
                i++;
                continue;
            }

            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            if (c == '#')
            {
                while (i < text.Length && text[i] != '\n') i++;
                continue;
            }

            if (char.IsLetter(c) || c == '_')
            {
                var start = i;
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) i++;
                tokens.Add(new Token(TokenKind.Identifier, text[start..i], line));
                continue;
            }

            if (char.IsDigit(c))
            {
                var start = i;
                if (c == '0' && i + 1 < text.Length && (text[i + 1] == 'x' || text[i + 1] == 'X'))
                {
                    i += 2;
                    while (i < text.Length && Uri.IsHexDigit(text[i])) i++;
                }
                else
                {
                    while (i < text.Length && char.IsDigit(text[i])) i++;
                }

                tokens.Add(new Token(TokenKind.Integer, text[start..i], line));
                continue;
            }

            if (c == '"')
            {
                var startLine = line;
                i++;
                var sb = new System.Text.StringBuilder();
                var closed = false;
                while (i < text.Length)
                {
                    var ch = text[i];
                    if (ch == '"')
                    {
                        closed = true;
                        i++;
                        break;
                    }

                    if (ch == '\\' && i + 1 < text.Length)
                    {
                        sb.Append(text[i + 1] switch { 'n' => '\n', 't' => '\t', var other => other });
                        i += 2;
                        continue;
                    }

                    if (ch == '\n') line++;
                    sb.Append(ch);
                    i++;
                }

                if (!closed)
                {
                    throw new ScribeSerializationException($"IDL error at line {startLine}: unterminated string literal.");
                }

                tokens.Add(new Token(TokenKind.StringLiteral, sb.ToString(), startLine));
                continue;
            }

            tokens.Add(new Token(TokenKind.Symbol, c.ToString(), line));
            i++;
        }

        tokens.Add(new Token(TokenKind.End, string.Empty, line));
        return tokens;
    }

    // --------------------------------------------------------------- parser

    private sealed class Parser
    {
        private readonly List<Token> _tokens;
        private int _pos;

        internal Parser(List<Token> tokens) => _tokens = tokens;

        private Token Current => _tokens[_pos];

        private Token Advance() => _tokens[_pos++];

        private bool IsSymbol(string symbol) => Current.Kind == TokenKind.Symbol && Current.Text == symbol;

        private bool IsKeyword(string keyword) => Current.Kind == TokenKind.Identifier && Current.Text == keyword;

        private ScribeSerializationException Error(string message, Token? token = null)
        {
            var at = token ?? Current;
            var found = at.Kind == TokenKind.End ? "end of input" : $"'{at.Text}'";
            return new ScribeSerializationException($"IDL error at line {at.Line}: {message} (found {found}).");
        }

        private Token ExpectSymbol(string symbol)
        {
            if (!IsSymbol(symbol)) throw Error($"expected '{symbol}'");
            return Advance();
        }

        private Token ExpectIdentifier(string what)
        {
            if (Current.Kind != TokenKind.Identifier) throw Error($"expected {what}");
            return Advance();
        }

        private Token ExpectInteger(string what)
        {
            if (Current.Kind != TokenKind.Integer) throw Error($"expected {what}");
            return Advance();
        }

        internal ScribeIdlDocument ParseDocument()
        {
            var document = new ScribeIdlDocument();
            var declared = new Dictionary<string, (string Kind, int Line)>(StringComparer.Ordinal);
            while (Current.Kind != TokenKind.End)
            {
                string name;
                int line;
                var nameToken = _tokens[Math.Min(_pos + 1, _tokens.Count - 1)];
                if (IsKeyword("model"))
                {
                    Advance();
                    var model = ParseModel();
                    name = model.Name;
                    line = nameToken.Line;
                    Declare(declared, name, "model", line);
                    document.Models.Add(model);
                }
                else if (IsKeyword("enum"))
                {
                    Advance();
                    var enumDecl = ParseEnum();
                    name = enumDecl.Name;
                    line = nameToken.Line;
                    Declare(declared, name, "enum", line);
                    document.Enums.Add(enumDecl);
                }
                else if (IsKeyword("union"))
                {
                    Advance();
                    var union = ParseUnion();
                    name = union.Name;
                    line = nameToken.Line;
                    Declare(declared, name, "union", line);
                    document.Unions.Add(union);
                }
                else
                {
                    throw Error("expected a 'model', 'enum' or 'union' declaration");
                }

                document.DeclarationOrder.Add(name);
            }

            Validate(document, declared);
            return document;
        }

        private static void Declare(Dictionary<string, (string, int)> declared, string name, string kind, int line)
        {
            if (declared.TryGetValue(name, out var previous))
            {
                throw new ScribeSerializationException($"IDL error at line {line}: duplicate {kind} name '{name}' (first declared at line {previous.Item2}).");
            }

            declared[name] = (kind, line);
        }

        private ScribeIdlModel ParseModel()
        {
            var nameToken = ExpectIdentifier("a model name");
            var model = new ScribeIdlModel { Name = nameToken.Text };
            ExpectSymbol("{");
            while (!IsSymbol("}"))
            {
                if (Current.Kind == TokenKind.End) throw Error($"unterminated model '{model.Name}'");
                model.Fields.Add(ParseField(model.Name));
            }

            Advance();
            return model;
        }

        private ScribeIdlField ParseField(string modelName)
        {
            var orderToken = ExpectInteger("a field order");
            var order = ParseIntValue(orderToken.Text, "field order");
            if (order < 0)
            {
                throw Error($"field order must not be negative (model '{modelName}')", orderToken);
            }

            ExpectSymbol(":");
            string typeName;
            var isCollection = false;
            var isList = false;
            if (IsKeyword("list"))
            {
                Advance();
                ExpectSymbol("<");
                typeName = ExpectIdentifier("a list element type").Text;
                ExpectSymbol(">");
                isCollection = true;
                isList = true;
            }
            else
            {
                typeName = ExpectIdentifier("a field type").Text;
                if (IsSymbol("["))
                {
                    Advance();
                    ExpectSymbol("]");
                    isCollection = true;
                }
            }

            var field = new ScribeIdlField(ExpectIdentifier("a field name").Text, order)
            {
                TypeName = typeName,
                IsCollection = isCollection,
                IsList = isList,
            };
            if (IsSymbol("("))
            {
                Advance();
                while (!IsSymbol(")"))
                {
                    var optionName = ExpectIdentifier("an option name").Text;
                    ExpectSymbol("=");
                    string value;
                    if (Current.Kind == TokenKind.StringLiteral)
                    {
                        value = Advance().Text;
                    }
                    else if (Current.Kind == TokenKind.Integer)
                    {
                        value = Advance().Text;
                    }
                    else if (IsSymbol("-"))
                    {
                        Advance();
                        value = "-" + ExpectInteger("an integer option value").Text;
                    }
                    else if (Current.Kind == TokenKind.Identifier)
                    {
                        value = Advance().Text;
                    }
                    else
                    {
                        throw Error($"expected a value for option '{optionName}'");
                    }

                    field.Options.Add(new ScribeIdlOption { Name = optionName, Value = value });
                    if (IsSymbol(","))
                    {
                        Advance();
                    }
                    else
                    {
                        break;
                    }
                }

                ExpectSymbol(")");
            }

            if (IsSymbol(";"))
            {
                Advance();
            }

            return field;
        }

        private ScribeIdlEnum ParseEnum()
        {
            var nameToken = ExpectIdentifier("an enum name");
            ExpectSymbol(":");
            var underlyingToken = ExpectIdentifier("an integral underlying type");
            var enumDecl = new ScribeIdlEnum { Name = nameToken.Text, Underlying = underlyingToken.Text };
            if (!IntegralScalars.Contains(enumDecl.Underlying))
            {
                throw Error($"enum '{enumDecl.Name}' underlying type must be integral, got '{enumDecl.Underlying}'", underlyingToken);
            }

            ExpectSymbol("{");
            while (!IsSymbol("}"))
            {
                if (Current.Kind == TokenKind.End) throw Error($"unterminated enum '{enumDecl.Name}'");
                var valueToken = ExpectIdentifier("an enum value name");
                ExpectSymbol("=");
                var negative = false;
                if (IsSymbol("-"))
                {
                    Advance();
                    negative = true;
                }

                var intToken = ExpectInteger("an enum integer value");
                enumDecl.Values.Add((valueToken.Text, negative ? "-" + intToken.Text : intToken.Text));
                if (IsSymbol(","))
                {
                    Advance();
                }
            }

            Advance();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (valueName, _) in enumDecl.Values)
            {
                if (!seen.Add(valueName))
                {
                    throw new ScribeSerializationException($"IDL error: duplicate value '{valueName}' in enum '{enumDecl.Name}'.");
                }
            }

            return enumDecl;
        }

        private ScribeIdlUnion ParseUnion()
        {
            var nameToken = ExpectIdentifier("a union name");
            var union = new ScribeIdlUnion { Name = nameToken.Text };
            ExpectSymbol("{");
            while (!IsSymbol("}"))
            {
                if (Current.Kind == TokenKind.End) throw Error($"unterminated union '{union.Name}'");
                var tagToken = ExpectInteger("a union case tag");
                var tag = ParseIntValue(tagToken.Text, "union tag");
                if (tag < 0)
                {
                    throw Error($"union tag must not be negative (union '{union.Name}')", tagToken);
                }

                ExpectSymbol(":");
                var caseToken = ExpectIdentifier("a case model name");
                union.Cases.Add(new ScribeIdlUnionCase { Tag = tag, TypeName = caseToken.Text });
                if (IsSymbol(";"))
                {
                    Advance();
                }
            }

            Advance();
            return union;
        }

        private static void Validate(ScribeIdlDocument document, Dictionary<string, (string Kind, int Line)> declared)
        {
            var modelNames = new HashSet<string>(document.Models.Select(m => m.Name), StringComparer.Ordinal);

            foreach (var model in document.Models)
            {
                var fieldNames = new HashSet<string>(StringComparer.Ordinal);
                foreach (var field in model.Fields)
                {
                    if (!fieldNames.Add(field.Name))
                    {
                        throw new ScribeSerializationException($"IDL error: duplicate field name '{field.Name}' in model '{model.Name}'.");
                    }

                    ValidateFieldType(document, declared, model, field);
                    ValidateOptions(model, field);
                }

                foreach (var group in model.Fields.GroupBy(f => f.Order))
                {
                    if (group.Count() > 1 && group.Any(f => !HasBitWidth(f)))
                    {
                        throw new ScribeSerializationException(
                            $"IDL error: model '{model.Name}' repeats order {group.Key} for non-bit fields (duplicate orders require bitWidth on every field in the group).");
                    }
                }
            }

            foreach (var union in document.Unions)
            {
                var tags = new HashSet<int>();
                foreach (var unionCase in union.Cases)
                {
                    if (!tags.Add(unionCase.Tag))
                    {
                        throw new ScribeSerializationException($"IDL error: duplicate tag {unionCase.Tag} in union '{union.Name}'.");
                    }

                    if (!modelNames.Contains(unionCase.TypeName))
                    {
                        throw new ScribeSerializationException($"IDL error: union '{union.Name}' case '{unionCase.TypeName}' is not a declared model.");
                    }
                }
            }
        }

        private static bool HasBitWidth(ScribeIdlField field)
            => field.Options.Any(o => o.Name == "bitWidth");

        private static void ValidateFieldType(
            ScribeIdlDocument document,
            Dictionary<string, (string Kind, int Line)> declared,
            ScribeIdlModel model,
            ScribeIdlField field)
        {
            var typeName = field.TypeName;
            if (typeName == "bytes")
            {
                if (field.IsCollection)
                {
                    throw new ScribeSerializationException($"IDL error: model '{model.Name}' field '{field.Name}': 'bytes' cannot be a collection element type.");
                }

                return;
            }

            if (ScalarTypes.ContainsKey(typeName))
            {
                return;
            }

            if (!declared.ContainsKey(typeName))
            {
                throw new ScribeSerializationException($"IDL error: model '{model.Name}' field '{field.Name}': unknown type '{typeName}'.");
            }
        }

        private static void ValidateOptions(ScribeIdlModel model, ScribeIdlField field)
        {
            foreach (var option in field.Options)
            {
                switch (option.Name)
                {
                    case "format":
                        if (!Enum.TryParse<ScribeFormat>(option.Value, ignoreCase: true, out var format) ||
#if STREAMSCRIBE_NETSTANDARD21
                            !Enum.IsDefined(typeof(ScribeFormat), format))
#else
                            !Enum.IsDefined(format))
#endif
                        {
                            throw OptionError(model, field, option, "a ScribeFormat name");
                        }

                        break;
                    case "prefix":
                        if (!Enum.TryParse<ScribeLengthPrefix>(option.Value, ignoreCase: true, out var prefix) ||
#if STREAMSCRIBE_NETSTANDARD21
                            !Enum.IsDefined(typeof(ScribeLengthPrefix), prefix))
#else
                            !Enum.IsDefined(prefix))
#endif
                        {
                            throw OptionError(model, field, option, "a ScribeLengthPrefix name");
                        }

                        break;
                    case "encoding":
                        if (!Enum.TryParse<ScribeTextEncoding>(option.Value, ignoreCase: true, out var encoding) ||
#if STREAMSCRIBE_NETSTANDARD21
                            !Enum.IsDefined(typeof(ScribeTextEncoding), encoding))
#else
                            !Enum.IsDefined(encoding))
#endif
                        {
                            throw OptionError(model, field, option, "a ScribeTextEncoding name");
                        }

                        break;
                    case "endian":
                        if (!string.Equals(option.Value, "little", StringComparison.OrdinalIgnoreCase) && !string.Equals(option.Value, "big", StringComparison.OrdinalIgnoreCase))
                        {
                            throw OptionError(model, field, option, "'little' or 'big'");
                        }

                        break;
                    case "fixedLength":
                    case "padAfter":
                    case "bitOffset":
                    case "bitWidth":
                        if (ParseIntValue(option.Value, $"option '{option.Name}'") < 0)
                        {
                            throw OptionError(model, field, option, "a non-negative integer");
                        }

                        break;
                    case "optional":
                        if (!string.Equals(option.Value, "true", StringComparison.OrdinalIgnoreCase) && !string.Equals(option.Value, "false", StringComparison.OrdinalIgnoreCase))
                        {
                            throw OptionError(model, field, option, "'true' or 'false'");
                        }

                        break;
                    case "countFrom":
                    case "when":
                        break;
                    default:
                        throw new ScribeSerializationException($"IDL error: model '{model.Name}' field '{field.Name}': unknown option '{option.Name}'.");
                }
            }
        }

        private static ScribeSerializationException OptionError(ScribeIdlModel model, ScribeIdlField field, ScribeIdlOption option, string expected)
            => new ScribeSerializationException($"IDL error: model '{model.Name}' field '{field.Name}': option '{option.Name}' expects {expected}, got '{option.Value}'.");
    }
}

/// <summary>A parsed IDL document: model, enum and union declarations.</summary>
public sealed class ScribeIdlDocument
{
    /// <summary>Gets the declared models, in source order.</summary>
    public List<ScribeIdlModel> Models { get; } = new List<ScribeIdlModel>();

    /// <summary>Gets the declared enums, in source order.</summary>
    public List<ScribeIdlEnum> Enums { get; } = new List<ScribeIdlEnum>();

    /// <summary>Gets the declared unions, in source order.</summary>
    public List<ScribeIdlUnion> Unions { get; } = new List<ScribeIdlUnion>();

    /// <summary>Gets every declaration name in source order (across kinds).</summary>
    public List<string> DeclarationOrder { get; } = new List<string>();
}

/// <summary>One IDL <c>model</c> declaration.</summary>
public sealed class ScribeIdlModel
{
    /// <summary>Gets the model name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Gets the model's fields, in source order.</summary>
    public List<ScribeIdlField> Fields { get; } = new List<ScribeIdlField>();
}

/// <summary>One IDL model field.</summary>
public sealed class ScribeIdlField
{
    /// <summary>Creates an empty field (set <see cref="Name"/>/<see cref="Order"/> through an object initializer).</summary>
    public ScribeIdlField()
    {
    }

    internal ScribeIdlField(string name, int order)
    {
        Name = name;
        Order = order;
    }

    /// <summary>Gets the wire order.</summary>
    public int Order { get; init; }

    /// <summary>Gets the field's CLR member name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Gets the element type name as written (scalar name or declared name; <c>bytes</c> for a byte array).</summary>
    public string TypeName { get; internal set; } = string.Empty;

    /// <summary>Gets whether the field is a collection (<c>T[]</c> or <c>list&lt;T&gt;</c>).</summary>
    public bool IsCollection { get; internal set; }

    /// <summary>Gets whether the field is a <c>list&lt;T&gt;</c> (false means <c>T[]</c> for collections).</summary>
    public bool IsList { get; internal set; }

    /// <summary>Gets the field options in source order.</summary>
    public List<ScribeIdlOption> Options { get; } = new List<ScribeIdlOption>();
}

/// <summary>One IDL field option (<c>name=value</c>).</summary>
public sealed class ScribeIdlOption
{
    /// <summary>Gets the option name (e.g. <c>format</c>, <c>when</c>, <c>optional</c>).</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Gets the option value as written (string literals unquoted).</summary>
    public string Value { get; init; } = string.Empty;
}

/// <summary>One IDL <c>enum</c> declaration.</summary>
public sealed class ScribeIdlEnum
{
    /// <summary>Gets the enum name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Gets the underlying integral scalar name as written.</summary>
    public string Underlying { get; init; } = string.Empty;

    /// <summary>Gets the enum values (name, integer literal as written) in source order.</summary>
    public List<(string Name, string Value)> Values { get; } = new List<(string, string)>();
}

/// <summary>One IDL <c>union</c> declaration.</summary>
public sealed class ScribeIdlUnion
{
    /// <summary>Gets the union (abstract root) name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Gets the union cases in source order.</summary>
    public List<ScribeIdlUnionCase> Cases { get; } = new List<ScribeIdlUnionCase>();
}

/// <summary>One IDL union case (<c>tag: ModelName</c>).</summary>
public sealed class ScribeIdlUnionCase
{
    /// <summary>Gets the discriminator tag.</summary>
    public int Tag { get; init; }

    /// <summary>Gets the case model name.</summary>
    public string TypeName { get; init; } = string.Empty;
}
