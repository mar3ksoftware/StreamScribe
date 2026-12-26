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

/// <summary>
/// State and operations behind the main window: assembly/type loading, capture
/// loading (static files, the in-memory demo, or live sources: file tail, TCP
/// listener, serial port), frame/tagged scanning, structured decoding with
/// hex-view synchronization, baseline checks, and schema preview.
/// </summary>
public sealed partial class MainWindowViewModel : INotifyPropertyChanged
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

    private LiveCaptureDevice? _selectedCaptureDevice;

    private string _captureFilter = "";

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

    /// <summary>Bytes shown per hex page (1024 sixteen-byte lines).</summary>
    private const int HexPageBytes = 16 * 1024;

    /// <summary>Creates the view model, mirrors persisted recent files, and enumerates serial ports.</summary>
    /// <param name="settings">Persisted preferences (window, theme, recent files); a fresh default set is used when null.</param>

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

    /// <summary>Raised when a bound property changes.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Path of the loaded assembly (or a placeholder).</summary>

    /// <summary>Path of the loaded assembly (or a placeholder).</summary>
    public string AssemblyPath { get => _assemblyPath; private set => SetField(ref _assemblyPath, value); }

    /// <summary>Path/label of the loaded capture or live source (or a placeholder).</summary>

    /// <summary>Path/label of the loaded capture or live source (or a placeholder).</summary>
    public string CapturePath { get => _capturePath; private set => SetField(ref _capturePath, value); }

    /// <summary>Model types offered by the loaded assembly (plus demo types).</summary>

    /// <summary>Model types offered by the loaded assembly (plus demo types).</summary>
    public ObservableCollection<Type> Types { get; } = new();

    /// <summary>The currently selected model type.</summary>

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

    /// <summary>Length-prefix width choices for frame scanning.</summary>
    public IReadOnlyList<string> Prefixes { get; } = new[] { "U32", "U16", "U8" };

    /// <summary>The selected length-prefix width.</summary>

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

    /// <summary>Byte-order choices for frame scanning.</summary>
    public IReadOnlyList<string> Endians { get; } = new[] { "Little", "Big" };

    /// <summary>The selected byte order.</summary>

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

    /// <summary>Capture-shape choices: length-prefixed frames or one tagged envelope.</summary>
    public IReadOnlyList<string> CaptureModes { get; } = new[] { "Frames", "Tagged fields" };

    /// <summary>The selected capture shape.</summary>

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

    /// <summary>Whether the tagged-fields pane (rather than the frames pane) is shown.</summary>
    public bool IsTaggedMode => SelectedCaptureMode == "Tagged fields";

    /// <summary>Whether the frames pane is shown.</summary>

    /// <summary>Whether the frames pane is shown.</summary>
    public bool FramesVisible => !IsTaggedMode;

    /// <summary>Header caption for the frames/tagged-fields pane, with the row count.</summary>

    /// <summary>Header caption for the frames/tagged-fields pane, with the row count.</summary>
    public string FramesHeader => IsTaggedMode ? $"Tagged fields ({TaggedFields.Count})" : $"Frames ({Frames.Count})";

    /// <summary>Header caption for the decoded-members pane, with the row count.</summary>

    /// <summary>Header caption for the decoded-members pane, with the row count.</summary>
    public string EntriesHeader => $"Decoded members ({Entries.Count})";

    /// <summary>Whether any frames were scanned.</summary>

    /// <summary>Whether any frames were scanned.</summary>
    public bool HasFrames => Frames.Count > 0;

    /// <summary>Whether any tagged fields were scanned.</summary>

    /// <summary>Whether any tagged fields were scanned.</summary>
    public bool HasTaggedFields => TaggedFields.Count > 0;

    /// <summary>Whether any decoded entries are shown.</summary>

    /// <summary>Whether any decoded entries are shown.</summary>
    public bool HasEntries => Entries.Count > 0;

    /// <summary>Whether any hex lines are shown.</summary>

    /// <summary>Whether any hex lines are shown.</summary>
    public bool HasHexLines => HexLines.Count > 0;

    /// <summary>Zero-based index of the hex page currently shown for the selected payload.</summary>

    /// <summary>Zero-based index of the hex page currently shown for the selected payload.</summary>
    public int HexPageIndex { get => _hexPage; private set => SetField(ref _hexPage, value); }

    /// <summary>Number of hex pages in the selected payload (16 KiB each).</summary>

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

    /// <summary>Whether the selected payload spans more than one hex page.</summary>
    public bool HasMultipleHexPages => HexPageCount > 1;

    /// <summary>Human-readable hex page position, e.g. "Page 2 of 5 · bytes 16384–32767 of 70000".</summary>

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

    /// <summary>Whether the frames pane should show its empty-state hint.</summary>
    public bool FramesEmptyVisible => !IsTaggedMode && Frames.Count == 0;

    /// <summary>Whether the tagged-fields pane should show its empty-state hint.</summary>

    /// <summary>Whether the tagged-fields pane should show its empty-state hint.</summary>
    public bool TaggedEmptyVisible => IsTaggedMode && TaggedFields.Count == 0;

    /// <summary>Whether the decoded pane should show its empty-state hint.</summary>

    /// <summary>Whether the decoded pane should show its empty-state hint.</summary>
    public bool NoEntriesVisible => Entries.Count == 0;

    /// <summary>Whether the hex pane should show its empty-state hint.</summary>

    /// <summary>Whether the hex pane should show its empty-state hint.</summary>
    public bool NoHexVisible => HexLines.Count == 0;

    /// <summary>Recently opened files (most recent first), mirrored into the File &gt; Recent files menu.</summary>

    /// <summary>Recently opened files (most recent first), mirrored into the File &gt; Recent files menu.</summary>
    public ObservableCollection<string> RecentFiles { get; } = new();

    /// <summary>Frames found in the current capture.</summary>

    /// <summary>Frames found in the current capture.</summary>
    public ObservableCollection<FrameRow> Frames { get; } = new();

    /// <summary>The currently selected frame.</summary>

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

    /// <summary>Tagged fields found in the current capture.</summary>
    public ObservableCollection<TaggedFieldRow> TaggedFields { get; } = new();

    /// <summary>The currently selected tagged field.</summary>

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

    /// <summary>Structured decode rows for the selected frame/field payload.</summary>
    public ObservableCollection<EntryRow> Entries { get; } = new();

    /// <summary>The currently selected decoded entry (drives the hex highlight).</summary>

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

    /// <summary>Hex-dump lines for the selected payload.</summary>
    public ObservableCollection<HexLineRow> HexLines { get; } = new();

    /// <summary>The currently selected hex line (selecting it picks the covering entry).</summary>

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

    /// <summary>Status line text.</summary>
    public string StatusText { get => _statusText; private set => SetField(ref _statusText, value); }

    /// <summary>Live source kinds.</summary>

    /// <summary>Live source kinds.</summary>
    public IReadOnlyList<string> LiveKinds { get; } = new[] { "File tail", "TCP listener", "Serial port", "Network capture" };

    /// <summary>The selected live source kind.</summary>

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
                OnPropertyChanged(nameof(IsNetworkLive));
                if (IsSerialLive)
                {
                    RefreshSerialPorts();
                }

                if (IsNetworkLive)
                {
                    RefreshCaptureDevices();
                }
            }
        }
    }

    /// <summary>Whether the file-tail live source is selected (its options row is shown).</summary>

    /// <summary>Whether the file-tail live source is selected (its options row is shown).</summary>
    public bool IsFileTailLive => SelectedLiveKind == "File tail";

    /// <summary>Whether the TCP listener live source is selected (its options row is shown).</summary>

    /// <summary>Whether the TCP listener live source is selected (its options row is shown).</summary>
    public bool IsTcpLive => SelectedLiveKind == "TCP listener";

    /// <summary>Whether the serial port live source is selected (its options row is shown).</summary>

    /// <summary>Whether the serial port live source is selected (its options row is shown).</summary>
    public bool IsSerialLive => SelectedLiveKind == "Serial port";

    /// <summary>Whether the network-capture live source is selected (its options row is shown).</summary>

    /// <summary>Whether the network-capture live source is selected (its options row is shown).</summary>
    public bool IsNetworkLive => SelectedLiveKind == "Network capture";

    /// <summary>Live target: capture file path (file tail) or TCP port number (listener). Serial uses the port/baud selectors.</summary>

    /// <summary>Live target: capture file path (file tail) or TCP port number (listener). Serial uses the port/baud selectors.</summary>
    public string LiveTarget { get => _liveTarget; set => SetField(ref _liveTarget, value); }

    /// <summary>Serial port names found on this machine.</summary>

    /// <summary>Serial port names found on this machine.</summary>
    public ObservableCollection<string> SerialPorts { get; } = new();

    /// <summary>The selected serial port.</summary>

    /// <summary>The selected serial port.</summary>
    public string? SelectedSerialPort { get => _selectedSerialPort; set => SetField(ref _selectedSerialPort, value); }

    /// <summary>Serial baud-rate choices.</summary>

    /// <summary>Serial baud-rate choices.</summary>
    public IReadOnlyList<int> BaudRates { get; } = new[] { 9600, 19200, 38400, 57600, 115200 };

    /// <summary>The selected serial baud rate.</summary>

    /// <summary>The selected serial baud rate.</summary>
    public int SelectedBaudRate { get => _selectedBaudRate; set => SetField(ref _selectedBaudRate, value); }

    /// <summary>Network capture devices found via libpcap on this machine.</summary>

    /// <summary>Network capture devices found via libpcap on this machine.</summary>
    public ObservableCollection<LiveCaptureDevice> CaptureDevices { get; } = new();

    /// <summary>The selected network capture device.</summary>

    /// <summary>The selected network capture device.</summary>
    public LiveCaptureDevice? SelectedCaptureDevice { get => _selectedCaptureDevice; set => SetField(ref _selectedCaptureDevice, value); }

    /// <summary>Optional BPF filter for network capture (for example <c>tcp port 9000</c>); empty means no filter.</summary>

    /// <summary>Optional BPF filter for network capture (for example <c>tcp port 9000</c>); empty means no filter.</summary>
    public string CaptureFilter { get => _captureFilter; set => SetField(ref _captureFilter, value); }

    /// <summary>Whether live rescans keep following the newest frame/field.</summary>

    /// <summary>Whether live rescans keep following the newest frame/field.</summary>
    public bool FollowLatest { get => _followLatest; set => SetField(ref _followLatest, value); }

    /// <summary>Whether a live source is currently running.</summary>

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

    /// <summary>Start/stop button caption for the live source.</summary>
    public string LiveButtonText => IsLive ? "Stop live" : "Start live";

    /// <summary>Schema preview kinds.</summary>

    /// <summary>Schema preview kinds.</summary>
    public IReadOnlyList<string> SchemaKinds { get; } = new[] { "JSON", "C#", "TypeScript", "Python", "Go", "Rust", "Dart", "Kotlin" };

    private string _selectedSchemaKind = "JSON";

    /// <summary>The selected schema preview kind.</summary>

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

    /// <summary>Whether a frame/field is selected (enables bookmark/note buttons).</summary>
    public bool HasSelectedFrame => IsTaggedMode ? _selectedTaggedField is not null : _selectedFrame is not null;

    /// <summary>Note text being typed for the selected frame/field.</summary>

    /// <summary>Note text being typed for the selected frame/field.</summary>
    public string FrameNoteText { get => _frameNoteText; set => SetField(ref _frameNoteText, value); }

    /// <summary>Hex search pattern text (hex bytes like <c>DE AD BE EF</c>, or literal text in Text mode).</summary>

    /// <summary>Hex search pattern text (hex bytes like <c>DE AD BE EF</c>, or literal text in Text mode).</summary>
    public string HexSearchText { get => _hexSearchText; set => SetField(ref _hexSearchText, value); }

    /// <summary>Hex search modes.</summary>

    /// <summary>Hex search modes.</summary>
    public IReadOnlyList<string> HexSearchModes { get; } = new[] { "Hex pattern", "Text" };

    /// <summary>The selected hex search mode.</summary>

    /// <summary>The selected hex search mode.</summary>
    public string SelectedHexSearchMode { get => _selectedHexSearchMode; set => SetField(ref _selectedHexSearchMode, value); }

    /// <summary>Whether the hex-editor strip is shown.</summary>

    /// <summary>Whether the hex-editor strip is shown.</summary>
    public bool IsHexEditorOpen { get => _isHexEditorOpen; private set => SetField(ref _isHexEditorOpen, value); }

    /// <summary>Hex payload text being edited (space-separated bytes).</summary>

    /// <summary>Hex payload text being edited (space-separated bytes).</summary>
    public string HexEditText { get => _hexEditText; set => SetField(ref _hexEditText, value); }

    /// <summary>Whether the send/craft strip is shown.</summary>

    /// <summary>Whether the send/craft strip is shown.</summary>
    public bool IsSendOpen { get => _isSendOpen; private set => SetField(ref _isSendOpen, value); }

    /// <summary>Frame bytes to send, as hex text.</summary>

    /// <summary>Frame bytes to send, as hex text.</summary>
    public string SendHexText { get => _sendHexText; set => SetField(ref _sendHexText, value); }

    /// <summary>TCP send target as <c>host:port</c>.</summary>

    /// <summary>TCP send target as <c>host:port</c>.</summary>
    public string SendTarget { get => _sendTarget; set => SetField(ref _sendTarget, value); }

    /// <summary>Send transport choices.</summary>

    /// <summary>Send transport choices.</summary>
    public IReadOnlyList<string> SendKinds { get; } = new[] { "TCP", "Serial" };

    /// <summary>The selected send transport.</summary>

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

    /// <summary>Whether TCP send options are shown.</summary>
    public bool IsSendTcp => SelectedSendKind == "TCP";

    /// <summary>Whether serial send options are shown.</summary>

    /// <summary>Whether serial send options are shown.</summary>
    public bool IsSendSerial => SelectedSendKind == "Serial";

    /// <summary>Records a successfully opened file at the front of the recent-files list (persisted via settings).</summary>

}
