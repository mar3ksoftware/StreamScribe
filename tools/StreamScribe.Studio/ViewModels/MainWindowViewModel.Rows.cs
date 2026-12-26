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

/// <summary>One row in the frames list.</summary>
public sealed class FrameRow : INotifyPropertyChanged
{
    private bool _isBookmarked;
    private string _noteText = "";

    /// <summary>Raised when a bound property changes.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The scanned frame behind this row.</summary>
    public required ScribeFrameInfo Info { get; init; }

    /// <summary>Whether the user bookmarked this frame (session-shareable).</summary>
    public bool IsBookmarked
    {
        get => _isBookmarked;
        set
        {
            if (_isBookmarked == value)
            {
                return;
            }

            _isBookmarked = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsBookmarked)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Display)));
        }
    }

    /// <summary>User note attached to this frame (session-shareable).</summary>
    public string NoteText
    {
        get => _noteText;
        set
        {
            if (_noteText == value)
            {
                return;
            }

            _noteText = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NoteText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Display)));
        }
    }

    private string? _sourceTimeText;

    /// <summary>Packet capture time for pcap-sourced frames (null for plain captures).</summary>
    public string? SourceTimeText
    {
        get => _sourceTimeText;
        set
        {
            if (_sourceTimeText == value)
            {
                return;
            }

            _sourceTimeText = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SourceTimeText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Display)));
        }
    }

    /// <summary>One-line summary for the list.</summary>
    public string Display
    {
        get
        {
            var core = Info.IsTruncated
                ? $"#{Info.Index}  @{Info.Offset}  TRUNCATED (declared {Info.DeclaredLength} B)"
                : $"#{Info.Index}  @{Info.Offset}  {Info.DeclaredLength} B payload";
            if (_isBookmarked)
            {
                core = "★ " + core;
            }

            if (_noteText.Length > 0)
            {
                core += $" · note: {_noteText}";
            }

            if (_sourceTimeText is not null)
            {
                core += $" · {_sourceTimeText}";
            }

            return core;
        }
    }
}

/// <summary>One row in the tagged-fields list.</summary>
public sealed class TaggedFieldRow : INotifyPropertyChanged
{
    private bool _isBookmarked;
    private string _noteText = "";

    /// <summary>Raised when a bound property changes.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The scanned tagged field behind this row.</summary>
    public required ScribeTaggedFieldInfo Info { get; init; }

    /// <summary>Whether the user bookmarked this field (session-shareable).</summary>
    public bool IsBookmarked
    {
        get => _isBookmarked;
        set
        {
            if (_isBookmarked == value)
            {
                return;
            }

            _isBookmarked = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsBookmarked)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Display)));
        }
    }

    /// <summary>User note attached to this field (session-shareable).</summary>
    public string NoteText
    {
        get => _noteText;
        set
        {
            if (_noteText == value)
            {
                return;
            }

            _noteText = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NoteText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Display)));
        }
    }

    /// <summary>One-line summary for the list.</summary>
    public string Display
    {
        get
        {
            var core =
                Info.IsTruncated ? $"#{Info.Index}  @{Info.Offset}  tag {Info.Tag}  TRUNCATED (declared {Info.DeclaredLength} B)" :
                Info.IsOutOfOrder ? $"#{Info.Index}  @{Info.Offset}  tag {Info.Tag}  OUT OF ORDER" :
                $"#{Info.Index}  @{Info.Offset}  tag {Info.Tag}  {Info.DeclaredLength} B payload";
            if (_isBookmarked)
            {
                core = "★ " + core;
            }

            if (_noteText.Length > 0)
            {
                core += $" · note: {_noteText}";
            }

            return core;
        }
    }
}

/// <summary>Syntax highlighting mode for schema preview text rows.</summary>
public enum SchemaSyntax
{
    /// <summary>No highlighting (plain text).</summary>
    None,

    /// <summary>JSON highlighting.</summary>
    Json,

    /// <summary>TypeScript highlighting.</summary>
    TypeScript,

    /// <summary>Python highlighting.</summary>
    Python,

    /// <summary>Go highlighting.</summary>
    Go,

    /// <summary>Rust highlighting.</summary>
    Rust,

    /// <summary>Dart highlighting.</summary>
    Dart,

    /// <summary>Kotlin highlighting.</summary>
    Kotlin,

    /// <summary>C# highlighting (generated models from schema import).</summary>
    CSharp,
}

/// <summary>One colored run of a syntax-highlighted text row.</summary>
public sealed class SchemaRunRow
{
    /// <summary>The run text.</summary>
    public required string Text { get; init; }

    /// <summary>The run foreground brush.</summary>
    public required IBrush Brush { get; init; }
}

/// <summary>One row in the decoded-entries list.</summary>
public sealed class EntryRow
{
    /// <summary>The structured inspect entry behind this row, when it has one.</summary>
    public ScribeInspectEntry? Entry { get; init; }

    /// <summary>One-line rendering of the entry (short member path, description, value).</summary>
    public required string Display { get; init; }

    /// <summary>Member path relative to the selected root type (for example <c>Header.Magic</c>).</summary>
    public string ShortPath { get; init; } = "";

    /// <summary>Whether this row has a member path line (text rows such as schema output do not).</summary>
    public bool HasShortPath => ShortPath.Length > 0;

    /// <summary>Syntax-highlighted runs for text rows (empty for decoded member rows).</summary>
    public IReadOnlyList<SchemaRunRow> Runs { get; init; } = Array.Empty<SchemaRunRow>();

    /// <summary>Whether this row carries syntax-highlighted runs.</summary>
    public bool HasRuns => Runs.Count > 0;

    /// <summary>Whether this row renders as plain detail text (no highlighted runs).</summary>
    public bool NoRuns => !HasRuns;

    /// <summary>Builds a plain text row (schema preview, baseline messages, errors).</summary>
    public static EntryRow FromText(string text, SchemaSyntax syntax = SchemaSyntax.None) => new()
    {
        Display = text,
        Detail = text,
        Runs = syntax == SchemaSyntax.None ? Array.Empty<SchemaRunRow>() : SchemaHighlighter.Highlight(text, syntax),
    };

    /// <summary>Encoding description plus decoded value (for example <c>Int32 (Little) = 42</c>).</summary>
    public string Detail { get; init; } = "";

    /// <summary>Capture offset label for the row (for example <c>@42</c>), or an em dash for markers.</summary>
    public string OffsetText { get; init; } = "";

    /// <summary>Extra left margin for nested members.</summary>
    public Thickness IndentMargin { get; init; } = new Thickness(0);

    /// <summary>Builds a row from a structured inspect entry.</summary>
    public static EntryRow FromEntry(ScribeInspectEntry entry, string? rootFullName = null)
    {
        var shortPath = ShortenPath(entry.Path, rootFullName);
        var detail = entry.IsMarker
            ? $"<{entry.Description}>"
            : entry.Description + (entry.Preview is null ? "" : $" = {entry.Preview}");
        var depth = Math.Min(4, Math.Max(0, shortPath.Split('[')[0].Count(c => c == '.')));
        var indent = new string(' ', depth * 2);
        return new EntryRow
        {
            Entry = entry,
            Display = $"{indent}{shortPath} : {detail}",
            ShortPath = shortPath,
            Detail = detail,
            OffsetText = entry.IsMarker ? "—" : $"@{entry.Offset}",
            IndentMargin = new Thickness(depth * 14, 0, 0, 0),
        };
    }

    private static string ShortenPath(string path, string? rootFullName)
    {
        if (rootFullName is not null)
        {
            foreach (var prefix in new[] { rootFullName + ".", rootFullName.Replace('+', '.') + "." })
            {
                if (path.StartsWith(prefix, StringComparison.Ordinal))
                {
                    return path[prefix.Length..];
                }
            }
        }

        var segments = path.Split('.');
        return segments.Length > 2 ? string.Join(".", segments[^2..]) : path;
    }
}

/// <summary>One contiguous segment of a hex line, highlightable when the selected entry covers it.</summary>
public sealed class HexSegmentRow : INotifyPropertyChanged
{
    private static readonly IBrush HighlightBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xAA, 0x00));
    private static readonly IBrush SearchBrush = new SolidColorBrush(Color.FromArgb(0x77, 0xC2, 0x6E, 0xFF));
    private bool _isHighlighted;
    private bool _isSearchHighlighted;

    /// <summary>Raised when a bound property changes.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The segment text (hex bytes with separators, or ASCII characters).</summary>
    public required string Text { get; init; }

    /// <summary>Whether the selected decoded entry covers this segment's bytes.</summary>
    public bool IsHighlighted
    {
        get => _isHighlighted;
        set
        {
            if (_isHighlighted == value)
            {
                return;
            }

            _isHighlighted = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsHighlighted)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Background)));
        }
    }

    /// <summary>Whether a hex-search hit covers this segment's bytes (violet; wins over the member highlight).</summary>
    public bool IsSearchHighlighted
    {
        get => _isSearchHighlighted;
        set
        {
            if (_isSearchHighlighted == value)
            {
                return;
            }

            _isSearchHighlighted = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSearchHighlighted)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Background)));
        }
    }

    /// <summary>Segment background: search brush, else member highlight brush, else transparent.</summary>
    public IBrush? Background => IsSearchHighlighted ? SearchBrush : IsHighlighted ? HighlightBrush : null;
}

/// <summary>
/// One line of the hex pane: either a 16-byte line rendered from highlightable
/// hex/ASCII segments, or a plain text note (empty capture, display cap).
/// </summary>
public sealed class HexLineRow : INotifyPropertyChanged
{
    private ObservableCollection<HexSegmentRow> _hexSegments = new();
    private ObservableCollection<HexSegmentRow> _asciiSegments = new();

    /// <summary>Raised when a bound property changes.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Byte offset (in capture coordinates) where this line starts.</summary>
    public required int Offset { get; init; }

    /// <summary>Formatted offset label for byte lines (for example <c>00000004</c>).</summary>
    public string OffsetText { get; init; } = "";

    /// <summary>Text for non-byte lines.</summary>
    public string Text { get; init; } = "";

    /// <summary>Whether this is a byte line rendered from segments.</summary>
    public bool IsByteLine { get; init; }

    /// <summary>Whether this is a plain text line.</summary>
    public bool IsTextLine => !IsByteLine;

    /// <summary>Per-byte hex chunks (hex pair plus separators), in line order.</summary>
    public string[] HexParts { get; init; } = Array.Empty<string>();

    /// <summary>Per-byte ASCII characters, in line order.</summary>
    public string[] AsciiParts { get; init; } = Array.Empty<string>();

    /// <summary>Hex segments: runs of equally-highlighted bytes.</summary>
    public ObservableCollection<HexSegmentRow> HexSegments
    {
        get => _hexSegments;
        private set
        {
            _hexSegments = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HexSegments)));
        }
    }

    /// <summary>ASCII segments: runs of equally-highlighted bytes, wrapped in pipes.</summary>
    public ObservableCollection<HexSegmentRow> AsciiSegments
    {
        get => _asciiSegments;
        private set
        {
            _asciiSegments = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AsciiSegments)));
        }
    }

    /// <summary>Rebuilds the segments, highlighting line-relative bytes: member range <c>[start, end)</c> and search range <c>[searchStart, searchEnd)</c> (empty when negative).</summary>
    public void RebuildSegments(int highlightedStart, int highlightedEnd, int searchStart = -1, int searchEnd = -1)
    {
        if (!IsByteLine)
        {
            return;
        }

        HexSegments = BuildSegments(HexParts, highlightedStart, highlightedEnd, searchStart, searchEnd, ascii: false);
        AsciiSegments = BuildSegments(AsciiParts, highlightedStart, highlightedEnd, searchStart, searchEnd, ascii: true);
    }

    /// <summary>Clears any byte highlighting on this line.</summary>
    public void ClearHighlight() => RebuildSegments(-1, -1);

    private static ObservableCollection<HexSegmentRow> BuildSegments(string[] parts, int start, int end, int searchStart, int searchEnd, bool ascii)
    {
        var result = new ObservableCollection<HexSegmentRow>();
        var i = 0;
        while (i < parts.Length)
        {
            var highlighted = start <= i && i < end;
            var searched = searchStart <= i && i < searchEnd;
            var text = "";
            while (i < parts.Length && (start <= i && i < end) == highlighted && (searchStart <= i && i < searchEnd) == searched)
            {
                text += parts[i];
                i++;
            }

            result.Add(new HexSegmentRow { Text = text, IsHighlighted = highlighted, IsSearchHighlighted = searched });
        }

        if (ascii && result.Count > 0)
        {
            var first = result[0];
            result[0] = new HexSegmentRow { Text = "|" + first.Text, IsHighlighted = first.IsHighlighted, IsSearchHighlighted = first.IsSearchHighlighted };
            var last = result[^1];
            result[^1] = new HexSegmentRow { Text = last.Text + "|", IsHighlighted = last.IsHighlighted, IsSearchHighlighted = last.IsSearchHighlighted };
        }

        return result;
    }
}

/// <summary>One tracked hex edit: bytes replaced at a capture offset.</summary>
public sealed class HexEditRecord
{
    /// <summary>Capture offset where the replacement happened.</summary>
    public required int Offset { get; init; }

    /// <summary>The bytes that were there before the edit.</summary>
    public required byte[] OldBytes { get; init; }

    /// <summary>The bytes the edit wrote.</summary>
    public required byte[] NewBytes { get; init; }
}

