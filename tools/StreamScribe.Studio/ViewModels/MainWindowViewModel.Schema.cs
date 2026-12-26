using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;
using StreamScribe.Serialization;
using StreamScribe.Stream.Generic;
using StreamScribe.Studio.Models;
using StreamScribe.Studio.Services;

namespace StreamScribe.Studio.ViewModels;

public sealed partial class MainWindowViewModel
{
    /// <summary>Shows the selected type's schema (JSON, TypeScript, Python or Go) in the decoded pane, syntax-highlighted.</summary>
    public void ShowSchema()
    {
        var type = SelectedType;
        if (type is null)
        {
            StatusText = "Select a model type first: the schema is generated for it.";
            return;
        }

        var text = BuildSchemaText(type);
        var lines = text.Split('\n');
        var annotated = AnnotateModels && SelectedSchemaKind is ("C#" or "TypeScript" or "Python" or "Go");
        var note = AnnotateModels && !annotated
            ? " (Annotate has no form for this format — no StreamScribe runtime there; shown plain.)"
            : string.Empty;
        ShowTextLines(lines, $"Schema preview ({SelectedSchemaKind}{(annotated ? ", annotated" : string.Empty)}) for {type.Name}: {lines.Length} line(s).{note}", SyntaxForKind(SelectedSchemaKind));
    }

    /// <summary>Builds the schema text for the selected type in the selected format, or null when no type is selected.</summary>

    /// <summary>Builds the schema text for the selected type in the selected format, or null when no type is selected.</summary>
    public string? BuildSchemaText()
    {
        var type = SelectedType;
        if (type is null)
        {
            StatusText = "Select a model type first: the schema is generated for it.";
            return null;
        }

        return BuildSchemaText(type);
    }

    private string BuildSchemaText(Type type)
    {
        if (AnnotateModels)
        {
            switch (SelectedSchemaKind)
            {
                case "C#":
                    return ScribeSchema.ToCSharp(type);
                case "TypeScript":
                    return ScribeSchema.ToTypeScriptModel(type);
                case "Python":
                    return ScribeSchema.ToPythonModel(type);
                case "Go":
                    return ScribeSchema.ToGoModel(type);
            }
        }

        return SelectedSchemaKind switch
        {
            "C#" => ScribeSchema.ToCSharp(type),
            "TypeScript" => ScribeSchema.ToTypeScript(type),
            "Python" => ScribeSchema.ToPython(type),
            "Go" => ScribeSchema.ToGo(type),
            "Rust" => ScribeSchema.ToRust(type),
            "Dart" => ScribeSchema.ToDart(type),
            "Kotlin" => ScribeSchema.ToKotlin(type),
            _ => PrettyJson(ScribeSchema.ToJsonSchema(type)),
        };
    }

    private static SchemaSyntax SyntaxForKind(string kind) => kind switch
    {
        "C#" => SchemaSyntax.CSharp,
        "TypeScript" => SchemaSyntax.TypeScript,
        "Python" => SchemaSyntax.Python,
        "Go" => SchemaSyntax.Go,
        "Rust" => SchemaSyntax.Rust,
        "Dart" => SchemaSyntax.Dart,
        "Kotlin" => SchemaSyntax.Kotlin,
        _ => SchemaSyntax.Json,
    };

    private static string PrettyJson(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return JsonSerializer.Serialize(document.RootElement, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (JsonException)
        {
            return json;
        }
    }

    private string _lastFindSignature = "";

    /// <summary>Imports a JSON Schema file and shows the generated C# model source in the Decoded pane.</summary>
    public void ImportJsonSchema(string path)
    {
        var json = File.ReadAllText(path);
        var generated = JsonSchemaModelGenerator.Generate(json);
        var lines = generated.Split('\n');
        ShowTextLines(lines, $"Imported JSON schema from {path} → C# model ({lines.Length} line(s)) in the Decoded pane.", SchemaSyntax.CSharp);
    }

    /// <summary>Toggles the hex-editor strip, prefilled with the selected payload.</summary>

}
