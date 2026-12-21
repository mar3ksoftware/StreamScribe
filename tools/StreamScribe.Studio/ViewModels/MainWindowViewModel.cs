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

/// <summary>
/// State and operations behind the main window: assembly/type loading, capture
/// loading (static files, the in-memory demo, or live sources: file tail, TCP
/// listener, serial port), frame/tagged scanning, structured decoding with
/// hex-view synchronization, baseline checks, and schema preview.
/// </summary>
public sealed class MainWindowViewModel : INotifyPropertyChanged
{
    private readonly object _captureLock = new();
    private readonly List<byte> _captureBytes = new();
    private byte[]? _capture;
    private string _assemblyPath = "(no assembly loaded)";
    private string _capturePath = "(no capture loaded)";
    private Type? _selectedType;
    private string _selectedPrefix = "U32";
    private string _selectedEndian = "Little";
    private string _selectedCaptureMode = "Frames";
    private FrameRow? _selectedFrame;
    private TaggedFieldRow? _selectedTaggedField;
    private EntryRow? _selectedEntry;
    private HexLineRow? _selectedHexLine;
    private string _statusText = "Ready. Open a model assembly and a capture, load the demo capture, or start a live source.";
    private string _selectedLiveKind = "File tail";
    private string _liveTarget = "";
    private string? _selectedSerialPort;
    private int _selectedBaudRate = 115200;
    private bool _followLatest = true;
    private bool _isLive;
    private CancellationTokenSource? _liveCts;
    private object? _serialPort;
    private CancellationTokenSource? _serialCts;
    private static Type? _serialPortType;
    private int _rescanQueued;
    private byte[]? _compareCapture;
    private string _comparePath = "";
    private readonly List<HexEditRecord> _edits = new();
    private byte[]? _preEditCapture;
    private bool _captureIsFileBacked;
    private readonly HashSet<int> _bookmarks = new();
    private readonly Dictionary<int, string> _frameNotes = new();
    private string _frameNoteText = "";
    private string _hexSearchText = "";
    private string _selectedHexSearchMode = "Hex pattern";
    private readonly List<int> _searchHits = new();
    private int _searchHitIndex = -1;
    private bool _isHexEditorOpen;
    private string _hexEditText = "";
    private bool _isSendOpen;
    private string _sendHexText = "";
    private string _sendTarget = "127.0.0.1:9000";
    private string _selectedSendKind = "TCP";
    private readonly StudioSettings _settings;
    private IReadOnlyList<PcapPayloadSegment> _pcapSegments = Array.Empty<PcapPayloadSegment>();
    private int _hexPage;

    /// <summary>Bytes shown per hex page (1024 sixteen-byte lines).</summary>
    private const int HexPageBytes = 16 * 1024;

    /// <summary>Creates the view model, mirrors persisted recent files, and enumerates serial ports.</summary>
    /// <param name="settings">Persisted preferences (window, theme, recent files); a fresh default set is used when null.</param>
    public MainWindowViewModel(StudioSettings? settings = null)
    {
        _settings = settings ?? new StudioSettings();
        _annotateModels = _settings.AnnotateModels;
        foreach (var recent in _settings.RecentFiles)
        {
            RecentFiles.Add(recent);
        }

        Frames.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasFrames));
            OnPropertyChanged(nameof(FramesHeader));
            OnPropertyChanged(nameof(FramesEmptyVisible));
        };
        TaggedFields.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasTaggedFields));
            OnPropertyChanged(nameof(FramesHeader));
            OnPropertyChanged(nameof(TaggedEmptyVisible));
        };
        Entries.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasEntries));
            OnPropertyChanged(nameof(EntriesHeader));
            OnPropertyChanged(nameof(NoEntriesVisible));
        };
        HexLines.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasHexLines));
            OnPropertyChanged(nameof(NoHexVisible));
        };
        RefreshSerialPorts();
    }

    /// <summary>Raised when a bound property changes.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Path of the loaded assembly (or a placeholder).</summary>
    public string AssemblyPath { get => _assemblyPath; private set => SetField(ref _assemblyPath, value); }

    /// <summary>Path/label of the loaded capture or live source (or a placeholder).</summary>
    public string CapturePath { get => _capturePath; private set => SetField(ref _capturePath, value); }

    /// <summary>Model types offered by the loaded assembly (plus demo types).</summary>
    public ObservableCollection<Type> Types { get; } = new();

    /// <summary>The currently selected model type.</summary>
    public Type? SelectedType
    {
        get => _selectedType;
        set
        {
            if (SetField(ref _selectedType, value))
            {
                DecodeSelected();
            }
        }
    }

    /// <summary>Length-prefix width choices for frame scanning.</summary>
    public IReadOnlyList<string> Prefixes { get; } = new[] { "U32", "U16", "U8" };

    /// <summary>The selected length-prefix width.</summary>
    public string SelectedPrefix
    {
        get => _selectedPrefix;
        set
        {
            if (SetField(ref _selectedPrefix, value))
            {
                Rescan();
            }
        }
    }

    /// <summary>Byte-order choices for frame scanning.</summary>
    public IReadOnlyList<string> Endians { get; } = new[] { "Little", "Big" };

    /// <summary>The selected byte order.</summary>
    public string SelectedEndian
    {
        get => _selectedEndian;
        set
        {
            if (SetField(ref _selectedEndian, value))
            {
                Rescan();
            }
        }
    }

    /// <summary>Capture-shape choices: length-prefixed frames or one tagged envelope.</summary>
    public IReadOnlyList<string> CaptureModes { get; } = new[] { "Frames", "Tagged fields" };

    /// <summary>The selected capture shape.</summary>
    public string SelectedCaptureMode
    {
        get => _selectedCaptureMode;
        set
        {
            if (SetField(ref _selectedCaptureMode, value))
            {
                OnPropertyChanged(nameof(IsTaggedMode));
                OnPropertyChanged(nameof(FramesVisible));
                OnPropertyChanged(nameof(FramesHeader));
                OnPropertyChanged(nameof(FramesEmptyVisible));
                OnPropertyChanged(nameof(TaggedEmptyVisible));
                Rescan();
            }
        }
    }

    /// <summary>Whether the tagged-fields pane (rather than the frames pane) is shown.</summary>
    public bool IsTaggedMode => SelectedCaptureMode == "Tagged fields";

    /// <summary>Whether the frames pane is shown.</summary>
    public bool FramesVisible => !IsTaggedMode;

    /// <summary>Header caption for the frames/tagged-fields pane, with the row count.</summary>
    public string FramesHeader => IsTaggedMode ? $"Tagged fields ({TaggedFields.Count})" : $"Frames ({Frames.Count})";

    /// <summary>Header caption for the decoded-members pane, with the row count.</summary>
    public string EntriesHeader => $"Decoded members ({Entries.Count})";

    /// <summary>Whether any frames were scanned.</summary>
    public bool HasFrames => Frames.Count > 0;

    /// <summary>Whether any tagged fields were scanned.</summary>
    public bool HasTaggedFields => TaggedFields.Count > 0;

    /// <summary>Whether any decoded entries are shown.</summary>
    public bool HasEntries => Entries.Count > 0;

    /// <summary>Whether any hex lines are shown.</summary>
    public bool HasHexLines => HexLines.Count > 0;

    /// <summary>Zero-based index of the hex page currently shown for the selected payload.</summary>
    public int HexPageIndex { get => _hexPage; private set => SetField(ref _hexPage, value); }

    /// <summary>Number of hex pages in the selected payload (16 KiB each).</summary>
    public int HexPageCount
    {
        get
        {
            var length = SelectedPayload().Length;
            return length == 0 ? 1 : (length + HexPageBytes - 1) / HexPageBytes;
        }
    }

    /// <summary>Whether the selected payload spans more than one hex page.</summary>
    public bool HasMultipleHexPages => HexPageCount > 1;

    /// <summary>Human-readable hex page position, e.g. "Page 2 of 5 · bytes 16384–32767 of 70000".</summary>
    public string HexPageLabel
    {
        get
        {
            var length = SelectedPayload().Length;
            if (length == 0)
            {
                return "Page 1 of 1";
            }

            var start = _hexPage * HexPageBytes;
            var end = Math.Min(length, start + HexPageBytes);
            return $"Page {_hexPage + 1} of {HexPageCount} · bytes {start}–{end - 1} of {length}";
        }
    }

    /// <summary>Shows the next hex page of the selected payload (no-op on the last page).</summary>
    public void NextHexPage()
    {
        if (_hexPage < HexPageCount - 1)
        {
            HexPageIndex = _hexPage + 1;
            BuildHexLines();
        }
    }

    /// <summary>Shows the previous hex page of the selected payload (no-op on the first page).</summary>
    public void PreviousHexPage()
    {
        if (_hexPage > 0)
        {
            HexPageIndex = _hexPage - 1;
            BuildHexLines();
        }
    }

    /// <summary>Whether the frames pane should show its empty-state hint.</summary>
    public bool FramesEmptyVisible => !IsTaggedMode && Frames.Count == 0;

    /// <summary>Whether the tagged-fields pane should show its empty-state hint.</summary>
    public bool TaggedEmptyVisible => IsTaggedMode && TaggedFields.Count == 0;

    /// <summary>Whether the decoded pane should show its empty-state hint.</summary>
    public bool NoEntriesVisible => Entries.Count == 0;

    /// <summary>Whether the hex pane should show its empty-state hint.</summary>
    public bool NoHexVisible => HexLines.Count == 0;

    /// <summary>Recently opened files (most recent first), mirrored into the File &gt; Recent files menu.</summary>
    public ObservableCollection<string> RecentFiles { get; } = new();

    /// <summary>Frames found in the current capture.</summary>
    public ObservableCollection<FrameRow> Frames { get; } = new();

    /// <summary>The currently selected frame.</summary>
    public FrameRow? SelectedFrame
    {
        get => _selectedFrame;
        set
        {
            if (SetField(ref _selectedFrame, value))
            {
                OnPropertyChanged(nameof(HasSelectedFrame));
                ShowSelectedFrame();
            }
        }
    }

    /// <summary>Tagged fields found in the current capture.</summary>
    public ObservableCollection<TaggedFieldRow> TaggedFields { get; } = new();

    /// <summary>The currently selected tagged field.</summary>
    public TaggedFieldRow? SelectedTaggedField
    {
        get => _selectedTaggedField;
        set
        {
            if (SetField(ref _selectedTaggedField, value))
            {
                OnPropertyChanged(nameof(HasSelectedFrame));
                ShowSelectedTaggedField();
            }
        }
    }

    /// <summary>Structured decode rows for the selected frame/field payload.</summary>
    public ObservableCollection<EntryRow> Entries { get; } = new();

    /// <summary>The currently selected decoded entry (drives the hex highlight).</summary>
    public EntryRow? SelectedEntry
    {
        get => _selectedEntry;
        set
        {
            if (SetField(ref _selectedEntry, value))
            {
                UpdateHexHighlight();
            }
        }
    }

    /// <summary>Hex-dump lines for the selected payload.</summary>
    public ObservableCollection<HexLineRow> HexLines { get; } = new();

    /// <summary>The currently selected hex line (selecting it picks the covering entry).</summary>
    public HexLineRow? SelectedHexLine
    {
        get => _selectedHexLine;
        set
        {
            if (SetField(ref _selectedHexLine, value) && value is not null)
            {
                SelectEntryCovering(value.Offset);
            }
        }
    }

    /// <summary>Status line text.</summary>
    public string StatusText { get => _statusText; private set => SetField(ref _statusText, value); }

    /// <summary>Live source kinds.</summary>
    public IReadOnlyList<string> LiveKinds { get; } = new[] { "File tail", "TCP listener", "Serial port" };

    /// <summary>The selected live source kind.</summary>
    public string SelectedLiveKind
    {
        get => _selectedLiveKind;
        set
        {
            if (SetField(ref _selectedLiveKind, value))
            {
                OnPropertyChanged(nameof(IsFileTailLive));
                OnPropertyChanged(nameof(IsTcpLive));
                OnPropertyChanged(nameof(IsSerialLive));
                if (IsSerialLive)
                {
                    RefreshSerialPorts();
                }
            }
        }
    }

    /// <summary>Whether the file-tail live source is selected (its options row is shown).</summary>
    public bool IsFileTailLive => SelectedLiveKind == "File tail";

    /// <summary>Whether the TCP listener live source is selected (its options row is shown).</summary>
    public bool IsTcpLive => SelectedLiveKind == "TCP listener";

    /// <summary>Whether the serial port live source is selected (its options row is shown).</summary>
    public bool IsSerialLive => SelectedLiveKind == "Serial port";

    /// <summary>Live target: capture file path (file tail) or TCP port number (listener). Serial uses the port/baud selectors.</summary>
    public string LiveTarget { get => _liveTarget; set => SetField(ref _liveTarget, value); }

    /// <summary>Serial port names found on this machine.</summary>
    public ObservableCollection<string> SerialPorts { get; } = new();

    /// <summary>The selected serial port.</summary>
    public string? SelectedSerialPort { get => _selectedSerialPort; set => SetField(ref _selectedSerialPort, value); }

    /// <summary>Serial baud-rate choices.</summary>
    public IReadOnlyList<int> BaudRates { get; } = new[] { 9600, 19200, 38400, 57600, 115200 };

    /// <summary>The selected serial baud rate.</summary>
    public int SelectedBaudRate { get => _selectedBaudRate; set => SetField(ref _selectedBaudRate, value); }

    /// <summary>Whether live rescans keep following the newest frame/field.</summary>
    public bool FollowLatest { get => _followLatest; set => SetField(ref _followLatest, value); }

    /// <summary>Whether a live source is currently running.</summary>
    public bool IsLive
    {
        get => _isLive;
        private set
        {
            if (SetField(ref _isLive, value))
            {
                OnPropertyChanged(nameof(LiveButtonText));
            }
        }
    }

    /// <summary>Start/stop button caption for the live source.</summary>
    public string LiveButtonText => IsLive ? "Stop live" : "Start live";

    /// <summary>Schema preview kinds.</summary>
    public IReadOnlyList<string> SchemaKinds { get; } = new[] { "JSON", "C#", "TypeScript", "Python", "Go", "Rust", "Dart", "Kotlin" };

    private string _selectedSchemaKind = "JSON";

    /// <summary>The selected schema preview kind.</summary>
    public string SelectedSchemaKind { get => _selectedSchemaKind; set => SetField(ref _selectedSchemaKind, value); }

    private bool _annotateModels;

    /// <summary>
    /// Opt-in annotated schema previews: when on, "Show schema" (and copy/save schema)
    /// emit copy-paste-ready StreamScribe model code in each language's annotated idiom
    /// (C# attributes, TypeScript <c>defineModel</c>, Python <c>@scribe_model</c> dataclasses,
    /// Go <c>scribe</c> struct tags) instead of the plain JSON projection. Formats without a
    /// StreamScribe runtime (JSON, Rust, Dart, Kotlin) keep the plain preview.
    /// </summary>
    public bool AnnotateModels
    {
        get => _annotateModels;
        set
        {
            if (SetField(ref _annotateModels, value))
            {
                _settings.AnnotateModels = value;
                _settings.Save();
            }
        }
    }

    /// <summary>Whether a frame/field is selected (enables bookmark/note buttons).</summary>
    public bool HasSelectedFrame => IsTaggedMode ? _selectedTaggedField is not null : _selectedFrame is not null;

    /// <summary>Note text being typed for the selected frame/field.</summary>
    public string FrameNoteText { get => _frameNoteText; set => SetField(ref _frameNoteText, value); }

    /// <summary>Hex search pattern text (hex bytes like <c>DE AD BE EF</c>, or literal text in Text mode).</summary>
    public string HexSearchText { get => _hexSearchText; set => SetField(ref _hexSearchText, value); }

    /// <summary>Hex search modes.</summary>
    public IReadOnlyList<string> HexSearchModes { get; } = new[] { "Hex pattern", "Text" };

    /// <summary>The selected hex search mode.</summary>
    public string SelectedHexSearchMode { get => _selectedHexSearchMode; set => SetField(ref _selectedHexSearchMode, value); }

    /// <summary>Whether the hex-editor strip is shown.</summary>
    public bool IsHexEditorOpen { get => _isHexEditorOpen; private set => SetField(ref _isHexEditorOpen, value); }

    /// <summary>Hex payload text being edited (space-separated bytes).</summary>
    public string HexEditText { get => _hexEditText; set => SetField(ref _hexEditText, value); }

    /// <summary>Whether the send/craft strip is shown.</summary>
    public bool IsSendOpen { get => _isSendOpen; private set => SetField(ref _isSendOpen, value); }

    /// <summary>Frame bytes to send, as hex text.</summary>
    public string SendHexText { get => _sendHexText; set => SetField(ref _sendHexText, value); }

    /// <summary>TCP send target as <c>host:port</c>.</summary>
    public string SendTarget { get => _sendTarget; set => SetField(ref _sendTarget, value); }

    /// <summary>Send transport choices.</summary>
    public IReadOnlyList<string> SendKinds { get; } = new[] { "TCP", "Serial" };

    /// <summary>The selected send transport.</summary>
    public string SelectedSendKind
    {
        get => _selectedSendKind;
        set
        {
            if (SetField(ref _selectedSendKind, value))
            {
                OnPropertyChanged(nameof(IsSendTcp));
                OnPropertyChanged(nameof(IsSendSerial));
                if (IsSendSerial)
                {
                    RefreshSerialPorts();
                }
            }
        }
    }

    /// <summary>Whether TCP send options are shown.</summary>
    public bool IsSendTcp => SelectedSendKind == "TCP";

    /// <summary>Whether serial send options are shown.</summary>
    public bool IsSendSerial => SelectedSendKind == "Serial";

    /// <summary>Records a successfully opened file at the front of the recent-files list (persisted via settings).</summary>
    private void NoteRecentFile(string path)
    {
        if (_settings.TouchRecent(path))
        {
            RecentFiles.Clear();
            foreach (var recent in _settings.RecentFiles)
            {
                RecentFiles.Add(recent);
            }
        }
    }

    /// <summary>Loads a model assembly and offers its [ScribeSerializable] types.</summary>
    public void LoadAssembly(string path)
    {
        var assembly = AssemblyLoader.Load(path);
        AssemblyPath = path;
        Types.Clear();
        foreach (var type in AssemblyLoader.GetLoadableTypes(assembly))
        {
            if (type.GetCustomAttributes(typeof(ScribeSerializableAttribute), inherit: false).Length > 0)
            {
                Types.Add(type);
            }
        }

        SelectedType = Types.FirstOrDefault();
        NoteRecentFile(path);
        StatusText = Types.Count == 0
            ? $"Loaded {path}: no [ScribeSerializable] types found."
            : $"Loaded {path}: {Types.Count} model type(s). Pick one, then open a capture.";
        DecodeSelected();
    }

    /// <summary>Loads capture bytes from a file and scans them.</summary>
    public void LoadCapture(string path)
    {
        StopLive();
        ResetCaptureTools();
        SetCapture(File.ReadAllBytes(path));
        _captureIsFileBacked = true;
        CapturePath = path;
        NoteRecentFile(path);
        RescanCore(null, null, false);
    }

    /// <summary>Loads a pcap/pcapng file, extracts TCP/UDP payloads and scans them as frames.</summary>
    public void LoadPcap(string path)
    {
        StopLive();
        ResetCaptureTools();
        var result = PcapReader.Read(File.ReadAllBytes(path));
        _pcapSegments = result.Segments;
        NoteRecentFile(path);
        SetCapture(result.Payload);
        _captureIsFileBacked = false;
        CapturePath = $"{path} (pcap: {result.Packets} packets, {result.PayloadPackets} with payload, {result.SkippedPackets} skipped)";
        RescanCore(null, null, false);
        StatusText = $"PCAP loaded: {result.Packets} packet(s), {result.PayloadPackets} payload packet(s), {result.SkippedPackets} skipped, {result.Payload.Length} payload byte(s) — scan with Frames shape.";
    }

    /// <summary>
    /// Builds the built-in demo capture in memory: twenty DemoPacket frames
    /// (one carrying a 20&nbsp;KB blob, so the hex paging kicks in) followed by
    /// six DemoTelemetry frames (switch the Type dropdown to decode those).
    /// Everything is deterministic — no files, no randomness.
    /// </summary>
    public void LoadDemo()
    {
        StopLive();
        ResetCaptureTools();
        Types.Clear();
        Types.Add(typeof(DemoPacket));
        Types.Add(typeof(DemoTelemetry));
        Types.Add(typeof(DemoHeader));
        _selectedType = typeof(DemoPacket);
        OnPropertyChanged(nameof(SelectedType));
        AssemblyPath = "(built-in demo models)";

        using var stream = new MemoryStream();

        void WritePacket(DemoPacket packet) =>
            ScribeFraming.WriteMessageAsync(stream, packet).GetAwaiter().GetResult();

        void WriteTelemetry(DemoTelemetry telemetry) =>
            ScribeFraming.WriteMessageAsync(stream, telemetry).GetAwaiter().GetResult();

        string[] names =
        [
            "alpha", "bravo-2", "station-Δ-01", "long-packet-name-for-padding-demo",
            "x", "node-7", "charlie", "delta-link", "echo", "foxtrot-9",
        ];
        Guid[] sessions =
        [
            Guid.Parse("00112233-4455-6677-8899-aabbccddeeff"),
            Guid.Parse("ffeeddcc-bbaa-9988-7766-554433221100"),
            Guid.Parse("12345678-9abc-def0-1357-9bdf02468ace"),
        ];

        for (int i = 0; i < 20; i++)
        {
            var scores = new List<int>();
            for (int j = 0; j < i % 6; j++)
            {
                scores.Add((i + 1) * 10 + (j % 2 == 0 ? j : -3 * j));
            }

            var samples = new List<int>();
            for (int j = 0; j < i % 5; j++)
            {
                samples.Add(100 * i + j * j - 7);
            }

            var words = new List<string>();
            for (int j = 0; j < i % 3; j++)
            {
                words.Add("w" + j);
            }

            byte[] blob = [];
            if (i == 3)
            {
                // One oversized packet so the hex pane's 16 KiB paging is visible.
                blob = new byte[20_000];
                for (int j = 0; j < blob.Length; j++)
                {
                    blob[j] = (byte)((j * 31 + 7) ^ (j >> 3));
                }
            }
            else if (i == 7)
            {
                blob = [1, 2, 3, 4, 5];
            }

            long timestampMs = 1_700_000_000_000L + i * 1000L;
            WritePacket(new DemoPacket
            {
                Id = 1000 + i,
                Name = names[i % names.Length],
                Header = new DemoHeader { Magic = 0x5C53, Version = 1 },
                Kind = (uint)(i % 4),
                Flags = (uint)(i % 8),
                Severity = (uint)((i * 3) % 8),
                HasTrailer = i % 2 == 0,
                Trailer = -7 - i,
                Scores = scores,
                Sequence = (uint)(1000 + i),
                TimestampMs = timestampMs,
                Temperature = 18.5f + i * 0.25f,
                Ratio = i / 7.0,
                SessionId = sessions[i % sessions.Length],
                CreatedAt = DateTime.UnixEpoch.AddMilliseconds(timestampMs),
                BigCounter = (ushort)(0xB000 + i),
                Ticker = "DM" + i.ToString("D6", CultureInfo.InvariantCulture),
                Tag = [(byte)i, 0xBE, 0xEF, (byte)(255 - i)],
                SampleCount = samples.Count,
                Samples = samples,
                Channel = (DemoChannel)(i % 4),
                DebugNote = "trace-" + i,
                Words = words,
                Blob = blob,
                SyncWord = 0x5C53,
                OptionalLevel = i * 3,
                OptionalNote = i % 3 == 0 ? "note-" + i : "",
            });
        }

        for (int j = 0; j < 6; j++)
        {
            var satellites = new List<byte>();
            for (int k = 0; k < j % 4 + 1; k++)
            {
                satellites.Add((byte)(4 + k * 3));
            }

            DemoSignal signal = j % 2 == 0
                ? new DemoSignalPing { Ticks = 10_000L * j + j }
                : new DemoSignalReading { Value = j * 3.25, Text = "reading-" + j };

            WriteTelemetry(new DemoTelemetry
            {
                DeviceId = (uint)(77 + j),
                Signal = signal,
                Battery = 80f - j * 2.5f,
                Satellites = satellites,
                AltitudeMeters = 512.5 + j * 13.75,
                FixTime = DateTimeOffset.UnixEpoch.AddMinutes(60 * j + 5),
                Grade = (char)('A' + j),
                Station = "STATION-7",
                Enabled = j % 2 == 0,
                Detail = "detail-" + j,
                PacketNote = "telemetry-note-" + j,
            });
        }

        SetCapture(stream.ToArray());
        _captureIsFileBacked = false;
        CapturePath = "(demo capture, generated in memory)";
        SelectedPrefix = "U32";
        SelectedEndian = "Little";
        SelectedCaptureMode = "Frames";
        RescanCore(null, null, false);
        StatusText = "Demo capture loaded: 20 DemoPacket frames, then 6 DemoTelemetry frames "
            + "(switch the Type dropdown to DemoTelemetry to decode them cleanly). "
            + "The fourth packet carries a 20 KB blob — select it to try the hex pane paging.";
    }

    /// <summary>Re-scans the current capture with the selected framing options, keeping the current selection where possible.</summary>
    public void Rescan()
    {
        RescanCore(_selectedFrame?.Info.Index, _selectedTaggedField?.Info.Index, false);
    }

    /// <summary>Sets the status line (used for dialog/file errors).</summary>
    public void SetStatus(string text) => StatusText = text;

    /// <summary>Refreshes the serial port list from the operating system.</summary>
    public void RefreshSerialPorts()
    {
        try
        {
            SerialPorts.Clear();
            var type = SerialPortType;
            if (type is not null)
            {
                var names = type.GetMethod("GetPortNames")?.Invoke(null, null) as string[]
                    ?? Array.Empty<string>();
                foreach (var name in names.OrderBy(n => n, StringComparer.Ordinal))
                {
                    SerialPorts.Add(name);
                }
            }

            if (SelectedSerialPort is null || !SerialPorts.Contains(SelectedSerialPort))
            {
                SelectedSerialPort = SerialPorts.FirstOrDefault();
            }
        }
        catch (Exception ex)
        {
            SetStatus($"Serial port enumeration failed: {ex.Message}");
        }
    }

    /// <summary>Starts or stops the selected live source.</summary>
    public void ToggleLive()
    {
        if (IsLive)
        {
            StopLive();
            StatusText = "Live source stopped.";
        }
        else
        {
            StartLive();
        }
    }

    /// <summary>Starts the selected live source (file tail, TCP listener, or serial port).</summary>
    public void StartLive()
    {
        StopLive();
        try
        {
            string kind;
            int tcpPort = 0;
            switch (SelectedLiveKind)
            {
                case "TCP listener":
                    if (!int.TryParse(LiveTarget, out tcpPort) || tcpPort is < 1 or > 65535)
                    {
                        StatusText = "Enter a TCP port number (1-65535) for the listener, then Start live.";
                        return;
                    }

                    kind = "TCP";
                    break;
                case "Serial port":
                    RefreshSerialPorts();
                    if (string.IsNullOrWhiteSpace(SelectedSerialPort))
                    {
                        StatusText = "No serial port selected (none found, or pick one from the list).";
                        return;
                    }

                    kind = "Serial";
                    break;
                default:
                    if (string.IsNullOrWhiteSpace(LiveTarget))
                    {
                        StatusText = "Enter (or browse to) a capture file path to tail, then Start live.";
                        return;
                    }

                    kind = "File";
                    break;
            }

            _liveCts = new CancellationTokenSource();
            var ct = _liveCts.Token;
            IsLive = true;

            if (kind == "Serial")
            {
                SetCapture(Array.Empty<byte>());
                CapturePath = $"{SelectedSerialPort} @ {SelectedBaudRate} baud";
                OpenSerialPort(ct);
                StatusText = $"Serial live: {CapturePath}. Received bytes are scanned as they arrive.";
            }
            else if (kind == "TCP")
            {
                SetCapture(Array.Empty<byte>());
                CapturePath = $"tcp://0.0.0.0:{tcpPort}";
                StatusText = $"Listening for a TCP connection on port {tcpPort}…";
                _ = RunTcpListenerAsync(tcpPort, ct);
            }
            else
            {
                SetCapture(Array.Empty<byte>());
                CapturePath = LiveTarget.Trim();
                StatusText = $"Tailing {CapturePath}…";
                _ = RunFileTailAsync(CapturePath, ct);
            }
        }
        catch (Exception ex)
        {
            StopLive();
            StatusText = ex.Message;
        }
    }

    /// <summary>Stops the running live source, if any.</summary>
    public void StopLive()
    {
        _liveCts?.Cancel();
        _liveCts = null;
        CloseSerialPort();
        if (_isLive)
        {
            IsLive = false;
        }
    }

    /// <summary>Verifies a baseline file against the selected model type; problems land in the decoded pane.</summary>
    public void VerifyBaselineFromFile(string path)
    {
        var type = SelectedType;
        if (type is null)
        {
            StatusText = "Select a model type first: the baseline is verified against it.";
            return;
        }

        var text = File.ReadAllText(path);
        try
        {
            ScribeDebug.VerifyBaseline(text, type);
            ShowTextLines(new[] { $"Baseline OK: {path}" }, $"Baseline verified against {type.Name}: no drift.");
        }
        catch (ScribeSerializationException ex)
        {
            var lines = ex.Message.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            ShowTextLines(lines, $"Baseline drift for {type.Name}: see the decoded pane ({lines.Length} line(s)).");
        }
    }

    /// <summary>Writes the selected type's baseline dump to a file.</summary>
    public void DumpBaselineToFile(string path)
    {
        var type = SelectedType;
        if (type is null)
        {
            StatusText = "Select a model type first: the baseline is dumped for it.";
            return;
        }

        File.WriteAllText(path, ScribeDebug.DumpBaseline(type));
        StatusText = $"Baseline for {type.Name} written to {path}.";
    }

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
    private int _searchNeedleLength;

    /// <summary>Clears per-capture tool state (compare capture, edits, bookmarks, notes, search hits).</summary>
    private void ResetCaptureTools()
    {
        _compareCapture = null;
        _comparePath = "";
        _edits.Clear();
        _preEditCapture = null;
        _captureIsFileBacked = false;
        _bookmarks.Clear();
        _frameNotes.Clear();
        _frameNoteText = "";
        _searchHits.Clear();
        _searchHitIndex = -1;
        _lastFindSignature = "";
        _searchNeedleLength = 0;
        IsHexEditorOpen = false;
        IsSendOpen = false;
        _pcapSegments = Array.Empty<PcapPayloadSegment>();
        _hexPage = 0;
    }

    private int? CurrentSelectedIndex() => IsTaggedMode
        ? _selectedTaggedField?.Info.Index
        : _selectedFrame?.Info.Index;

    private void RefreshRowAnnotations()
    {
        foreach (var row in Frames)
        {
            row.IsBookmarked = _bookmarks.Contains(row.Info.Index);
            row.NoteText = _frameNotes.TryGetValue(row.Info.Index, out var note) ? note : "";
        }

        foreach (var row in TaggedFields)
        {
            row.IsBookmarked = _bookmarks.Contains(row.Info.Index);
            row.NoteText = _frameNotes.TryGetValue(row.Info.Index, out var note) ? note : "";
        }
    }

    /// <summary>Toggles the bookmark on the selected frame/field.</summary>
    public void ToggleBookmark()
    {
        var index = CurrentSelectedIndex();
        if (index is null)
        {
            StatusText = "Select a frame or tagged field first, then Bookmark.";
            return;
        }

        if (_bookmarks.Remove(index.Value))
        {
            StatusText = $"Bookmark removed from #{index.Value}.";
        }
        else
        {
            _bookmarks.Add(index.Value);
            StatusText = $"Bookmarked #{index.Value}.";
        }

        RefreshRowAnnotations();
    }

    /// <summary>Saves the typed note onto the selected frame/field (empty text clears it).</summary>
    public void AddFrameNote()
    {
        var index = CurrentSelectedIndex();
        if (index is null)
        {
            StatusText = "Select a frame or tagged field first, then Add note.";
            return;
        }

        var note = FrameNoteText.Trim();
        if (note.Length == 0)
        {
            _frameNotes.Remove(index.Value);
            StatusText = $"Note cleared on #{index.Value}.";
        }
        else
        {
            _frameNotes[index.Value] = note;
            StatusText = $"Note saved on #{index.Value}.";
        }

        RefreshRowAnnotations();
    }

    /// <summary>Parses hex text (whitespace ignored) into bytes.</summary>
    public static byte[] ParseHexBytes(string text)
    {
        var compact = new string(text.Where(c => !char.IsWhiteSpace(c)).ToArray());
        if (compact.Length == 0)
        {
            throw new FormatException("No hex bytes given (empty after removing whitespace).");
        }

        if (compact.Length % 2 != 0)
        {
            throw new FormatException($"Hex text has odd length ({compact.Length} digits); bytes are pairs like DE AD.");
        }

        try
        {
            var bytes = new byte[compact.Length / 2];
            for (var i = 0; i < bytes.Length; i++)
            {
                bytes[i] = Convert.ToByte(compact.Substring(i * 2, 2), 16);
            }

            return bytes;
        }
        catch (FormatException)
        {
            throw new FormatException($"Invalid hex text: '{text.Trim()}'. Use pairs like DE AD BE EF.");
        }
    }

    /// <summary>Formats bytes as space-separated uppercase hex.</summary>
    public static string ToHexString(byte[] bytes) => string.Join(" ", bytes.Select(b => b.ToString("X2")));

    /// <summary>Loads a second capture to diff against the current one.</summary>
    public void LoadCompareCapture(string path)
    {
        _compareCapture = File.ReadAllBytes(path);
        _comparePath = path;
        StatusText = $"Compare capture loaded: {path} ({_compareCapture.Length} bytes). Tools → Show capture diff.";
    }

    /// <summary>Clears the compare capture.</summary>
    public void ClearCompare()
    {
        _compareCapture = null;
        _comparePath = "";
        StatusText = "Capture comparison cleared.";
    }

    /// <summary>Shows a byte-level diff between the current capture and the compare capture.</summary>
    public void ShowCaptureDiff()
    {
        if (_capture is null)
        {
            StatusText = "No capture loaded to diff.";
            return;
        }

        if (_compareCapture is null)
        {
            StatusText = "Load a compare capture first (Tools → Compare with capture…).";
            return;
        }

        var a = _capture;
        var b = _compareCapture;
        var lines = new List<string>
        {
            $"Capture diff (byte level)",
            $"A current: {a.Length} bytes — {CapturePath}",
            $"B compare: {b.Length} bytes — {_comparePath}",
        };
        var common = Math.Min(a.Length, b.Length);
        var diffCount = 0;
        var shown = 0;
        for (var i = 0; i < common; i++)
        {
            if (a[i] == b[i])
            {
                continue;
            }

            diffCount++;
            if (shown < 50)
            {
                lines.Add($"  @{i} (0x{i:X}): A={a[i]:X2} B={b[i]:X2}");
                shown++;
            }
        }

        var diffSuffix = diffCount > shown ? $" (first {shown} listed)" : "";
        lines.Add($"Differing bytes in common prefix: {diffCount} of {common}{diffSuffix}");
        if (a.Length != b.Length)
        {
            lines.Add($"Length delta: {(a.Length > b.Length ? "A is" : "B is")} {Math.Abs(a.Length - b.Length)} byte(s) longer.");
        }

        if (!IsTaggedMode)
        {
            var framesA = ScribeFraming.ScanFrames(a, CurrentFraming());
            var framesB = ScribeFraming.ScanFrames(b, CurrentFraming());
            lines.Add($"Frames: A={framesA.Count} B={framesB.Count}");
            if (SelectedFrame is not null && SelectedFrame.Info.Index < framesB.Count && SelectedFrame.Info.Index < framesA.Count)
            {
                var infoA = framesA[SelectedFrame.Info.Index];
                var infoB = framesB[SelectedFrame.Info.Index];
                var payloadA = CaptureSliceFrom(a, infoA.PayloadOffset, (int)Math.Min((long)infoA.DeclaredLength, Math.Max(0, a.Length - infoA.PayloadOffset)));
                var payloadB = CaptureSliceFrom(b, infoB.PayloadOffset, (int)Math.Min((long)infoB.DeclaredLength, Math.Max(0, b.Length - infoB.PayloadOffset)));
                var pCommon = Math.Min(payloadA.Length, payloadB.Length);
                var pDiff = 0;
                var pShown = 0;
                for (var i = 0; i < pCommon; i++)
                {
                    if (payloadA[i] == payloadB[i])
                    {
                        continue;
                    }

                    pDiff++;
                    if (pShown < 50)
                    {
                        lines.Add($"  frame #{infoA.Index} payload +{i}: A={payloadA[i]:X2} B={payloadB[i]:X2}");
                        pShown++;
                    }
                }

                lines.Add($"Selected frame #{infoA.Index} payload diff: {pDiff} differing byte(s) (A payload {payloadA.Length} B, B payload {payloadB.Length} B).");
            }
        }

        ShowTextLines(lines, $"Capture diff: {diffCount} differing byte(s) between current and compare captures.");
    }

    private static byte[] CaptureSliceFrom(byte[] data, int offset, int length)
    {
        var start = Math.Clamp(offset, 0, data.Length);
        var len = Math.Clamp(length, 0, data.Length - start);
        return data.AsSpan(start, len).ToArray();
    }

    private byte[] CaptureSlice(int offset, int length)
        => _capture is null ? Array.Empty<byte>() : CaptureSliceFrom(_capture, offset, length);

    private List<(int Index, int Offset, byte[] Payload)> PayloadsForAnalysis()
    {
        var result = new List<(int, int, byte[])>();
        if (_capture is null)
        {
            return result;
        }

        if (IsTaggedMode)
        {
            foreach (var row in TaggedFields)
            {
                var len = (int)Math.Min((long)row.Info.DeclaredLength, Math.Max(0, _capture.Length - row.Info.PayloadOffset));
                result.Add((row.Info.Index, row.Info.PayloadOffset, CaptureSlice(row.Info.PayloadOffset, len)));
            }
        }
        else
        {
            foreach (var row in Frames)
            {
                var len = (int)Math.Min((long)row.Info.DeclaredLength, Math.Max(0, _capture.Length - row.Info.PayloadOffset));
                result.Add((row.Info.Index, row.Info.PayloadOffset, CaptureSlice(row.Info.PayloadOffset, len)));
            }
        }

        return result;
    }

    private Dictionary<int, (int Offset, string? Preview)> CollectMemberValues(string path)
    {
        var values = new Dictionary<int, (int, string?)>();
        var type = SelectedType;
        if (type is null)
        {
            return values;
        }

        var payloads = PayloadsForAnalysis();
        var limit = Math.Min(payloads.Count, 10000);
        for (var i = 0; i < limit; i++)
        {
            var (index, offset, payload) = payloads[i];
            foreach (var entry in ScribeDebug.InspectEntries(type, payload))
            {
                if (!entry.IsMarker && entry.Path == path)
                {
                    values[index] = (offset, entry.Preview);
                    break;
                }
            }
        }

        return values;
    }

    /// <summary>Watches the selected member's value across every frame/field.</summary>
    public void ShowFieldWatch()
    {
        var path = SelectedEntry?.Entry?.Path;
        if (SelectedType is null)
        {
            StatusText = "Select a model type first: field watch decodes with it.";
            return;
        }

        if (string.IsNullOrEmpty(path))
        {
            StatusText = "Select a decoded member first (click one in the Decoded pane), then Watch selected member.";
            return;
        }

        var values = CollectMemberValues(path);
        var lines = new List<string> { $"Watch: {path} across {PayloadsForAnalysis().Count} frame(s)/field(s)" };
        foreach (var (index, (offset, preview)) in values.OrderBy(kv => kv.Key))
        {
            lines.Add($"  #{index} @{offset}: {preview ?? "(null)"}");
        }

        if (values.Count == 0)
        {
            lines.Add("  (member never decoded — wrong type for this capture, or absent in every payload)");
        }

        ShowTextLines(lines, $"Field watch '{path}': {values.Count} value(s) shown.");
    }

    /// <summary>Shows capture statistics: frame sizes, histogram, and value counts for the selected member.</summary>
    public void ShowCaptureStats()
    {
        var payloads = PayloadsForAnalysis();
        if (payloads.Count == 0)
        {
            StatusText = "No frames/fields scanned yet: load a capture first.";
            return;
        }

        var sizes = payloads.Select(p => p.Payload.Length).ToArray();
        var truncated = IsTaggedMode
            ? TaggedFields.Count(r => r.Info.IsTruncated || r.Info.IsOutOfOrder)
            : Frames.Count(r => r.Info.IsTruncated);
        var lines = new List<string>
        {
            "Capture statistics",
            $"  {(IsTaggedMode ? "Tagged fields" : "Frames")}: {payloads.Count}" + (truncated > 0 ? $" ({truncated} truncated/problem)" : ""),
            $"  Capture bytes: {_capture?.Length ?? 0}",
            $"  Payload sizes (B): min {sizes.Min()}, max {sizes.Max()}, avg {sizes.Average():F1}",
            "  Size histogram:",
        };
        var maxSize = Math.Max(1, sizes.Max());
        var bucketSize = Math.Max(1, (maxSize + 9) / 10);
        var bucketCounts = new int[10];
        foreach (var size in sizes)
        {
            bucketCounts[Math.Min(9, size / bucketSize)]++;
        }

        var maxCount = Math.Max(1, bucketCounts.Max());
        for (var b = 0; b < 10; b++)
        {
            if (bucketCounts[b] == 0)
            {
                continue;
            }

            var lo = b * bucketSize;
            var hi = (b + 1) * bucketSize - 1;
            var bar = new string('#', (int)Math.Round(bucketCounts[b] * 40.0 / maxCount));
            lines.Add($"    {lo}-{hi} B: {bucketCounts[b]} {bar}");
        }

        var path = SelectedEntry?.Entry?.Path;
        if (SelectedType is not null && !string.IsNullOrEmpty(path))
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var (_, preview) in CollectMemberValues(path).Values)
            {
                var key = preview ?? "(null)";
                counts[key] = counts.TryGetValue(key, out var c) ? c + 1 : 1;
            }

            lines.Add($"  Value counts for {path} (top 15):");
            foreach (var (key, count) in counts.OrderByDescending(kv => kv.Value).Take(15))
            {
                lines.Add($"    {key}: {count}");
            }
        }
        else
        {
            lines.Add("  (Select a decoded member to add its value counts here.)");
        }

        ShowTextLines(lines, $"Capture statistics for {payloads.Count} payload(s).");
    }

    /// <summary>Shows a text timeline/sparkline of payload sizes (sampled to ~200 rows).</summary>
    public void ShowTimeline()
    {
        var payloads = PayloadsForAnalysis();
        if (payloads.Count == 0)
        {
            StatusText = "No frames/fields scanned yet: load a capture first.";
            return;
        }

        var maxSize = Math.Max(1, payloads.Max(p => p.Payload.Length));
        var step = Math.Max(1, (payloads.Count + 199) / 200);
        var lines = new List<string> { $"Timeline (payload sizes; max {maxSize} B{(step > 1 ? $", sampled every {step}" : "")}):" };
        for (var i = 0; i < payloads.Count; i += step)
        {
            var (index, _, payload) = payloads[i];
            var barLength = (int)Math.Round(payload.Length * 40.0 / maxSize);
            lines.Add($"  #{index} {payload.Length,6} " + new string('█', barLength));
        }

        ShowTextLines(lines, $"Timeline for {payloads.Count} payload(s){(step > 1 ? " (sampled)" : "")}.");
    }

    private void AssignPcapTimes()
    {
        if (_pcapSegments.Count == 0)
        {
            foreach (var row in Frames)
            {
                row.SourceTimeText = null;
            }

            return;
        }

        var segmentIndex = 0;
        foreach (var row in Frames)
        {
            var offset = row.Info.PayloadOffset;
            while (segmentIndex + 1 < _pcapSegments.Count && _pcapSegments[segmentIndex + 1].PayloadOffset <= offset)
            {
                segmentIndex++;
            }

            var segment = _pcapSegments[segmentIndex];
            if (segment.PayloadOffset > offset)
            {
                row.SourceTimeText = null;
            }
            else if (segment.TimestampUtc is { } timestamp)
            {
                row.SourceTimeText = $"pkt #{segment.PacketIndex} @{timestamp.UtcDateTime.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture)}Z";
            }
            else
            {
                row.SourceTimeText = $"pkt #{segment.PacketIndex}";
            }
        }
    }

    /// <summary>Tries every length-prefix width and byte order and selects the combination with the most complete frames.</summary>
    public void AutoDetectFraming()
    {
        if (_capture is null || _capture.Length == 0)
        {
            StatusText = "No capture loaded to auto-detect framing for.";
            return;
        }

        if (IsTaggedMode)
        {
            StatusText = "Auto-detect applies to the Frames shape; switch Shape to Frames first.";
            return;
        }

        string? bestPrefix = null;
        var bestEndian = "Little";
        var bestComplete = -1;
        var bestCovered = -1L;
        var bestPayloadBytes = -1L;
        var combinations = new[]
        {
            (Name: "U32", Prefix: ScribeFrameLengthPrefix.U32),
            (Name: "U16", Prefix: ScribeFrameLengthPrefix.U16),
            (Name: "U8", Prefix: ScribeFrameLengthPrefix.U8),
        };
        foreach (var (prefixName, prefix) in combinations)
        {
            foreach (var endianName in Endians)
            {
                var options = new ScribeFramingOptions
                {
                    LengthPrefix = prefix,
                    Endian = endianName == "Big" ? Endian.Big : Endian.Little,
                };
                IReadOnlyList<ScribeFrameInfo> frames;
                try
                {
                    frames = ScribeFraming.ScanFrames(_capture, options);
                }
                catch (Exception)
                {
                    continue;
                }

                var complete = frames.Where(f => !f.IsTruncated).ToArray();
                var covered = complete.Length == 0 ? 0L : complete[^1].Offset + complete[^1].TotalLength;
                var payloadBytes = complete.Sum(f => (long)f.DeclaredLength);
                if (complete.Length > bestComplete
                    || (complete.Length == bestComplete && covered > bestCovered)
                    || (complete.Length == bestComplete && covered == bestCovered && payloadBytes > bestPayloadBytes))
                {
                    bestPrefix = prefixName;
                    bestEndian = endianName;
                    bestComplete = complete.Length;
                    bestCovered = covered;
                    bestPayloadBytes = payloadBytes;
                }
            }
        }

        if (bestPrefix is null)
        {
            StatusText = "Auto-detect framing failed: no combination could be scanned.";
            return;
        }

        SelectedPrefix = bestPrefix;
        SelectedEndian = bestEndian;
        StatusText = $"Auto-detected framing: {bestPrefix} length prefix, {bestEndian} endian — {bestComplete} complete frame(s) covering {bestCovered} of {_capture.Length} bytes (best of {combinations.Length * Endians.Count} combinations).";
    }

    /// <summary>Exports every scanned frame/field with its decoded members as JSON.</summary>
    public void ExportFramesJson(string path)
    {
        var payloads = PayloadsForAnalysis();
        if (payloads.Count == 0)
        {
            StatusText = "No frames/fields to export: load a capture first.";
            return;
        }

        var items = new List<object>();
        foreach (var (index, offset, payload) in payloads)
        {
            var frame = new Dictionary<string, object?>
            {
                ["index"] = index,
                ["offset"] = offset,
                ["length"] = payload.Length,
            };
            if (SelectedType is null)
            {
                frame["fields"] = Array.Empty<object>();
            }
            else
            {
                try
                {
                    frame["fields"] = ScribeDebug.InspectEntries(SelectedType, payload)
                        .Select(entry => (object)new Dictionary<string, object?>
                        {
                            ["path"] = entry.Path,
                            ["description"] = entry.Description,
                            ["preview"] = entry.Preview,
                            ["offset"] = entry.Offset,
                            ["endOffset"] = entry.EndOffset,
                            ["marker"] = entry.IsMarker,
                        })
                        .ToArray();
                }
                catch (Exception ex)
                {
                    frame["fields"] = Array.Empty<object>();
                    frame["error"] = ex.Message;
                }
            }

            items.Add(frame);
        }

        var document = new Dictionary<string, object?>
        {
            ["mode"] = IsTaggedMode ? "tagged" : "frames",
            ["type"] = SelectedType?.FullName,
            ["items"] = items,
        };
        File.WriteAllText(path, JsonSerializer.Serialize(document, new JsonSerializerOptions { WriteIndented = true }));
        StatusText = $"Exported {items.Count} frame(s)/field(s) as JSON to {path}.";
    }

    /// <summary>Exports every decoded member of every scanned frame/field as CSV (one row per member).</summary>
    public void ExportFramesCsv(string path)
    {
        var payloads = PayloadsForAnalysis();
        if (payloads.Count == 0)
        {
            StatusText = "No frames/fields to export: load a capture first.";
            return;
        }

        var builder = new StringBuilder();
        builder.AppendLine("frame,offset,length,path,description,preview");
        var rows = 0;
        foreach (var (index, offset, payload) in payloads)
        {
            IReadOnlyList<ScribeInspectEntry> entries = Array.Empty<ScribeInspectEntry>();
            if (SelectedType is not null)
            {
                try
                {
                    entries = ScribeDebug.InspectEntries(SelectedType, payload).ToArray();
                }
                catch (Exception)
                {
                    // Undecodable payload: still export its header row below.
                }
            }

            if (entries.Count == 0)
            {
                builder.AppendLine($"{index},{offset},{payload.Length},,,");
                rows++;
                continue;
            }

            foreach (var entry in entries)
            {
                builder.AppendLine(string.Join(
                    ",",
                    index.ToString(CultureInfo.InvariantCulture),
                    offset.ToString(CultureInfo.InvariantCulture),
                    payload.Length.ToString(CultureInfo.InvariantCulture),
                    CsvEscape(entry.Path),
                    CsvEscape(entry.Description),
                    CsvEscape(entry.Preview ?? "")));
                rows++;
            }
        }

        File.WriteAllText(path, builder.ToString());
        StatusText = $"Exported {rows} row(s) ({payloads.Count} frame(s)/field(s)) as CSV to {path}.";
    }

    private static string CsvEscape(string value) =>
        value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r')
            ? "\"" + value.Replace("\"", "\"\"") + "\""
            : value;

    /// <summary>
    /// Builds an array-literal rendering of the selected payload in C#, Rust, or
    /// Python syntax, or null (with a status message) when nothing is selected.
    /// </summary>
    /// <param name="kind">Literal flavor: "C#", "Rust", or "Python".</param>
    public string? BuildSelectedPayloadLiteral(string kind)
    {
        var payload = SelectedPayload();
        if (payload.Length == 0)
        {
            StatusText = "Select a frame/field with payload bytes first, then copy as array literal.";
            return null;
        }

        var bytes = payload.ToArray();
        return kind switch
        {
            "Rust" => "vec![" + string.Join(", ", bytes.Select(b => $"0x{b:x2}u8")) + "]",
            "Python" => "b\"" + string.Concat(bytes.Select(b => $"\\x{b:x2}")) + "\"",
            _ => "new byte[] { " + string.Join(", ", bytes.Select(b => $"0x{b:X2}")) + " }",
        };
    }

    /// <summary>Charts the selected member's numeric values across frames/fields as a text plot in the Decoded pane.</summary>
    public void ShowNumericChart()
    {
        var path = SelectedEntry?.Entry?.Path;
        if (SelectedType is null)
        {
            StatusText = "Select a model type first: the chart decodes with it.";
            return;
        }

        if (string.IsNullOrEmpty(path))
        {
            StatusText = "Select a decoded member first (click one in the Decoded pane), then Chart selected member.";
            return;
        }

        var values = CollectMemberValues(path);
        var points = new List<(int Index, double Value)>();
        foreach (var (index, (_, preview)) in values.OrderBy(kv => kv.Key))
        {
            if (preview is null)
            {
                continue;
            }

            var cleaned = preview.Replace(",", "").Trim();
            if (double.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value))
            {
                points.Add((index, value));
            }
        }

        if (points.Count == 0)
        {
            StatusText = $"'{path}' has no numeric values to chart in this capture.";
            return;
        }

        var min = points.Min(p => p.Value);
        var max = points.Max(p => p.Value);
        var average = points.Average(p => p.Value);
        var step = Math.Max(1, (points.Count + 159) / 160);
        var sampled = new List<(int Index, double Value)>();
        for (var i = 0; i < points.Count; i += step)
        {
            sampled.Add(points[i]);
        }

        var lines = new List<string>
        {
            $"Numeric chart: {path}",
            $"  points: {points.Count}" + (step > 1 ? $" (plotted {sampled.Count}, sampled every {step})" : ""),
            $"  min {min.ToString("G6", CultureInfo.InvariantCulture)} · max {max.ToString("G6", CultureInfo.InvariantCulture)} · avg {average.ToString("G6", CultureInfo.InvariantCulture)}",
        };

        const string ramp = "▁▂▃▄▅▆▇█";
        var sparkline = new StringBuilder();
        foreach (var (_, value) in sampled)
        {
            var level = max == min ? 3 : (int)Math.Round((value - min) / (max - min) * 7.0);
            sparkline.Append(ramp[Math.Clamp(level, 0, 7)]);
        }

        lines.Add("  " + sparkline);

        const int rows = 12;
        var grid = new char[rows][];
        for (var r = 0; r < rows; r++)
        {
            grid[r] = new char[sampled.Count];
            Array.Fill(grid[r], ' ');
        }

        for (var c = 0; c < sampled.Count; c++)
        {
            var fromBottom = max == min ? rows / 2 : (int)Math.Round((sampled[c].Value - min) / (max - min) * (rows - 1));
            grid[rows - 1 - Math.Clamp(fromBottom, 0, rows - 1)][c] = '●';
        }

        for (var r = 0; r < rows; r++)
        {
            var label = rows == 1 ? max : max - (max - min) * r / (rows - 1);
            lines.Add($"  {label.ToString("G6", CultureInfo.InvariantCulture),12} │" + new string(grid[r]));
        }

        lines.Add("  " + new string('─', sampled.Count) + $"  frame #{sampled[0].Index} → #{sampled[^1].Index}");
        ShowTextLines(lines, $"Numeric chart '{path}': {points.Count} numeric point(s).");
    }

    /// <summary>Starts tailing a growing pcap/pcapng file (e.g. written by dumpcap/tshark); the capture refreshes as packets arrive.</summary>
    public void StartPcapTail(string path)
    {
        StopLive();
        ResetCaptureTools();
        _liveCts = new CancellationTokenSource();
        IsLive = true;
        CapturePath = $"pcap tail: {path}";
        NoteRecentFile(path);
        _ = RunPcapTailAsync(path, _liveCts.Token);
        StatusText = $"Tailing pcap file {path} — stop with the Live toggle button.";
    }

    private async Task RunPcapTailAsync(string path, CancellationToken ct)
    {
        byte[]? lastBytes = null;
        string? lastError = null;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    var bytes = File.ReadAllBytes(path);
                    if (lastBytes is null || !bytes.AsSpan().SequenceEqual(lastBytes))
                    {
                        lastBytes = bytes;
                        var result = PcapReader.Read(bytes);
                        _pcapSegments = result.Segments;
                        SetCapture(result.Payload);
                        _captureIsFileBacked = false;
                        PostRescan();
                        lastError = null;
                    }
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    if (lastError != ex.Message)
                    {
                        lastError = ex.Message;
                        PostStatus($"PCAP tail: {ex.Message}");
                    }
                }

                await Task.Delay(500, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Stopped by the user.
        }
        finally
        {
            SafePost(() => IsLive = false);
        }
    }

    private bool TryComputeSearchNeedle(out byte[] needle)
    {
        needle = Array.Empty<byte>();
        if (_capture is null || _capture.Length == 0)
        {
            StatusText = "No capture loaded to search.";
            return false;
        }

        var pattern = HexSearchText.Trim();
        if (pattern.Length == 0)
        {
            StatusText = "Enter a hex pattern (e.g. DE AD BE EF) or text, then Find next (F3).";
            return false;
        }

        if (SelectedHexSearchMode == "Text")
        {
            needle = Encoding.UTF8.GetBytes(pattern);
        }
        else
        {
            try
            {
                needle = ParseHexBytes(pattern);
            }
            catch (FormatException ex)
            {
                StatusText = ex.Message;
                return false;
            }
        }

        return needle.Length > 0;
    }

    private List<int> ComputeSearchHits(byte[] needle)
    {
        var hits = new List<int>();
        if (_capture is null || needle.Length == 0 || needle.Length > _capture.Length)
        {
            return hits;
        }

        for (var i = 0; i <= _capture.Length - needle.Length; i++)
        {
            if (_capture.AsSpan(i, needle.Length).SequenceEqual(needle))
            {
                hits.Add(i);
            }
        }

        return hits;
    }

    /// <summary>Finds the next hex/text search hit (wraps around), selecting its frame, line and covering entry.</summary>
    public void FindNextSearch() => FindSearch(next: true);

    /// <summary>Finds the previous hex/text search hit (wraps around).</summary>
    public void FindPreviousSearch() => FindSearch(next: false);

    private void FindSearch(bool next)
    {
        if (!TryComputeSearchNeedle(out var needle))
        {
            return;
        }

        var signature = SelectedHexSearchMode + "|" + HexSearchText.Trim();
        var hits = ComputeSearchHits(needle);
        _searchHits.Clear();
        _searchHits.AddRange(hits);
        _searchNeedleLength = needle.Length;
        if (hits.Count == 0)
        {
            _searchHitIndex = -1;
            _lastFindSignature = signature;
            UpdateHexHighlight();
            StatusText = $"No hits for '{HexSearchText.Trim()}' in {_capture!.Length} byte(s).";
            return;
        }

        if (signature != _lastFindSignature)
        {
            _searchHitIndex = next ? -1 : hits.Count;
        }

        _searchHitIndex = next
            ? (_searchHitIndex + 1) % hits.Count
            : (_searchHitIndex - 1 + hits.Count) % hits.Count;
        _lastFindSignature = signature;
        NavigateToHit(hits[_searchHitIndex], _searchHitIndex + 1, hits.Count);
    }

    private void NavigateToHit(int hitOffset, int hitNumber, int total)
    {
        var ownerText = "";
        if (IsTaggedMode)
        {
            var field = TaggedFields.FirstOrDefault(r =>
                hitOffset >= r.Info.Offset && hitOffset < r.Info.PayloadOffset + (long)r.Info.DeclaredLength);
            if (field is not null && SelectedTaggedField != field)
            {
                SelectedTaggedField = field;
            }

            if (field is not null)
            {
                ownerText = $" (field #{field.Info.Index})";
            }
        }
        else
        {
            var frame = Frames.FirstOrDefault(r =>
                hitOffset >= r.Info.Offset && hitOffset < r.Info.PayloadOffset + (long)r.Info.DeclaredLength);
            if (frame is not null && SelectedFrame != frame)
            {
                SelectedFrame = frame;
            }

            if (frame is not null)
            {
                ownerText = $" (frame #{frame.Info.Index})";
            }
        }

        if (SelectedPayload().Length > 0)
        {
            var within = hitOffset - SelectedPayloadBaseOffset();
            if (within >= 0)
            {
                ownerText += $" payload +{within}";
                var targetPage = within / HexPageBytes;
                if (targetPage != _hexPage)
                {
                    _hexPage = targetPage;
                    BuildHexLines();
                }
            }

            var line = HexLines.FirstOrDefault(l => l.IsByteLine && hitOffset >= l.Offset && hitOffset < l.Offset + 16);
            if (line is not null)
            {
                SelectedHexLine = line;
            }
            else
            {
                SelectEntryCovering(hitOffset);
            }
        }

        UpdateHexHighlight();
        StatusText = $"Search hit {hitNumber} of {total} at offset {hitOffset}{ownerText}.";
    }

    /// <summary>Imports a JSON Schema file and shows the generated C# model source in the Decoded pane.</summary>
    public void ImportJsonSchema(string path)
    {
        var json = File.ReadAllText(path);
        var generated = JsonSchemaModelGenerator.Generate(json);
        var lines = generated.Split('\n');
        ShowTextLines(lines, $"Imported JSON schema from {path} → C# model ({lines.Length} line(s)) in the Decoded pane.", SchemaSyntax.CSharp);
    }

    /// <summary>Toggles the hex-editor strip, prefilled with the selected payload.</summary>
    public void ToggleHexEditor()
    {
        if (IsHexEditorOpen)
        {
            IsHexEditorOpen = false;
            return;
        }

        var payload = SelectedPayload().ToArray();
        if (payload.Length == 0)
        {
            StatusText = "Select a frame/field with payload bytes first, then Edit selected payload bytes.";
            return;
        }

        HexEditText = ToHexString(payload);
        IsHexEditorOpen = true;
        StatusText = "Hex editor: replace the payload bytes (hex), then Apply edits. The whole capture is rescanned; edits are tracked (Tools → Show edits / Revert edits).";
    }

    /// <summary>Closes the hex-editor strip without applying.</summary>
    public void CloseHexEditor() => IsHexEditorOpen = false;

    /// <summary>Applies the edited payload bytes into the capture at the selected payload offset.</summary>
    public void ApplyHexEdit()
    {
        byte[] newBytes;
        try
        {
            newBytes = ParseHexBytes(HexEditText);
        }
        catch (FormatException ex)
        {
            StatusText = ex.Message;
            return;
        }

        if (_capture is null)
        {
            StatusText = "No capture loaded.";
            return;
        }

        var baseOffset = SelectedPayloadBaseOffset();
        var oldBytes = SelectedPayload().ToArray();
        _preEditCapture ??= _capture.ToArray();
        var spliced = new List<byte>(_capture.Length - oldBytes.Length + newBytes.Length);
        spliced.AddRange(_capture.AsSpan(0, baseOffset).ToArray());
        spliced.AddRange(newBytes);
        spliced.AddRange(_capture.AsSpan(baseOffset + oldBytes.Length).ToArray());
        _edits.Add(new HexEditRecord { Offset = baseOffset, OldBytes = oldBytes, NewBytes = newBytes });
        SetCapture(spliced.ToArray());
        _captureIsFileBacked = false;
        IsHexEditorOpen = false;
        Rescan();
        StatusText = $"Applied edit: {oldBytes.Length} → {newBytes.Length} byte(s) at offset {baseOffset}. {_edits.Count} edit(s) tracked — Tools → Show edits / Revert edits.";
    }

    /// <summary>Lists the tracked hex edits in the Decoded pane.</summary>
    public void ShowEdits()
    {
        var lines = new List<string> { "Hex edits (this capture)" };
        if (_edits.Count == 0)
        {
            lines.Add("  (none recorded — use Tools → Edit selected payload bytes…)");
        }

        foreach (var edit in _edits)
        {
            lines.Add($"  @{edit.Offset}: {TruncateHex(edit.OldBytes)} → {TruncateHex(edit.NewBytes)}");
        }

        ShowTextLines(lines, $"Hex edits: {_edits.Count} recorded.");
    }

    private static string TruncateHex(byte[] bytes)
    {
        var hex = ToHexString(bytes);
        return hex.Length <= 96 ? hex : hex[..96] + "…";
    }

    /// <summary>Restores the capture to its pre-edit bytes and clears the edit log.</summary>
    public void RevertEdits()
    {
        if (_preEditCapture is null)
        {
            StatusText = "No hex edits to revert for this capture.";
            return;
        }

        SetCapture(_preEditCapture);
        _preEditCapture = null;
        _edits.Clear();
        _captureIsFileBacked = false;
        Rescan();
        StatusText = "Edits reverted: capture restored to its pre-edit bytes.";
    }

    /// <summary>Toggles the send/craft strip, prefilled with the selected payload as hex.</summary>
    public void ToggleSendEditor()
    {
        if (IsSendOpen)
        {
            IsSendOpen = false;
            return;
        }

        SendHexText = ToHexString(SelectedPayload().ToArray());
        IsSendOpen = true;
        StatusText = IsSendTcp
            ? "Send/craft: edit the hex, set host:port, then Send. Your bytes go out verbatim — frame them yourself if your peer expects framing."
            : "Send/craft: edit the hex, pick the serial port/baud, then Send. Your bytes go out verbatim.";
    }

    /// <summary>Closes the send/craft strip.</summary>
    public void CloseSendEditor() => IsSendOpen = false;

    /// <summary>Sends the crafted hex bytes over TCP (connect) or serial (reflection; see the serial note below).</summary>
    public async Task SendFrameAsync()
    {
        try
        {
            byte[] bytes;
            try
            {
                bytes = ParseHexBytes(SendHexText);
            }
            catch (FormatException ex)
            {
                StatusText = ex.Message;
                return;
            }

            if (IsSendSerial)
            {
                SendSerial(bytes);
                StatusText = $"Sent {bytes.Length} byte(s) to {SelectedSerialPort} @ {SelectedBaudRate} baud.";
                return;
            }

            var target = SendTarget.Trim();
            var colon = target.LastIndexOf(':');
            if (colon <= 0 || !int.TryParse(target[(colon + 1)..], out var port) || port is < 1 or > 65535)
            {
                StatusText = "Enter a TCP send target as host:port (e.g. 127.0.0.1:9000).";
                return;
            }

            var host = target[..colon];
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var client = new TcpClient();
            await client.ConnectAsync(host, port, timeout.Token).ConfigureAwait(false);
            var stream = client.GetStream();
            await stream.WriteAsync(bytes, timeout.Token).ConfigureAwait(false);
            StatusText = $"Sent {bytes.Length} byte(s) to {host}:{port}.";
        }
        catch (Exception ex)
        {
            StatusText = $"Send failed: {ex.Message}";
        }
    }

    private void SendSerial(byte[] bytes)
    {
        var type = SerialPortType
            ?? throw new InvalidOperationException("The System.IO.Ports runtime assembly could not be loaded.");
        if (string.IsNullOrWhiteSpace(SelectedSerialPort))
        {
            throw new InvalidOperationException("No serial port selected (none found, or pick one).");
        }

        object? port = null;
        try
        {
            port = Activator.CreateInstance(type, SelectedSerialPort, SelectedBaudRate)
                ?? throw new InvalidOperationException("Could not create the serial port.");
            type.GetProperty("WriteTimeout")?.SetValue(port, 1000);
            type.GetMethod("Open")?.Invoke(port, null);
            var write = type.GetMethod("Write", new[] { typeof(byte[]), typeof(int), typeof(int) })
                ?? throw new InvalidOperationException("SerialPort.Write(byte[], int, int) not found via reflection.");
            write.Invoke(port, new object[] { bytes, 0, bytes.Length });
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            throw ex.InnerException;
        }
        finally
        {
            if (port is not null)
            {
                try
                {
                    type.GetMethod("Close")?.Invoke(port, null);
                    if (port is IDisposable disposable)
                    {
                        disposable.Dispose();
                    }
                }
                catch (Exception)
                {
                    // Already gone; nothing to clean up.
                }
            }
        }
    }

    private SessionFileData BuildSessionData(string format, bool embedCaptureAlways)
    {
        var data = new SessionFileData
        {
            Format = format,
            AssemblyPath = AssemblyPath,
            SelectedTypeFullName = SelectedType?.FullName,
            CaptureMode = SelectedCaptureMode,
            Prefix = SelectedPrefix,
            Endian = SelectedEndian,
            SchemaKind = SelectedSchemaKind,
            AnnotateModels = AnnotateModels,
            SelectedIndex = CurrentSelectedIndex(),
            Bookmarks = _bookmarks.OrderBy(i => i).ToList(),
            FrameNotes = _frameNotes.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value),
        };
        if (_capture is not null && (embedCaptureAlways || !_captureIsFileBacked))
        {
            if (_capture.Length <= 64 * 1024 * 1024)
            {
                data.CaptureBase64 = Convert.ToBase64String(_capture);
                data.CapturePath = CapturePath;
            }
            else if (_captureIsFileBacked)
            {
                data.CapturePath = CapturePath;
            }
        }
        else if (_captureIsFileBacked)
        {
            data.CapturePath = CapturePath;
        }

        return data;
    }

    private static string SerializeSession(SessionFileData data)
        => JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });

    /// <summary>Saves a session (assembly/type/capture/options/bookmarks/notes) as JSON.</summary>
    public void SaveSession(string path)
    {
        if (_capture is null && SelectedType is null)
        {
            StatusText = "Load an assembly/capture first, then save the session.";
            return;
        }

        File.WriteAllText(path, SerializeSession(BuildSessionData("streamscribe-session/1", embedCaptureAlways: false)));
        StatusText = $"Session saved to {path} (bookmarks: {_bookmarks.Count}, notes: {_frameNotes.Count}).";
    }

    /// <summary>Builds a share payload (session JSON with the capture embedded) for clipboard/file sharing.</summary>
    public string? BuildShareJson()
    {
        if (_capture is null)
        {
            StatusText = "Load a capture first: the share payload embeds its bytes.";
            return null;
        }

        return SerializeSession(BuildSessionData("streamscribe-share/1", embedCaptureAlways: true));
    }

    /// <summary>Saves a share payload (capture embedded as base64) to a file.</summary>
    public void SaveShareFile(string path)
    {
        var text = BuildShareJson();
        if (text is null)
        {
            return;
        }

        File.WriteAllText(path, text);
        StatusText = $"Share payload written to {path}. Open it anywhere with File → Open share file… (no account or server involved).";
    }

    /// <summary>Loads a session or share payload previously saved by Studio.</summary>
    public void LoadSession(string path)
    {
        var data = JsonSerializer.Deserialize<SessionFileData>(File.ReadAllText(path))
            ?? throw new InvalidDataException("Session/share file is empty or invalid JSON.");

        if (data.AssemblyPath == "(built-in demo models)")
        {
            LoadDemo();
        }
        else if (!string.IsNullOrWhiteSpace(data.AssemblyPath) && !data.AssemblyPath.StartsWith('('))
        {
            LoadAssembly(data.AssemblyPath);
        }

        if (!string.IsNullOrWhiteSpace(data.SelectedTypeFullName))
        {
            var type = Types.FirstOrDefault(t => t.FullName == data.SelectedTypeFullName);
            if (type is not null)
            {
                SelectedType = type;
            }
        }

        if (!string.IsNullOrWhiteSpace(data.CaptureBase64))
        {
            StopLive();
            ResetCaptureTools();
            SetCapture(Convert.FromBase64String(data.CaptureBase64));
            _captureIsFileBacked = false;
            CapturePath = string.IsNullOrWhiteSpace(data.CapturePath) ? "(session capture)" : data.CapturePath;
        }
        else if (!string.IsNullOrWhiteSpace(data.CapturePath) && File.Exists(data.CapturePath))
        {
            LoadCapture(data.CapturePath);
        }

        if (!string.IsNullOrWhiteSpace(data.SchemaKind) && SchemaKinds.Contains(data.SchemaKind))
        {
            SelectedSchemaKind = data.SchemaKind;
        }

        AnnotateModels = data.AnnotateModels;

        if (!string.IsNullOrWhiteSpace(data.Prefix) && Prefixes.Contains(data.Prefix))
        {
            SelectedPrefix = data.Prefix;
        }

        if (!string.IsNullOrWhiteSpace(data.Endian) && Endians.Contains(data.Endian))
        {
            SelectedEndian = data.Endian;
        }

        if (!string.IsNullOrWhiteSpace(data.CaptureMode) && CaptureModes.Contains(data.CaptureMode))
        {
            SelectedCaptureMode = data.CaptureMode;
        }

        _bookmarks.Clear();
        foreach (var bookmark in data.Bookmarks)
        {
            _bookmarks.Add(bookmark);
        }

        _frameNotes.Clear();
        foreach (var (key, note) in data.FrameNotes)
        {
            if (int.TryParse(key, out var index))
            {
                _frameNotes[index] = note;
            }
        }

        RescanCore(data.SelectedIndex, data.SelectedIndex, false);
        RefreshRowAnnotations();
        NoteRecentFile(path);
        StatusText = $"Session/share loaded from {path}.";
    }

    /// <summary>Runs a JavaScript dissector script over the selected payload; its entry() rows land in the Decoded pane.</summary>
    public void RunJsDissector(string path)
    {
        if (_capture is null || _capture.Length == 0)
        {
            StatusText = "Load a capture first: JS dissectors run over the selected payload.";
            return;
        }

        var payload = SelectedPayload().ToArray();
        if (payload.Length == 0)
        {
            StatusText = "Select a frame/field payload first: JS dissectors run over it.";
            return;
        }

        var script = File.ReadAllText(path);
        var entries = JsDissector.Run(script, payload);
        Entries.Clear();
        foreach (var entry in entries)
        {
            Entries.Add(EntryRow.FromEntry(entry, SelectedType?.FullName));
        }

        _selectedEntry = null;
        OnPropertyChanged(nameof(SelectedEntry));
        SelectedEntry = Entries.FirstOrDefault(r => r.Entry is { IsMarker: false }) ?? Entries.FirstOrDefault();
        UpdateHexHighlight();
        StatusText = entries.Count == 0
            ? $"JS dissector '{Path.GetFileName(path)}' reported no entries (call entry(path, offset, length, description, preview) per field)."
            : $"JS dissector '{Path.GetFileName(path)}': {entries.Count} entr(ies) over {payload.Length} payload byte(s).";
    }

    private void RescanLive() => RescanCore(_selectedFrame?.Info.Index, _selectedTaggedField?.Info.Index, FollowLatest);

    private void RescanCore(int? preserveFrameIndex, int? preserveTaggedIndex, bool followLatest)
    {
        if (_capture is null)
        {
            StatusText = "No capture loaded.";
            return;
        }

        if (IsTaggedMode)
        {
            RescanTagged(preserveTaggedIndex, followLatest);
        }
        else
        {
            RescanFrames(preserveFrameIndex, followLatest);
        }
    }

    private void RescanFrames(int? preserveIndex, bool followLatest)
    {
        var frames = ScribeFraming.ScanFrames(_capture!, CurrentFraming());
        Frames.Clear();
        foreach (var frame in frames)
        {
            Frames.Add(new FrameRow { Info = frame });
        }

        AssignPcapTimes();
        RefreshRowAnnotations();

        var chosen = followLatest && Frames.Count > 0
            ? Frames[^1]
            : (preserveIndex.HasValue ? Frames.FirstOrDefault(f => f.Info.Index == preserveIndex.Value) : null) ?? Frames.FirstOrDefault();
        if (chosen is null)
        {
            _selectedFrame = null;
            OnPropertyChanged(nameof(SelectedFrame));
            HexLines.Clear();
            HexLines.Add(new HexLineRow { Offset = 0, Text = "(empty capture)" });
            Entries.Clear();
            _selectedEntry = null;
            OnPropertyChanged(nameof(SelectedEntry));
        }
        else
        {
            SelectedFrame = chosen;
        }

        var hash = SelectedType is null ? "(select a type)" : ScribeDebug.LayoutHash(SelectedType);
        StatusText = $"{frames.Count} frame(s) in {_capture!.Length} byte(s). LayoutHash(selected type): {hash}";
    }

    private void RescanTagged(int? preserveIndex, bool followLatest)
    {
        var fields = ScribeTagged.ScanFields(_capture!);
        TaggedFields.Clear();
        foreach (var field in fields)
        {
            TaggedFields.Add(new TaggedFieldRow { Info = field });
        }

        RefreshRowAnnotations();

        var chosen = followLatest && TaggedFields.Count > 0
            ? TaggedFields[^1]
            : (preserveIndex.HasValue ? TaggedFields.FirstOrDefault(f => f.Info.Index == preserveIndex.Value) : null) ?? TaggedFields.FirstOrDefault();
        if (chosen is null)
        {
            _selectedTaggedField = null;
            OnPropertyChanged(nameof(SelectedTaggedField));
            HexLines.Clear();
            HexLines.Add(new HexLineRow { Offset = 0, Text = "(empty message)" });
            Entries.Clear();
            _selectedEntry = null;
            OnPropertyChanged(nameof(SelectedEntry));
        }
        else
        {
            SelectedTaggedField = chosen;
        }

        StatusText = $"{fields.Count} tagged field(s) in {_capture!.Length} byte(s).";
    }

    private ScribeFramingOptions CurrentFraming() => new()
    {
        LengthPrefix = SelectedPrefix switch
        {
            "U8" => ScribeFrameLengthPrefix.U8,
            "U16" => ScribeFrameLengthPrefix.U16,
            _ => ScribeFrameLengthPrefix.U32,
        },
        Endian = SelectedEndian == "Big" ? Endian.Big : Endian.Little,
    };

    private ReadOnlySpan<byte> SelectedPayload()
    {
        if (_capture is null)
        {
            return ReadOnlySpan<byte>.Empty;
        }

        if (IsTaggedMode)
        {
            if (SelectedTaggedField is null)
            {
                return ReadOnlySpan<byte>.Empty;
            }

            var info = SelectedTaggedField.Info;
            var start = Math.Min(info.PayloadOffset, _capture.Length);
            var length = (int)Math.Min((long)info.DeclaredLength, _capture.Length - start);
            return length < 0 ? ReadOnlySpan<byte>.Empty : _capture.AsSpan(start, length);
        }

        if (SelectedFrame is null)
        {
            return ReadOnlySpan<byte>.Empty;
        }

        var frameStart = Math.Min(SelectedFrame.Info.PayloadOffset, _capture.Length);
        var frameLength = (int)Math.Min((long)SelectedFrame.Info.DeclaredLength, _capture.Length - frameStart);
        return frameLength < 0 ? ReadOnlySpan<byte>.Empty : _capture.AsSpan(frameStart, frameLength);
    }

    private int SelectedPayloadBaseOffset() => IsTaggedMode
        ? SelectedTaggedField?.Info.PayloadOffset ?? 0
        : SelectedFrame?.Info.PayloadOffset ?? 0;

    private void ShowSelectedFrame()
    {
        if (_capture is null || IsTaggedMode)
        {
            return;
        }

        _hexPage = 0;
        BuildHexLines();
        DecodeSelected();
    }

    private void ShowSelectedTaggedField()
    {
        if (_capture is null || !IsTaggedMode)
        {
            return;
        }

        _hexPage = 0;
        BuildHexLines();
        DecodeSelected();
    }

    private void BuildHexLines()
    {
        var payload = SelectedPayload();
        var baseOffset = SelectedPayloadBaseOffset();
        var pageCount = payload.Length == 0 ? 1 : (payload.Length + HexPageBytes - 1) / HexPageBytes;
        if (_hexPage >= pageCount)
        {
            _hexPage = pageCount - 1;
        }

        if (_hexPage < 0)
        {
            _hexPage = 0;
        }

        var pageStart = _hexPage * HexPageBytes;
        var pagePayload = pageStart >= payload.Length
            ? ReadOnlySpan<byte>.Empty
            : payload.Slice(pageStart, Math.Min(HexPageBytes, payload.Length - pageStart));
        var lines = HexDump.FormatCellLines(pagePayload, baseOffset + pageStart);
        HexLines.Clear();
        foreach (var line in lines)
        {
            if (!line.IsByteLine)
            {
                HexLines.Add(new HexLineRow { Offset = line.Offset, Text = line.Text });
                continue;
            }

            var row = new HexLineRow
            {
                Offset = line.Offset,
                OffsetText = line.Offset.ToString("x8"),
                IsByteLine = true,
                HexParts = line.Cells.Select(cell => cell.Hex + " " + (cell.Index % 16 == 7 ? " " : "")).ToArray(),
                AsciiParts = line.Cells.Select(cell => cell.Ascii).ToArray(),
            };
            row.RebuildSegments(-1, -1);
            HexLines.Add(row);
        }

        _selectedHexLine = null;
        OnPropertyChanged(nameof(SelectedHexLine));
        UpdateHexHighlight();
        OnPropertyChanged(nameof(HexPageIndex));
        OnPropertyChanged(nameof(HexPageCount));
        OnPropertyChanged(nameof(HasMultipleHexPages));
        OnPropertyChanged(nameof(HexPageLabel));
    }

    private void SelectEntryCovering(int captureOffset)
    {
        var payloadOffset = captureOffset - SelectedPayloadBaseOffset();
        EntryRow? covering = null;
        EntryRow? preceding = null;
        foreach (var row in Entries)
        {
            var entry = row.Entry;
            if (entry is null || entry.IsMarker)
            {
                continue;
            }

            if (entry.Offset <= payloadOffset && payloadOffset < entry.EndOffset)
            {
                covering = row;
                break;
            }

            if (entry.Offset <= payloadOffset)
            {
                preceding = row;
            }
        }

        SelectedEntry = covering ?? preceding;
    }

    private void UpdateHexHighlight()
    {
        var entry = SelectedEntry?.Entry;
        var hasRange = entry is not null && !entry.IsMarker;
        var baseOffset = SelectedPayloadBaseOffset();
        foreach (var line in HexLines)
        {
            if (!line.IsByteLine)
            {
                continue;
            }

            var lineStart = line.Offset - baseOffset;
            var start = -1;
            var end = -1;
            if (hasRange)
            {
                start = Math.Clamp(entry!.Offset - lineStart, 0, 16);
                end = Math.Clamp(entry.EndOffset - lineStart, 0, 16);
                if (end <= start)
                {
                    start = -1;
                    end = -1;
                }
            }

            var searchStart = -1;
            var searchEnd = -1;
            foreach (var hit in _searchHits)
            {
                var hitStart = hit - line.Offset;
                var hitEnd = hitStart + Math.Max(1, _searchNeedleLength);
                if (hitEnd <= 0 || hitStart >= 16)
                {
                    continue;
                }

                searchStart = Math.Clamp(hitStart, 0, 16);
                searchEnd = Math.Clamp(hitEnd, 0, 16);
                break;
            }

            if (start < 0 && searchStart < 0)
            {
                line.ClearHighlight();
            }
            else
            {
                line.RebuildSegments(start, end, searchStart, searchEnd);
            }
        }
    }

    private void DecodeSelected()
    {
        Entries.Clear();
        _selectedEntry = null;
        OnPropertyChanged(nameof(SelectedEntry));
        if (_capture is null || SelectedType is null)
        {
            return;
        }

        if (IsTaggedMode && SelectedTaggedField is null)
        {
            return;
        }

        try
        {
            var payload = !IsTaggedMode && SelectedFrame is null ? _capture.AsSpan() : SelectedPayload();
            foreach (var entry in ScribeDebug.InspectEntries(SelectedType, payload.ToArray()))
            {
                Entries.Add(EntryRow.FromEntry(entry, SelectedType.FullName));
            }

            SelectedEntry = Entries.FirstOrDefault(r => r.Entry is { IsMarker: false }) ?? Entries.FirstOrDefault();
        }
        catch (Exception ex)
        {
            Entries.Add(EntryRow.FromText($"<error: {ex.Message}>"));
            StatusText = ex.Message;
        }
    }

    private void ShowTextLines(IReadOnlyList<string> lines, string status, SchemaSyntax syntax = SchemaSyntax.None)
    {
        Entries.Clear();
        foreach (var line in lines)
        {
            Entries.Add(EntryRow.FromText(line, syntax));
        }

        _selectedEntry = null;
        OnPropertyChanged(nameof(SelectedEntry));
        foreach (var hexLine in HexLines)
        {
            hexLine.ClearHighlight();
        }

        StatusText = status;
    }

    private void SetCapture(byte[] bytes)
    {
        lock (_captureLock)
        {
            _captureBytes.Clear();
            _captureBytes.AddRange(bytes);
            _capture = bytes;
        }
    }

    private void AppendLiveBytes(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length == 0)
        {
            return;
        }

        lock (_captureLock)
        {
            _captureBytes.AddRange(bytes.ToArray());
            _capture = _captureBytes.ToArray();
        }

        PostRescan();
    }

    private void ClearCapture()
    {
        lock (_captureLock)
        {
            _captureBytes.Clear();
            _capture = Array.Empty<byte>();
        }

        PostRescan();
    }

    private void PostRescan()
    {
        if (Interlocked.Exchange(ref _rescanQueued, 1) != 0)
        {
            return;
        }

        SafePost(() =>
        {
            _rescanQueued = 0;
            try
            {
                RescanLive();
            }
            catch (Exception ex)
            {
                StatusText = ex.Message;
            }
        });
    }

    private void PostStatus(string text) => SafePost(() => StatusText = text);

    /// <summary>Posts to the UI thread, ignoring a dispatcher that is already shutting down (window closing).</summary>
    private static void SafePost(Action action)
    {
        try
        {
            Dispatcher.UIThread.Post(action);
        }
        catch (Exception)
        {
            // The dispatcher is gone (application shutting down); nothing left to update.
        }
    }

    private async Task RunFileTailAsync(string path, CancellationToken ct)
    {
        long offset = 0;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    if (stream.Length < offset)
                    {
                        offset = 0;
                        ClearCapture();
                    }

                    if (stream.Length > offset)
                    {
                        stream.Seek(offset, SeekOrigin.Begin);
                        var buffer = new byte[8192];
                        int read;
                        while ((read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                        {
                            AppendLiveBytes(buffer.AsSpan(0, read));
                            offset += read;
                            if (read < buffer.Length)
                            {
                                break;
                            }
                        }
                    }
                }
                catch (FileNotFoundException)
                {
                    PostStatus($"Waiting for {path} to appear…");
                }
                catch (DirectoryNotFoundException)
                {
                    PostStatus($"Waiting for {path} to appear…");
                }
                catch (IOException ex)
                {
                    PostStatus($"File tail: {ex.Message}");
                }

                await Task.Delay(250, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Stopped by the user.
        }
        catch (Exception ex)
        {
            PostStatus($"File tail stopped: {ex.Message}");
        }
        finally
        {
            SafePost(() => IsLive = false);
        }
    }

    private async Task RunTcpListenerAsync(int port, CancellationToken ct)
    {
        var listener = new TcpListener(IPAddress.Any, port);
        try
        {
            listener.Start();
            PostStatus($"Listening on port {port}… connect a sender to any local address.");
            while (!ct.IsCancellationRequested)
            {
                var client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                _ = PumpTcpClientAsync(client, ct);
            }
        }
        catch (OperationCanceledException)
        {
            // Stopped by the user.
        }
        catch (Exception ex)
        {
            PostStatus($"TCP listener stopped: {ex.Message}");
        }
        finally
        {
            listener.Stop();
            SafePost(() => IsLive = false);
        }
    }

    private async Task PumpTcpClientAsync(TcpClient client, CancellationToken ct)
    {
        using (client)
        {
            try
            {
                PostStatus($"TCP client connected from {client.Client.RemoteEndPoint}.");
                var stream = client.GetStream();
                var buffer = new byte[8192];
                int read;
                while ((read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    AppendLiveBytes(buffer.AsSpan(0, read));
                }

                PostStatus("TCP client disconnected.");
            }
            catch (OperationCanceledException)
            {
                // Stopped by the user.
            }
            catch (Exception ex)
            {
                PostStatus($"TCP client ended: {ex.Message}");
            }
        }
    }

    // Serial access goes through reflection on purpose: the System.IO.Ports
    // package's compile asset is a forward-only reference assembly (the real
    // SerialPort lives in its RID-specific runtime assets), so direct use fails
    // portable builds with CS1069 unless a RuntimeIdentifier is specified.
    // The package reference stays for the runtime asset; a poll pump replaces
    // the DataReceived event, which would need the uncompilable event type.
    private static Type? SerialPortType => _serialPortType ??= ResolveSerialPortType();

    private static Type? ResolveSerialPortType()
    {
        try
        {
            return Assembly.Load("System.IO.Ports").GetType("System.IO.Ports.SerialPort");
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void OpenSerialPort(CancellationToken ct)
    {
        CloseSerialPort();
        var type = SerialPortType
            ?? throw new InvalidOperationException("The System.IO.Ports runtime assembly could not be loaded.");
        object port;
        try
        {
            port = Activator.CreateInstance(type, SelectedSerialPort, SelectedBaudRate)
                ?? throw new InvalidOperationException("Could not create the serial port.");
            type.GetProperty("ReadTimeout")?.SetValue(port, 250);
            type.GetProperty("WriteTimeout")?.SetValue(port, 250);
            type.GetMethod("Open")?.Invoke(port, null);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            throw ex.InnerException;
        }

        _serialPort = port;
        _serialCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _ = PumpSerialPort(port, type, _serialCts.Token);
    }

    private async Task PumpSerialPort(object port, Type type, CancellationToken ct)
    {
        var bytesToRead = type.GetProperty("BytesToRead");
        var readMethod = type.GetMethod("Read", new[] { typeof(byte[]), typeof(int), typeof(int) });
        if (bytesToRead is null || readMethod is null)
        {
            return;
        }

        try
        {
            while (!ct.IsCancellationRequested)
            {
                var available = (int)(bytesToRead.GetValue(port) ?? 0);
                if (available > 0)
                {
                    var buffer = new byte[Math.Min(available, 8192)];
                    var read = (int)(readMethod.Invoke(port, new object[] { buffer, 0, buffer.Length }) ?? 0);
                    if (read > 0)
                    {
                        AppendLiveBytes(buffer.AsSpan(0, read));
                    }
                }

                await Task.Delay(50, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Stopped by the user.
        }
        catch (ObjectDisposedException)
        {
            // The port is being closed (Stop live); ignore the race.
        }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested)
            {
                PostStatus($"Serial port stopped: {ex.Message}");
            }
        }
    }

    private void CloseSerialPort()
    {
        _serialCts?.Cancel();
        _serialCts = null;
        var port = _serialPort;
        _serialPort = null;
        if (port is null)
        {
            return;
        }

        try
        {
            var type = port.GetType();
            type.GetMethod("Close")?.Invoke(port, null);
            if (port is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }
        catch (Exception)
        {
            // Already gone; nothing to clean up.
        }
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
