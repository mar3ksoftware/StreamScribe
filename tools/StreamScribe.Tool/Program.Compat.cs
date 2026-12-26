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
    private static int Compat(string[] args)
    {
        var parsed = Parse(args, [], ["quiet"]);
        RequirePositionals(parsed, 2, 2, "compat OLD.dll NEW.dll [--quiet]");
        var oldTypes = LoadTypesFresh(parsed.Positional[0]);
        var newTypes = LoadTypesFresh(parsed.Positional[1]);
        var oldByName = oldTypes
            .GroupBy(t => t.FullName ?? t.Name, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var newByName = newTypes
            .GroupBy(t => t.FullName ?? t.Name, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        var lines = new List<string>();
        var breaking = false;
        foreach (var name in oldByName.Keys.OrderBy(n => n, StringComparer.Ordinal))
        {
            if (!newByName.ContainsKey(name))
            {
                lines.Add($"- type removed: {name}");
                breaking = true;
            }
        }

        foreach (var name in newByName.Keys.OrderBy(n => n, StringComparer.Ordinal))
        {
            if (!oldByName.ContainsKey(name))
            {
                lines.Add($"+ type added: {name}");
            }
        }

        foreach (var name in oldByName.Keys.OrderBy(n => n, StringComparer.Ordinal))
        {
            if (!newByName.TryGetValue(name, out var newType))
            {
                continue;
            }

            using var oldSchema = JsonDocument.Parse(ScribeSchema.ToJsonSchema(oldByName[name]));
            using var newSchema = JsonDocument.Parse(ScribeSchema.ToJsonSchema(newType));
            DiffSchemaObjects(
                GetJsonProperty(oldSchema.RootElement, "properties"),
                GetJsonProperty(newSchema.RootElement, "properties"),
                name + ".", lines, ref breaking);
            DiffSchemaObjects(GetJsonProperty(oldSchema.RootElement, "$defs"), GetJsonProperty(newSchema.RootElement, "$defs"), "", lines, ref breaking, definitions: true);
        }

        if (!parsed.Flags.Contains("quiet"))
        {
            foreach (var line in lines)
            {
                Console.WriteLine(line);
            }

            Console.WriteLine(breaking
                ? "compat: breaking wire changes found (exit 1)."
                : "compat: no breaking wire changes (additions only).");
        }

        return breaking ? 1 : 0;
    }

    private static Type[] LoadTypesFresh(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath) ?? ".";
        var context = new AssemblyLoadContext(
            "streamscribe-compat-" + Guid.NewGuid().ToString("N"),
            isCollectible: true);
        var streamScribeName = typeof(ScribeSerializer).Assembly.GetName().Name;
        context.Resolving += (loadContext, name) =>
        {
            if (name.Name == streamScribeName)
            {
                return typeof(ScribeSerializer).Assembly;
            }

            var candidate = Path.Combine(directory, name.Name + ".dll");
            return File.Exists(candidate) ? loadContext.LoadFromAssemblyPath(candidate) : null;
        };
        var assembly = context.LoadFromAssemblyPath(fullPath);
        return DiscoverModelTypes(assembly).ToArray();
    }

    private static JsonElement GetJsonProperty(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value)
            ? value
            : default;

    private static void DiffSchemaObjects(JsonElement oldElement, JsonElement newElement, string prefix, List<string> lines, ref bool breaking, bool definitions = false)
    {
        if (oldElement.ValueKind != JsonValueKind.Object || newElement.ValueKind != JsonValueKind.Object)
        {
            if (definitions && oldElement.ValueKind == JsonValueKind.Object && newElement.ValueKind != JsonValueKind.Object)
            {
                breaking = true;
            }

            return;
        }

        var oldProps = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        var newProps = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var prop in oldElement.EnumerateObject())
        {
            oldProps[prop.Name] = prop.Value;
        }

        foreach (var prop in newElement.EnumerateObject())
        {
            newProps[prop.Name] = prop.Value;
        }

        foreach (var name in oldProps.Keys.OrderBy(n => n, StringComparer.Ordinal))
        {
            if (!newProps.ContainsKey(name))
            {
                lines.Add(definitions ? $"- definition removed: {name}" : $"- {prefix}{name} removed");
                breaking = true;
            }
        }

        foreach (var name in newProps.Keys.OrderBy(n => n, StringComparer.Ordinal))
        {
            if (!oldProps.ContainsKey(name))
            {
                lines.Add(definitions ? $"+ definition added: {name}" : $"+ {prefix}{name} added");
            }
        }

        foreach (var name in oldProps.Keys.OrderBy(n => n, StringComparer.Ordinal))
        {
            if (!newProps.TryGetValue(name, out var newValue))
            {
                continue;
            }

            if (definitions)
            {
                DiffSchemaObjects(
                    GetJsonProperty(oldProps[name], "properties"),
                    GetJsonProperty(newValue, "properties"),
                    name + ".", lines, ref breaking);
            }
            else if (oldProps[name].GetRawText() != newValue.GetRawText())
            {
                lines.Add($"~ {prefix}{name} changed: {oldProps[name].GetRawText()} -> {newValue.GetRawText()}");
                breaking = true;
            }
        }
    }

}
