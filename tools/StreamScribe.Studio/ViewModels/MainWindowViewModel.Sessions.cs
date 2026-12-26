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

public sealed partial class MainWindowViewModel
{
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

}
