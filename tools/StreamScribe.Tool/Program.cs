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
    private const string Usage = """
        streamscribe — StreamScribe command-line tool

        Usage:
          streamscribe baseline compare OLD NEW [--quiet]
          streamscribe baseline diff OLD NEW [--quiet]
          streamscribe baseline dump DLL TYPE [TYPE ...] [--all] [--out FILE]
          streamscribe baseline verify BASELINE DLL TYPE [TYPE ...] [--all]
          streamscribe inspect DLL TYPE CAPTURE [--json] [--offset N] [--length N]
                                 [--frame INDEX|all] [--prefix u8|u16|u32] [--endian little|big]
          streamscribe schema json|ts|python|go|rust|dart|kotlin|csharp|proto|ts-model|python-model|go-model DLL TYPE [--out FILE]
          streamscribe schema idl FILE [--format FORMAT] [--model TYPE] [--out FILE]
          streamscribe layout DLL TYPE [TYPE ...] [--all]
          streamscribe hash DLL TYPE [TYPE ...] [--all]
          streamscribe watch DLL TYPE CAPTURE [--prefix u8|u16|u32] [--endian little|big]
                                 [--count N] [--poll-ms N] [--from-start] [--json]
          streamscribe vectors DLL [--out DIR] [TYPE ...] [--all]
          streamscribe compat OLD.dll NEW.dll [--all] [--quiet]
          streamscribe scan CAPTURE [--prefix u8|u16|u32] [--endian little|big] [--json] [--offset N] [--length N]
          streamscribe scan-tagged CAPTURE [--json] [--offset N] [--length N]
          streamscribe hexdump CAPTURE [--offset N] [--length N] [--width N]
          streamscribe help | --help | -h
          streamscribe version | --version | -v

        Notes:
          TYPE is a full type name (nested types use '+', e.g. Outer+Inner).
          --all discovers every [ScribeSerializable] type in DLL (top-level and nested).
          --offset/--length slice the capture before decoding or scanning.
          inspect --frame decodes one length-prefixed frame's payload (or every
          frame with 'all'); --prefix/--endian select the frame header shape.
          scan exits 1 when a truncated frame is found; scan-tagged exits 1 on a
          truncated or out-of-order field. baseline compare/diff exit 1 on drift.

        Exit codes: 0 success, 1 mismatch or load/parse failure, 2 wrong arguments.
        """;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private static int Main(string[] args)
    {
        try
        {
            return Run(args);
        }
        catch (UsageException exception)
        {
            Console.Error.WriteLine(exception.Message);
            Console.Error.WriteLine();
            Console.Error.WriteLine(Usage);
            return 2;
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or TypeLoadException
            or ReflectionTypeLoadException or NotSupportedException or FormatException
            or ScribeSerializationException or BadImageFormatException or InvalidOperationException)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
    }

    private static int Run(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }

        switch (args[0].ToLowerInvariant())
        {
            case "help":
            case "--help":
            case "-h":
                Console.WriteLine(Usage);
                return 0;
            case "version":
            case "--version":
            case "-v":
                Console.WriteLine($"streamscribe {InformationalVersion()}");
                return 0;
            case "baseline":
                return Baseline(args.AsSpan(1).ToArray());
            case "inspect":
                return Inspect(args.AsSpan(1).ToArray());
            case "schema":
                return Schema(args.AsSpan(1).ToArray());
            case "layout":
                return Layout(args.AsSpan(1).ToArray());
            case "hash":
                return Hash(args.AsSpan(1).ToArray());
            case "scan":
                return ScanFrames(args.AsSpan(1).ToArray());
            case "scan-tagged":
            case "tagged-scan":
                return ScanTagged(args.AsSpan(1).ToArray());
            case "hexdump":
                return HexDump(args.AsSpan(1).ToArray());
            case "watch":
                return Watch(args.AsSpan(1).ToArray());
            case "vectors":
                return Vectors(args.AsSpan(1).ToArray());
            case "compat":
                return Compat(args.AsSpan(1).ToArray());
            default:
                Console.Error.WriteLine(Usage);
                return 2;
        }
    }

    // ---------------------------------------------------------------- baseline

    private sealed class UsageException(string message) : Exception(message);

    private sealed class ParsedArgs
    {
        public List<string> Positional { get; } = [];
        public Dictionary<string, string> Options { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Flags { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private static ParsedArgs Parse(string[] args, string[] valueOptions, string[] flagOptions)
    {
        var parsed = new ParsedArgs();
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg == "--")
            {
                for (i++; i < args.Length; i++)
                {
                    parsed.Positional.Add(args[i]);
                }

                break;
            }

            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                if (arg.StartsWith('-') && arg.Length > 1)
                {
                    throw new UsageException($"Unknown option '{arg}'.");
                }

                parsed.Positional.Add(arg);
                continue;
            }

            var body = arg[2..];
            var equals = body.IndexOf('=');
            var name = equals >= 0 ? body[..equals] : body;
            var inlineValue = equals >= 0 ? body[(equals + 1)..] : null;

            if (flagOptions.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                if (inlineValue is not null)
                {
                    throw new UsageException($"Option --{name} does not take a value.");
                }

                parsed.Flags.Add(name);
            }
            else if (valueOptions.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                if (inlineValue is not null)
                {
                    parsed.Options[name] = inlineValue;
                }
                else if (i + 1 < args.Length)
                {
                    parsed.Options[name] = args[++i];
                }
                else
                {
                    throw new UsageException($"Option --{name} needs a value.");
                }
            }
            else
            {
                throw new UsageException($"Unknown option '--{name}'.");
            }
        }

        return parsed;
    }

    private static void RequirePositionals(ParsedArgs parsed, int min, int max, string syntax)
    {
        if (parsed.Positional.Count < min || parsed.Positional.Count > max)
        {
            throw new UsageException($"Expected: streamscribe {syntax}.");
        }
    }

    private static string? GetOption(ParsedArgs parsed, string name) =>
        parsed.Options.TryGetValue(name, out var value) ? value : null;

    private static int GetInt(ParsedArgs parsed, string name, int fallback)
    {
        var raw = GetOption(parsed, name);
        if (raw is null)
        {
            return fallback;
        }

        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
        {
            throw new UsageException($"Option --{name} expects an integer, got '{raw}'.");
        }

        return value;
    }

    private static byte[] Slice(byte[] data, ParsedArgs parsed)
    {
        var offset = GetInt(parsed, "offset", 0);
        if (offset < 0)
        {
            throw new UsageException("--offset must not be negative.");
        }

        if (offset > data.Length)
        {
            throw new UsageException($"--offset {offset} is beyond the end of the capture ({data.Length} bytes).");
        }

        var length = GetOption(parsed, "length") is null ? data.Length - offset : GetInt(parsed, "length", 0);
        if (length < 0)
        {
            throw new UsageException("--length must not be negative.");
        }

        return data.AsSpan(offset, Math.Min(length, data.Length - offset)).ToArray();
    }

    private static ScribeFramingOptions FramingOptions(ParsedArgs parsed)
    {
        var options = new ScribeFramingOptions();
        var prefix = GetOption(parsed, "prefix");
        if (prefix is not null)
        {
            options.LengthPrefix = prefix.ToLowerInvariant() switch
            {
                "u8" => ScribeFrameLengthPrefix.U8,
                "u16" => ScribeFrameLengthPrefix.U16,
                "u32" => ScribeFrameLengthPrefix.U32,
                _ => throw new UsageException($"--prefix expects u8, u16 or u32, got '{prefix}'."),
            };
        }

        var endian = GetOption(parsed, "endian");
        if (endian is not null)
        {
            options.Endian = endian.ToLowerInvariant() switch
            {
                "little" or "le" => Endian.Little,
                "big" or "be" => Endian.Big,
                _ => throw new UsageException($"--endian expects little or big, got '{endian}'."),
            };
        }

        return options;
    }

    private static void WriteOutput(string text, string? path)
    {
        if (path is null)
        {
            Console.WriteLine(text);
        }
        else
        {
            File.WriteAllText(path, text + "\n");
        }
    }

    private static string InformationalVersion()
    {
        var assembly = typeof(Program).Assembly;
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            return informational;
        }

        return assembly.GetName().Version?.ToString() ?? "unknown";
    }

    private static Type LoadModel(string path, string name) =>
        LoadModelAssembly(path).GetType(name, throwOnError: true)!;

    private static bool resolverHookInstalled;

    private static Assembly LoadModelAssembly(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var resolver = new AssemblyDependencyResolver(fullPath);
        if (!resolverHookInstalled)
        {
            resolverHookInstalled = true;
            AssemblyLoadContext.Default.Resolving += (context, name) =>
            {
                var resolved = resolver.ResolveAssemblyToPath(name);
                return resolved is null ? null : context.LoadFromAssemblyPath(resolved);
            };
        }

        return AssemblyLoadContext.Default.LoadFromAssemblyPath(fullPath);
    }

    private static Type[] ResolveTypes(string dll, string[] names, bool all)
    {
        if (names.Length == 0 && !all)
        {
            throw new UsageException("Give at least one TYPE, or pass --all to use every [ScribeSerializable] type in the assembly.");
        }

        var assembly = LoadModelAssembly(dll);
        var types = names.Select(name => assembly.GetType(name, throwOnError: true)!).ToList();
        if (all)
        {
            var known = new HashSet<string>(types.Select(type => type.FullName ?? type.Name), StringComparer.Ordinal);
            foreach (var candidate in DiscoverModelTypes(assembly))
            {
                if (known.Add(candidate.FullName ?? candidate.Name))
                {
                    types.Add(candidate);
                }
            }
        }

        if (types.Count == 0)
        {
            throw new InvalidOperationException("No [ScribeSerializable] types found in the assembly.");
        }

        return types.ToArray();
    }

    private static IEnumerable<Type> DiscoverModelTypes(Assembly assembly)
    {
        Type[] topLevel;
        try
        {
            topLevel = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            topLevel = exception.Types.Where(type => type is not null).Cast<Type>().ToArray();
        }

        var pending = new Stack<Type>(topLevel);
        var seen = new HashSet<Type>();
        while (pending.Count > 0)
        {
            var type = pending.Pop();
            if (!seen.Add(type))
            {
                continue;
            }

            foreach (var nested in type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
            {
                pending.Push(nested);
            }

            if (type.ContainsGenericParameters)
            {
                continue;
            }

            if (type.GetCustomAttributes(typeof(ScribeSerializableAttribute), inherit: false).Length > 0)
            {
                yield return type;
            }
        }
    }

}
