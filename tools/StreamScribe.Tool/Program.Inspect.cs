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

}
