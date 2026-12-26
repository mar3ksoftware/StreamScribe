using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StreamScribe.Serialization;
using StreamScribe.Stream.Generic;

internal static partial class Program
{
    private static int Schema(string[] args)
    {
        if (args.Length == 0 || (args[0] is not ("json" or "ts" or "python" or "go" or "rust" or "dart" or "kotlin" or "csharp" or "proto" or "ts-model" or "python-model" or "go-model" or "idl")))
        {
            throw new UsageException("streamscribe schema needs a format: json, ts, python, go, rust, dart, kotlin, csharp, proto, ts-model, python-model, go-model or idl (schema idl FILE [--format FMT] [--model NAME] [--out FILE]).");
        }

        if (args[0] == "idl")
        {
            return SchemaIdl(args.AsSpan(1).ToArray());
        }

        var format = args[0];
        var parsed = Parse(args.AsSpan(1).ToArray(), ["out"], []);
        RequirePositionals(parsed, 2, 2, $"schema {format} DLL TYPE [--out FILE]");
        var type = LoadModel(parsed.Positional[0], parsed.Positional[1]);
        var text = format switch
        {
            "json" => ScribeSchema.ToJsonSchema(type),
            "ts" => ScribeSchema.ToTypeScript(type),
            "python" => ScribeSchema.ToPython(type),
            "rust" => ScribeSchema.ToRust(type),
            "dart" => ScribeSchema.ToDart(type),
            "kotlin" => ScribeSchema.ToKotlin(type),
            "csharp" => ScribeSchema.ToCSharp(type),
            "proto" => ScribeSchema.ToProto(type),
            "ts-model" => ScribeSchema.ToTypeScriptModel(type),
            "python-model" => ScribeSchema.ToPythonModel(type),
            "go-model" => ScribeSchema.ToGoModel(type),
            _ => ScribeSchema.ToGo(type),
        };
        WriteOutput(text, GetOption(parsed, "out"));
        return 0;
    }

    // ------------------------------------------------------------ schema idl

    private static int SchemaIdl(string[] args)
    {
        string[] formats = ["json", "ts", "python", "go", "rust", "dart", "kotlin", "csharp", "proto", "ts-model", "python-model", "go-model"];
        var parsed = Parse(args, ["format", "model", "out"], []);
        RequirePositionals(parsed, 1, 1, "schema idl FILE [--format csharp] [--model NAME] [--out FILE]");
        var format = GetOption(parsed, "format") ?? "csharp";
        if (!formats.Contains(format))
        {
            throw new UsageException($"schema idl --format must be one of: {string.Join(", ", formats)}.");
        }

        var document = ScribeIdl.Parse(File.ReadAllText(parsed.Positional[0]));
        var types = ScribeIdl.EmitTypes(document);
        string text;
        if (format == "csharp")
        {
            // Union roots emit their cases; skip standalone case emission.
            var caseNames = new HashSet<string>(document.Unions.SelectMany(u => u.Cases.Select(c => c.TypeName)), StringComparer.Ordinal);
            var parts = new List<string>();
            foreach (var type in types)
            {
                if (!caseNames.Contains(type.Name))
                {
                    parts.Add(ScribeSchema.ToCSharp(type));
                }
            }

            text = string.Join("\n\n", parts);
        }
        else
        {
            var modelName = GetOption(parsed, "model");
            if (modelName is null && document.Models.Count == 0)
            {
                throw new UsageException("schema idl: the file declares no model to generate from.");
            }

            modelName ??= document.Models[0].Name;
            var type = types.FirstOrDefault(t => t.Name == modelName)
                ?? throw new UsageException($"schema idl: no declaration named '{modelName}' in the file.");
            text = format switch
            {
                "json" => ScribeSchema.ToJsonSchema(type),
                "ts" => ScribeSchema.ToTypeScript(type),
                "python" => ScribeSchema.ToPython(type),
                "rust" => ScribeSchema.ToRust(type),
                "dart" => ScribeSchema.ToDart(type),
                "kotlin" => ScribeSchema.ToKotlin(type),
                "proto" => ScribeSchema.ToProto(type),
                "ts-model" => ScribeSchema.ToTypeScriptModel(type),
                "python-model" => ScribeSchema.ToPythonModel(type),
                "go-model" => ScribeSchema.ToGoModel(type),
                _ => ScribeSchema.ToGo(type),
            };
        }

        WriteOutput(text, GetOption(parsed, "out"));
        return 0;
    }

    // ------------------------------------------------------------ layout / hash

    private static int Layout(string[] args)
    {
        var parsed = Parse(args, [], ["all"]);
        RequirePositionals(parsed, 1, int.MaxValue, "layout DLL TYPE [TYPE ...] [--all]");
        var types = ResolveTypes(parsed.Positional[0], parsed.Positional.Skip(1).ToArray(), parsed.Flags.Contains("all"));
        for (var i = 0; i < types.Length; i++)
        {
            if (i > 0)
            {
                Console.WriteLine();
            }

            Console.WriteLine(ScribeDebug.DumpLayout(types[i]));
        }

        return 0;
    }

    private static int Hash(string[] args)
    {
        var parsed = Parse(args, [], ["all"]);
        RequirePositionals(parsed, 1, int.MaxValue, "hash DLL TYPE [TYPE ...] [--all]");
        var types = ResolveTypes(parsed.Positional[0], parsed.Positional.Skip(1).ToArray(), parsed.Flags.Contains("all"));
        foreach (var type in types)
        {
            Console.WriteLine($"{type.FullName ?? type.Name}: {ScribeDebug.LayoutHash(type)}");
        }

        return 0;
    }

    // -------------------------------------------------------------------- scan

}
