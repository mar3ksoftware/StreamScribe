namespace StreamScribe.Studio.Services;

/// <summary>
/// On-disk Studio session / share payload (JSON). A session remembers the
/// assembly, selected type, capture source and framing options plus per-frame
/// bookmarks and notes; a share payload additionally embeds the capture bytes
/// (base64) so it can be handed to someone else as a file or clipboard text —
/// there is no hosted backend in the standalone app.
/// </summary>
public sealed class SessionFileData
{
    /// <summary>Payload flavor: <c>streamscribe-session/1</c> or <c>streamscribe-share/1</c>.</summary>
    public string Format { get; set; } = "streamscribe-session/1";

    /// <summary>Model assembly path, or <c>(built-in demo models)</c> for the demo.</summary>
    public string? AssemblyPath { get; set; }

    /// <summary>Full name of the selected model type.</summary>
    public string? SelectedTypeFullName { get; set; }

    /// <summary>Capture file path when the capture is file-backed; otherwise a display label.</summary>
    public string? CapturePath { get; set; }

    /// <summary>Embedded capture bytes (base64) for demo/live/share captures; <c>null</c> when file-backed.</summary>
    public string? CaptureBase64 { get; set; }

    /// <summary>Capture shape: <c>Frames</c> or <c>Tagged fields</c>.</summary>
    public string? CaptureMode { get; set; }

    /// <summary>Frame length-prefix width.</summary>
    public string? Prefix { get; set; }

    /// <summary>Frame length-prefix byte order.</summary>
    public string? Endian { get; set; }

    /// <summary>Schema preview kind.</summary>
    public string? SchemaKind { get; set; }

    /// <summary>Whether the schema preview used annotated model forms.</summary>
    public bool AnnotateModels { get; set; }

    /// <summary>Selected frame/field index to restore.</summary>
    public int? SelectedIndex { get; set; }

    /// <summary>Bookmarked frame/field indices.</summary>
    public List<int> Bookmarks { get; set; } = new();

    /// <summary>Per-frame/field notes keyed by index (as a string for JSON).</summary>
    public Dictionary<string, string> FrameNotes { get; set; } = new();
}
