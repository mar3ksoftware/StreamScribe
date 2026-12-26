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

    /// <summary>Closes the hex-editor strip without applying.</summary>
    public void CloseHexEditor() => IsHexEditorOpen = false;

    /// <summary>Applies the edited payload bytes into the capture at the selected payload offset.</summary>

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

}
