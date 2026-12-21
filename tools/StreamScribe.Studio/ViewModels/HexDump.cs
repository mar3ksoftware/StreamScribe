using System.Text;

namespace StreamScribe.Studio.ViewModels;

/// <summary>One byte cell of a hex line: its hex pair and ASCII rendering.</summary>
public sealed class HexCellData
{
    /// <summary>Payload-relative byte index (line start index plus column).</summary>
    public required int Index { get; init; }

    /// <summary>Two-digit hex text, or two spaces for padding past the end of a partial last line.</summary>
    public required string Hex { get; init; }

    /// <summary>Single ASCII character (printable byte or <c>.</c>), or a space for padding.</summary>
    public required string Ascii { get; init; }
}

/// <summary>One hex-pane line: either a 16-byte line with cells, or a plain text note.</summary>
public sealed class HexLineData
{
    /// <summary>Capture offset where this line starts.</summary>
    public required int Offset { get; init; }

    /// <summary>Whether this is a byte line (with cells) rather than a text note.</summary>
    public bool IsByteLine { get; init; }

    /// <summary>Text for non-byte lines (empty-capture / display-cap notes).</summary>
    public string Text { get; init; } = "";

    /// <summary>The line's byte cells (16 for byte lines, empty for text notes).</summary>
    public IReadOnlyList<HexCellData> Cells { get; init; } = Array.Empty<HexCellData>();
}

/// <summary>Renders a classic offset/hex/ASCII dump for the hex pane.</summary>
internal static class HexDump
{
    private const int MaxShownBytes = 256 * 1024;

    /// <summary>Formats <paramref name="data"/> (shown starting at <paramref name="baseOffset"/>) as 16-byte lines.</summary>
    public static string Format(ReadOnlySpan<byte> data, int baseOffset)
    {
        return string.Join("\n", FormatLines(data, baseOffset));
    }

    /// <summary>
    /// Formats <paramref name="data"/> as individual 16-byte text lines; line
    /// <c>i</c> covers bytes <c>[i * 16, i * 16 + 16)</c> of the shown data.
    /// The last line notes any bytes beyond the display cap.
    /// </summary>
    public static IReadOnlyList<string> FormatLines(ReadOnlySpan<byte> data, int baseOffset)
    {
        return FormatCellLines(data, baseOffset)
            .Select(line => line.IsByteLine ? FormatByteLine(line) : line.Text)
            .ToArray();
    }

    /// <summary>
    /// Formats <paramref name="data"/> as structured lines with per-byte cells,
    /// so callers can highlight individual bytes (the hex pane highlights only
    /// the selected member's span). Same layout and 256 KiB cap as
    /// <see cref="FormatLines"/>.
    /// </summary>
    public static IReadOnlyList<HexLineData> FormatCellLines(ReadOnlySpan<byte> data, int baseOffset)
    {
        if (data.Length == 0)
        {
            return new[] { new HexLineData { Offset = baseOffset, Text = "(empty)" } };
        }

        var shown = data.Length > MaxShownBytes ? data[..MaxShownBytes] : data;
        var lines = new List<HexLineData>();
        for (var row = 0; row < shown.Length; row += 16)
        {
            var cells = new List<HexCellData>(16);
            for (var i = 0; i < 16; i++)
            {
                var at = row + i;
                if (at < shown.Length)
                {
                    var value = shown[at];
                    cells.Add(new HexCellData
                    {
                        Index = at,
                        Hex = value.ToString("x2"),
                        Ascii = value is >= 0x20 and < 0x7F ? ((char)value).ToString() : ".",
                    });
                }
                else
                {
                    cells.Add(new HexCellData { Index = at, Hex = "  ", Ascii = " " });
                }
            }

            lines.Add(new HexLineData
            {
                Offset = baseOffset + row,
                IsByteLine = true,
                Cells = cells,
            });
        }

        if (shown.Length < data.Length)
        {
            lines.Add(new HexLineData
            {
                Offset = baseOffset + shown.Length,
                Text = $"... ({data.Length - shown.Length} more bytes not shown)",
            });
        }

        return lines;
    }

    private static string FormatByteLine(HexLineData line)
    {
        var builder = new StringBuilder();
        builder.Append(line.Offset.ToString("x8")).Append("  ");
        foreach (var cell in line.Cells)
        {
            builder.Append(cell.Hex).Append(' ');
            if (cell.Index % 16 == 7)
            {
                builder.Append(' ');
            }
        }

        builder.Append(" |");
        foreach (var cell in line.Cells)
        {
            builder.Append(cell.Ascii);
        }

        builder.Append('|');
        return builder.ToString();
    }
}
