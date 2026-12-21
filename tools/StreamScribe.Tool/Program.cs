using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StreamScribe.Serialization;
using StreamScribe.Stream.Generic;

internal static class Program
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

    private static int Inspect(string[] args)
    {
        var parsed = Parse(args, ["offset", "length", "frame", "prefix", "endian"], ["json"]);
        RequirePositionals(parsed, 3, 3, "inspect DLL TYPE CAPTURE [--json] [--offset N] [--length N] [--frame INDEX|all] [--prefix u8|u16|u32] [--endian little|big]");
        var type = LoadModel(parsed.Positional[0], parsed.Positional[1]);
        var data = Slice(File.ReadAllBytes(parsed.Positional[2]), parsed);
        var json = parsed.Flags.Contains("json");
        var frameOption = GetOption(parsed, "frame");

        if (frameOption is null)
        {
            Console.WriteLine(json
                ? InspectJson(ScribeDebug.InspectEntries(type, data))
                : ScribeDebug.Inspect(type, data));
            return 0;
        }

        var frames = ScribeFraming.ScanFrames(data, FramingOptions(parsed));
        if (string.Equals(frameOption, "all", StringComparison.OrdinalIgnoreCase))
        {
            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    type = type.FullName,
                    frames = frames.Select(frame => new
                    {
                        index = frame.Index,
                        offset = frame.Offset,
                        declaredLength = frame.DeclaredLength,
                        truncated = frame.IsTruncated,
                        entries = frame.IsTruncated
                            ? Array.Empty<object>()
                            : InspectEntryObjects(ScribeDebug.InspectEntries(type, FramePayload(data, frame))),
                    }).ToArray(),
                }, JsonOptions));
            }
            else
            {
                foreach (var frame in frames)
                {
                    Console.WriteLine($"== frame {frame.Index} (offset {frame.Offset}, declared {frame.DeclaredLength} bytes{(frame.IsTruncated ? ", TRUNCATED" : "")}) ==");
                    if (!frame.IsTruncated)
                    {
                        Console.WriteLine(ScribeDebug.Inspect(type, FramePayload(data, frame)));
                    }

                    Console.WriteLine();
                }
            }

            return 0;
        }

        if (!int.TryParse(frameOption, NumberStyles.Integer, CultureInfo.InvariantCulture, out var frameIndex) || frameIndex < 0)
        {
            throw new UsageException($"--frame expects a zero-based index or 'all', got '{frameOption}'.");
        }

        if (frameIndex >= frames.Count)
        {
            Console.Error.WriteLine($"Capture contains {frames.Count} frame(s); frame index {frameIndex} does not exist.");
            return 1;
        }

        var selected = frames[frameIndex];
        var payload = FramePayload(data, selected);
        Console.WriteLine(json
            ? InspectJson(ScribeDebug.InspectEntries(type, payload))
            : ScribeDebug.Inspect(type, payload));
        return selected.IsTruncated ? 1 : 0;
    }

    private static ReadOnlyMemory<byte> FramePayload(byte[] data, ScribeFrameInfo frame)
    {
        var available = Math.Max(0, Math.Min((long)frame.DeclaredLength, data.Length - (long)frame.PayloadOffset));
        return data.AsMemory(frame.PayloadOffset, (int)available);
    }

    private static string InspectJson(IReadOnlyList<ScribeInspectEntry> entries) =>
        JsonSerializer.Serialize(new
        {
            entries = InspectEntryObjects(entries),
        }, JsonOptions);

    private static object[] InspectEntryObjects(IReadOnlyList<ScribeInspectEntry> entries) =>
        entries.Select(entry => (object)new
        {
            offset = entry.Offset,
            endOffset = entry.EndOffset,
            path = entry.Path,
            description = entry.Description,
            preview = entry.Preview,
            marker = entry.IsMarker,
        }).ToArray();

    // ------------------------------------------------------------------ schema

    private static int Schema(string[] args)
    {
        if (args.Length == 0 || (args[0] is not ("json" or "ts" or "python" or "go" or "rust" or "dart" or "kotlin" or "csharp" or "proto" or "ts-model" or "python-model" or "go-model")))
        {
            throw new UsageException("streamscribe schema needs a format: json, ts, python, go, rust, dart, kotlin, csharp, proto, ts-model, python-model or go-model.");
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

    private static int ScanFrames(string[] args)
    {
        var parsed = Parse(args, ["prefix", "endian", "offset", "length"], ["json"]);
        RequirePositionals(parsed, 1, 1, "scan CAPTURE [--prefix u8|u16|u32] [--endian little|big] [--json] [--offset N] [--length N]");
        var data = Slice(File.ReadAllBytes(parsed.Positional[0]), parsed);
        var frames = ScribeFraming.ScanFrames(data, FramingOptions(parsed));
        var truncated = frames.Any(frame => frame.IsTruncated);

        if (parsed.Flags.Contains("json"))
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                frames = frames.Select(frame => new
                {
                    index = frame.Index,
                    offset = frame.Offset,
                    headerLength = frame.HeaderLength,
                    payloadOffset = frame.PayloadOffset,
                    declaredLength = frame.DeclaredLength,
                    totalLength = frame.TotalLength,
                    truncated = frame.IsTruncated,
                }).ToArray(),
                truncated,
            }, JsonOptions));
        }
        else if (frames.Count == 0)
        {
            Console.WriteLine("(no frames)");
        }
        else
        {
            foreach (var frame in frames)
            {
                Console.WriteLine(
                    $"#{frame.Index} offset={frame.Offset} header={frame.HeaderLength} payload={frame.PayloadOffset} " +
                    $"declared={frame.DeclaredLength} total={frame.TotalLength}{(frame.IsTruncated ? " TRUNCATED" : "")}");
            }
        }

        return truncated ? 1 : 0;
    }

    private static int ScanTagged(string[] args)
    {
        var parsed = Parse(args, ["offset", "length"], ["json"]);
        RequirePositionals(parsed, 1, 1, "scan-tagged CAPTURE [--json] [--offset N] [--length N]");
        var data = Slice(File.ReadAllBytes(parsed.Positional[0]), parsed);
        var fields = ScribeTagged.ScanFields(data);
        var bad = fields.Any(field => field.IsTruncated || field.IsOutOfOrder);

        if (parsed.Flags.Contains("json"))
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                fields = fields.Select(field => new
                {
                    index = field.Index,
                    tag = field.Tag,
                    offset = field.Offset,
                    headerLength = field.HeaderLength,
                    payloadOffset = field.PayloadOffset,
                    declaredLength = field.DeclaredLength,
                    truncated = field.IsTruncated,
                    outOfOrder = field.IsOutOfOrder,
                }).ToArray(),
                ok = !bad,
            }, JsonOptions));
        }
        else if (fields.Count == 0)
        {
            Console.WriteLine("(no tagged fields)");
        }
        else
        {
            foreach (var field in fields)
            {
                var suffix = field.IsTruncated ? " TRUNCATED" : field.IsOutOfOrder ? " OUT-OF-ORDER" : "";
                Console.WriteLine(
                    $"#{field.Index} tag={field.Tag} offset={field.Offset} header={field.HeaderLength} payload={field.PayloadOffset} " +
                    $"declared={field.DeclaredLength}{suffix}");
            }
        }

        return bad ? 1 : 0;
    }

    // ---------------------------------------------------------------- hexdump

    private static int HexDump(string[] args)
    {
        var parsed = Parse(args, ["offset", "length", "width"], []);
        RequirePositionals(parsed, 1, 1, "hexdump CAPTURE [--offset N] [--length N] [--width N]");
        var data = Slice(File.ReadAllBytes(parsed.Positional[0]), parsed);
        var width = GetInt(parsed, "width", 16);
        if (width is < 1 or > 64)
        {
            throw new UsageException("--width must be between 1 and 64.");
        }

        var builder = new StringBuilder();
        for (var row = 0; row < data.Length; row += width)
        {
            builder.Append(row.ToString("X8", CultureInfo.InvariantCulture)).Append("  ");
            var ascii = new StringBuilder(width);
            for (var column = 0; column < width; column++)
            {
                var at = row + column;
                if (at < data.Length)
                {
                    var value = data[at];
                    builder.Append(value.ToString("X2", CultureInfo.InvariantCulture)).Append(' ');
                    ascii.Append(value is >= 32 and <= 126 ? (char)value : '.');
                }
                else
                {
                    builder.Append("   ");
                    ascii.Append(' ');
                }
            }

            builder.Append(" |").Append(ascii).Append('|').AppendLine();
        }

        Console.Write(builder.ToString());
        return 0;
    }

    // ------------------------------------------------------------------ helpers

    // ------------------------------------------------------------ watch / vectors / compat

    private static int Watch(string[] args)
    {
        var parsed = Parse(args, ["prefix", "endian", "count", "poll-ms"], ["from-start", "json"]);
        RequirePositionals(parsed, 3, 3, "watch DLL TYPE CAPTURE [--prefix u8|u16|u32] [--endian little|big] [--count N] [--poll-ms N] [--from-start] [--json]");
        var type = LoadModel(parsed.Positional[0], parsed.Positional[1]);
        var path = parsed.Positional[2];
        var framing = FramingOptions(parsed);
        var maxFrames = GetInt(parsed, "count", 0);
        var pollMs = Math.Max(10, GetInt(parsed, "poll-ms", 250));
        var json = parsed.Flags.Contains("json");
        var fromStart = parsed.Flags.Contains("from-start");

        var cancelled = false;
        Console.CancelKeyPress += (_, e) =>
        {
            cancelled = true;
            e.Cancel = true;
        };

        var seenFrames = 0;
        var initialized = false;
        while (!cancelled && (maxFrames <= 0 || seenFrames < maxFrames))
        {
            byte[] data;
            try
            {
                data = File.ReadAllBytes(path);
            }
            catch (IOException)
            {
                data = []; // Capture not created yet; keep waiting.
            }

            if (data.Length > 0 || initialized)
            {
                var frames = ScribeFraming.ScanFrames(data, framing);
                if (!initialized)
                {
                    initialized = true;
                    if (!fromStart)
                    {
                        seenFrames = Enumerable.Count(frames, frame => !frame.IsTruncated);
                    }
                }

                for (var i = seenFrames; i < frames.Count && !frames[i].IsTruncated; i++)
                {
                    var frame = frames[i];
                    try
                    {
                        var payload = FramePayload(data, frame);
                        if (json)
                        {
                            Console.WriteLine(JsonSerializer.Serialize(new
                            {
                                index = frame.Index,
                                offset = frame.Offset,
                                declaredLength = frame.DeclaredLength,
                                entries = InspectEntryObjects(ScribeDebug.InspectEntries(type, payload)),
                            }));
                        }
                        else
                        {
                            Console.WriteLine($"== frame {frame.Index} (offset {frame.Offset}, {frame.DeclaredLength} bytes) ==");
                            Console.WriteLine(ScribeDebug.Inspect(type, payload));
                            Console.WriteLine();
                        }
                    }
                    catch (Exception ex) when (ex is ScribeSerializationException or EndOfStreamException or InvalidDataException or ArgumentException)
                    {
                        Console.Error.WriteLine($"frame {frame.Index} decode failed: {ex.Message}");
                    }

                    seenFrames++;
                    if (maxFrames > 0 && seenFrames >= maxFrames)
                    {
                        break;
                    }
                }
            }

            Thread.Sleep(pollMs);
        }

        return 0;
    }

    private static int Vectors(string[] args)
    {
        var parsed = Parse(args, ["out"], ["all"]);
        RequirePositionals(parsed, 1, int.MaxValue, "vectors DLL [--out DIR] [TYPE ...] [--all]");
        var types = ResolveTypes(parsed.Positional[0], parsed.Positional.Skip(1).ToArray(), parsed.Flags.Contains("all"));
        var outDir = GetOption(parsed, "out") ?? "vectors";
        Directory.CreateDirectory(outDir);

        var serialize = typeof(ScribeSerializer).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .First(method => method.Name == "Serialize" && method.IsGenericMethodDefinition && method.GetParameters().Length == 1);
        var manifest = new StringBuilder();
        manifest.AppendLine("# StreamScribe conformance vectors (raw payloads, no framing) — generated by 'streamscribe vectors'.");
        foreach (var type in types)
        {
            var sample = CreateSampleValue(type, new HashSet<Type>(), 0)
                ?? throw new InvalidOperationException($"vectors: could not create a sample instance of {type.FullName}.");
            byte[] bytes;
            try
            {
                bytes = (byte[])serialize.MakeGenericMethod(type).Invoke(null, [sample])!;
            }
            catch (TargetInvocationException exception) when (exception.InnerException is not null)
            {
                throw exception.InnerException;
            }

            var fileName = (type.Name.Replace('+', '_')) + ".bin";
            File.WriteAllBytes(Path.Combine(outDir, fileName), bytes);
            var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            manifest.AppendLine($"{type.FullName} {fileName} {bytes.Length} {hash}");
            Console.WriteLine($"wrote {Path.Combine(outDir, fileName)} ({bytes.Length} bytes)");
        }

        File.WriteAllText(Path.Combine(outDir, "manifest.txt"), manifest.ToString());
        return 0;
    }

    private static object? CreateSampleValue(Type type, HashSet<Type> active, int depth)
    {
        var underlying = Nullable.GetUnderlyingType(type);
        if (underlying is not null)
        {
            return CreateSampleValue(underlying, active, depth);
        }

        if (type == typeof(string))
        {
            return "sample";
        }

        if (type == typeof(Guid))
        {
            return Guid.Parse("11111111-2222-3333-4444-555555555555");
        }

        if (type == typeof(DateTime))
        {
            return new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        }

        if (type == typeof(DateTimeOffset))
        {
            return new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        }

        if (type == typeof(TimeSpan))
        {
            return TimeSpan.FromSeconds(90);
        }

        if (type.IsEnum)
        {
            var values = Enum.GetValues(type);
            return values.Length > 0 ? values.GetValue(0) : Activator.CreateInstance(type);
        }

        if (type == typeof(byte[]))
        {
            return new byte[] { 1, 2, 3 };
        }

        if (type.IsArray)
        {
            var elementType = type.GetElementType()!;
            var array = Array.CreateInstance(elementType, 2);
            array.SetValue(CreateSampleValue(elementType, active, depth + 1), 0);
            array.SetValue(CreateSampleValue(elementType, active, depth + 1), 1);
            return array;
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
        {
            var elementType = type.GetGenericArguments()[0];
            var list = (System.Collections.IList)Activator.CreateInstance(type)!;
            list.Add(CreateSampleValue(elementType, active, depth + 1));
            list.Add(CreateSampleValue(elementType, active, depth + 1));
            return list;
        }

        if (type == typeof(bool))
        {
            return true;
        }

        if (type == typeof(char))
        {
            return 'A';
        }

        if (type.FullName == "System.Half")
        {
            return (object)(Half)1.5f;
        }

        if (type.IsPrimitive || type == typeof(decimal))
        {
            return Convert.ChangeType(1, type, CultureInfo.InvariantCulture);
        }

        object instance;
        try
        {
            instance = Activator.CreateInstance(type)
                ?? throw new InvalidOperationException($"vectors: could not create a sample instance of {type.FullName}.");
        }
        catch (Exception ex) when (ex is MissingMethodException or TargetInvocationException or MemberAccessException)
        {
            throw new InvalidOperationException($"vectors: could not create a sample instance of {type.FullName}: {ex.Message}");
        }

        if (depth > 3 || !active.Add(type))
        {
            return instance;
        }

        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        foreach (var property in type.GetProperties(flags))
        {
            if (!property.CanWrite || property.GetIndexParameters().Length > 0)
            {
                continue;
            }

            try
            {
                property.SetValue(instance, CreateSampleValue(property.PropertyType, active, depth + 1));
            }
            catch (Exception ex) when (ex is TargetInvocationException or ArgumentException or InvalidOperationException)
            {
                // Best effort: leave the member at its default.
            }
        }

        foreach (var field in type.GetFields(flags))
        {
            if (field.Name.Contains('>') || field.IsInitOnly)
            {
                continue; // Skip compiler backing fields and readonly fields.
            }

            try
            {
                field.SetValue(instance, CreateSampleValue(field.FieldType, active, depth + 1));
            }
            catch (Exception ex) when (ex is TargetInvocationException or ArgumentException or InvalidOperationException)
            {
                // Best effort: leave the member at its default.
            }
        }

        active.Remove(type);
        return instance;
    }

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
