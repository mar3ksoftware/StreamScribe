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

    private void ClearCapture()
    {
        lock (_captureLock)
        {
            _captureBytes.Clear();
            _capture = Array.Empty<byte>();
        }

        PostRescan();
    }

    private void PostStatus(string text) => SafePost(() => StatusText = text);

    /// <summary>Posts to the UI thread, ignoring a dispatcher that is already shutting down (window closing).</summary>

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
