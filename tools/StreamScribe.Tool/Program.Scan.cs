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

}
