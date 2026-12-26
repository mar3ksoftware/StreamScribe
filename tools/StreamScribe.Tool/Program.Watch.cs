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

}
