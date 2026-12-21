using Avalonia.Media;

namespace StreamScribe.Studio.ViewModels;

/// <summary>
/// Lightweight syntax highlighting for schema previews (JSON, TypeScript,
/// Python, Go): tokenizes one line into colored runs. Deliberately small —
/// comments, strings, numbers, keywords, types and punctuation only.
/// </summary>
internal static class SchemaHighlighter
{
    private static readonly IBrush PlainBrush = new SolidColorBrush(Color.Parse("#D4D4D4"));
    private static readonly IBrush PunctuationBrush = new SolidColorBrush(Color.Parse("#808080"));
    private static readonly IBrush KeywordBrush = new SolidColorBrush(Color.Parse("#569CD6"));
    private static readonly IBrush StringBrush = new SolidColorBrush(Color.Parse("#CE9178"));
    private static readonly IBrush NumberBrush = new SolidColorBrush(Color.Parse("#B5CEA8"));
    private static readonly IBrush TypeBrush = new SolidColorBrush(Color.Parse("#4EC9B0"));
    private static readonly IBrush PropertyBrush = new SolidColorBrush(Color.Parse("#9CDCFE"));
    private static readonly IBrush CommentBrush = new SolidColorBrush(Color.Parse("#6A9955"));

    private static readonly HashSet<string> JsonKeywords = new(StringComparer.Ordinal) { "true", "false", "null" };
    private static readonly HashSet<string> TypeScriptKeywords = new(StringComparer.Ordinal)
    {
        "export", "interface", "type", "readonly", "string", "number", "boolean", "bigint",
        "any", "unknown", "never", "import", "from", "const", "let", "var", "function",
        "return", "extends", "implements", "new", "of", "in", "is", "as", "typeof", "keyof",
        "enum", "namespace", "abstract", "public", "private", "protected", "static", "async", "await",
    };
    private static readonly HashSet<string> PythonKeywords = new(StringComparer.Ordinal)
    {
        "class", "def", "return", "import", "from", "as", "pass", "if", "elif", "else",
        "for", "while", "break", "continue", "and", "or", "not", "in", "is", "None",
        "True", "False", "lambda", "with", "try", "except", "finally", "raise", "yield",
        "async", "await", "global", "nonlocal", "assert", "del",
    };
    private static readonly HashSet<string> GoKeywords = new(StringComparer.Ordinal)
    {
        "package", "import", "type", "struct", "interface", "func", "var", "const",
        "return", "if", "else", "for", "range", "switch", "case", "default", "break",
        "continue", "go", "defer", "nil", "true", "false", "map", "chan", "select", "fallthrough",
    };
    private static readonly HashSet<string> PythonTypeWords = new(StringComparer.Ordinal)
    {
        "str", "int", "float", "bool", "bytes", "bytearray", "list", "dict", "set", "tuple", "object",
    };
    private static readonly HashSet<string> RustKeywords = new(StringComparer.Ordinal)
    {
        "pub", "fn", "let", "mut", "struct", "enum", "impl", "trait", "use", "mod", "crate", "self",
        "Self", "super", "where", "match", "if", "else", "loop", "while", "for", "in", "return",
        "break", "continue", "const", "static", "ref", "move", "type", "dyn", "async", "await",
        "unsafe", "extern", "true", "false", "as", "crate",
    };
    private static readonly HashSet<string> DartKeywords = new(StringComparer.Ordinal)
    {
        "class", "extends", "import", "library", "final", "const", "var", "return", "if", "else",
        "for", "while", "switch", "case", "default", "break", "continue", "new", "this", "super",
        "abstract", "enum", "mixin", "typedef", "factory", "get", "set", "async", "await", "static",
        "true", "false", "null", "required", "late", "extension", "on", "is", "in", "void",
    };
    private static readonly HashSet<string> KotlinKeywords = new(StringComparer.Ordinal)
    {
        "package", "import", "class", "data", "interface", "object", "enum", "sealed", "when", "if",
        "else", "for", "while", "return", "fun", "val", "var", "const", "companion", "init",
        "constructor", "this", "super", "null", "true", "false", "typealias", "get", "set", "abstract",
        "open", "final", "override", "private", "public", "protected", "internal", "suspend", "inline",
        "in", "out", "is", "as",
    };
    private static readonly HashSet<string> CSharpKeywords = new(StringComparer.Ordinal)
    {
        "using", "namespace", "public", "private", "protected", "internal", "static", "sealed",
        "abstract", "partial", "class", "interface", "enum", "struct", "return", "if", "else", "for",
        "foreach", "while", "switch", "case", "break", "continue", "new", "this", "base", "null",
        "true", "false", "void", "async", "await", "readonly", "virtual", "override", "get", "set",
        "in", "out", "ref", "params", "typeof", "nameof", "delegate", "event",
    };
    private static readonly HashSet<string> RustTypeWords = new(StringComparer.Ordinal)
    {
        "bool", "i8", "i16", "i32", "i64", "u8", "u16", "u32", "u64", "f32", "f64", "String", "Vec", "Option", "Box",
    };
    private static readonly HashSet<string> DartTypeWords = new(StringComparer.Ordinal)
    {
        "int", "double", "bool", "num", "String", "List", "Map", "dynamic", "void", "Object", "Uint8List",
    };
    private static readonly HashSet<string> KotlinTypeWords = new(StringComparer.Ordinal)
    {
        "Int", "Long", "Short", "Byte", "Double", "Float", "Boolean", "Char", "String", "List", "Map",
        "Any", "Unit", "UByte", "UShort", "UInt", "ULong", "ByteArray",
    };
    private static readonly HashSet<string> CSharpTypeWords = new(StringComparer.Ordinal)
    {
        "int", "long", "short", "byte", "sbyte", "uint", "ulong", "ushort", "float", "double",
        "decimal", "bool", "char", "string", "object", "void",
    };
    private static readonly HashSet<string> GoTypeWords = new(StringComparer.Ordinal)
    {
        "string", "bool", "byte", "rune", "int", "int8", "int16", "int32", "int64",
        "uint", "uint8", "uint16", "uint32", "uint64", "float32", "float64",
        "complex64", "complex128", "error", "any",
    };

    /// <summary>Tokenizes <paramref name="text"/> (one line) into colored runs for <paramref name="syntax"/>.</summary>
    public static IReadOnlyList<SchemaRunRow> Highlight(string text, SchemaSyntax syntax)
    {
        var parts = new List<(string Text, IBrush Brush)>();
        void Add(string token, IBrush brush)
        {
            if (token.Length > 0)
            {
                parts.Add((token, brush));
            }
        }

        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];

            // Comments: // for TS/Go, # for Python (JSON has none).
            if (syntax == SchemaSyntax.Python && c == '#')
            {
                Add(text[i..], CommentBrush);
                break;
            }

            if ((syntax is SchemaSyntax.TypeScript or SchemaSyntax.Go or SchemaSyntax.Rust or SchemaSyntax.Dart or SchemaSyntax.Kotlin or SchemaSyntax.CSharp) && c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                Add(text[i..], CommentBrush);
                break;
            }

            // Strings (JSON keys highlighted as properties when followed by ':').
            if (c == '"' || (syntax == SchemaSyntax.Python && c == '\''))
            {
                var j = i + 1;
                while (j < text.Length)
                {
                    if (text[j] == '\\')
                    {
                        j += 2;
                        continue;
                    }

                    if (text[j] == c)
                    {
                        j++;
                        break;
                    }

                    if (text[j] == '\n')
                    {
                        break;
                    }

                    j++;
                }

                j = Math.Min(j, text.Length);
                var brush = StringBrush;
                if (syntax == SchemaSyntax.Json)
                {
                    var k = j;
                    while (k < text.Length && text[k] == ' ')
                    {
                        k++;
                    }

                    if (k < text.Length && text[k] == ':')
                    {
                        brush = PropertyBrush;
                    }
                }

                Add(text[i..j], brush);
                i = j;
                continue;
            }

            // Numbers.
            if (char.IsDigit(c) ||
                (c == '-' && i + 1 < text.Length && char.IsDigit(text[i + 1])) ||
                (c == '.' && i + 1 < text.Length && char.IsDigit(text[i + 1])))
            {
                var j = i + 1;
                while (j < text.Length && (char.IsLetterOrDigit(text[j]) || text[j] == '.' || text[j] == '_'))
                {
                    j++;
                }

                Add(text[i..j], NumberBrush);
                i = j;
                continue;
            }

            // Words.
            if (char.IsLetter(c) || c == '_' || c == '$')
            {
                var j = i + 1;
                while (j < text.Length && (char.IsLetterOrDigit(text[j]) || text[j] == '_' || text[j] == '$'))
                {
                    j++;
                }

                Add(text[i..j], Classify(text[i..j], syntax));
                i = j;
                continue;
            }

            // Whitespace / punctuation run.
            var k2 = i + 1;
            while (k2 < text.Length && IsPlainStart(text[k2], syntax, k2, text))
            {
                k2++;
            }

            var chunk = text[i..k2];
            Add(chunk, chunk.All(char.IsWhiteSpace) ? PlainBrush : PunctuationBrush);
            i = k2;
        }

        var runs = new List<SchemaRunRow>();
        foreach (var (token, brush) in parts)
        {
            if (runs.Count > 0 && runs[^1].Brush == brush)
            {
                runs[^1] = new SchemaRunRow { Text = runs[^1].Text + token, Brush = brush };
            }
            else
            {
                runs.Add(new SchemaRunRow { Text = token, Brush = brush });
            }
        }

        return runs;
    }

    private static bool IsPlainStart(char c, SchemaSyntax syntax, int index, string text)
    {
        if (char.IsLetterOrDigit(c) || c == '_' || c == '$' || c == '"' || (syntax == SchemaSyntax.Python && c == '\''))
        {
            return false;
        }

        if (syntax == SchemaSyntax.Python && c == '#')
        {
            return false;
        }

        if ((syntax is SchemaSyntax.TypeScript or SchemaSyntax.Go or SchemaSyntax.Rust or SchemaSyntax.Dart or SchemaSyntax.Kotlin or SchemaSyntax.CSharp) && c == '/' &&
            index + 1 < text.Length && text[index + 1] == '/')
        {
            return false;
        }

        // '-' starting a negative number is handled by the number branch next round.
        return !(c == '-' && index + 1 < text.Length && char.IsDigit(text[index + 1])) &&
               !(c == '.' && index + 1 < text.Length && char.IsDigit(text[index + 1]));
    }

    private static IBrush Classify(string word, SchemaSyntax syntax)
    {
        var keywords = syntax switch
        {
            SchemaSyntax.Json => JsonKeywords,
            SchemaSyntax.TypeScript => TypeScriptKeywords,
            SchemaSyntax.Python => PythonKeywords,
            SchemaSyntax.Rust => RustKeywords,
            SchemaSyntax.Dart => DartKeywords,
            SchemaSyntax.Kotlin => KotlinKeywords,
            SchemaSyntax.CSharp => CSharpKeywords,
            _ => GoKeywords,
        };
        if (keywords.Contains(word))
        {
            return KeywordBrush;
        }

        var typeWords = syntax switch
        {
            SchemaSyntax.Python => PythonTypeWords,
            SchemaSyntax.Go => GoTypeWords,
            SchemaSyntax.Rust => RustTypeWords,
            SchemaSyntax.Dart => DartTypeWords,
            SchemaSyntax.Kotlin => KotlinTypeWords,
            SchemaSyntax.CSharp => CSharpTypeWords,
            _ => null,
        };
        if (typeWords is not null && typeWords.Contains(word))
        {
            return TypeBrush;
        }

        return char.IsUpper(word[0]) ? TypeBrush : PlainBrush;
    }
}
