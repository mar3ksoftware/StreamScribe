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
    private static int Baseline(string[] args)
    {
        if (args.Length == 0)
        {
            throw new UsageException("streamscribe baseline needs a subcommand: compare, diff, dump or verify.");
        }

        switch (args[0].ToLowerInvariant())
        {
            case "compare":
            {
                var parsed = Parse(args.AsSpan(1).ToArray(), [], ["quiet"]);
                RequirePositionals(parsed, 2, 2, "baseline compare OLD NEW [--quiet]");
                var expected = File.ReadAllText(parsed.Positional[0]);
                var actual = File.ReadAllText(parsed.Positional[1]);
                if (ScribeDebug.BaselinesMatch(expected, actual))
                {
                    return 0;
                }

                if (!parsed.Flags.Contains("quiet"))
                {
                    Console.Error.WriteLine("Recorded member orders or union cases differ.");
                }

                return 1;
            }
            case "diff":
            {
                var parsed = Parse(args.AsSpan(1).ToArray(), [], ["quiet"]);
                RequirePositionals(parsed, 2, 2, "baseline diff OLD NEW [--quiet]");
                var expected = File.ReadAllText(parsed.Positional[0]);
                var actual = File.ReadAllText(parsed.Positional[1]);
                if (ScribeDebug.BaselinesMatch(expected, actual))
                {
                    return 0;
                }

                if (!parsed.Flags.Contains("quiet"))
                {
                    var oldLines = BaselineLines(expected);
                    var newLines = BaselineLines(actual);
                    foreach (var line in oldLines.Except(newLines).OrderBy(l => l, StringComparer.Ordinal))
                    {
                        Console.WriteLine("- " + line);
                    }

                    foreach (var line in newLines.Except(oldLines).OrderBy(l => l, StringComparer.Ordinal))
                    {
                        Console.WriteLine("+ " + line);
                    }
                }

                return 1;
            }
            case "dump":
            {
                var parsed = Parse(args.AsSpan(1).ToArray(), ["out"], ["all"]);
                RequirePositionals(parsed, 1, int.MaxValue, "baseline dump DLL TYPE [TYPE ...] [--all] [--out FILE]");
                var types = ResolveTypes(parsed.Positional[0], parsed.Positional.Skip(1).ToArray(), parsed.Flags.Contains("all"));
                var text = ScribeDebug.DumpBaseline(types);
                WriteOutput(text, GetOption(parsed, "out"));
                return 0;
            }
            case "verify":
            {
                var parsed = Parse(args.AsSpan(1).ToArray(), [], ["all"]);
                RequirePositionals(parsed, 2, int.MaxValue, "baseline verify BASELINE DLL TYPE [TYPE ...] [--all]");
                var types = ResolveTypes(parsed.Positional[1], parsed.Positional.Skip(2).ToArray(), parsed.Flags.Contains("all"));
                ScribeDebug.VerifyBaseline(File.ReadAllText(parsed.Positional[0]), types);
                return 0;
            }
            default:
                throw new UsageException($"Unknown baseline subcommand '{args[0]}'. Expected compare, diff, dump or verify.");
        }
    }

    private static HashSet<string> BaselineLines(string text) =>
        new(text.Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith("#", StringComparison.Ordinal)),
            StringComparer.Ordinal);

    // ----------------------------------------------------------------- inspect

}
