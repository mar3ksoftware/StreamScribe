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
    private int _searchNeedleLength;

    /// <summary>Clears per-capture tool state (compare capture, edits, bookmarks, notes, search hits).</summary>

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

    /// <summary>Formats bytes as space-separated uppercase hex.</summary>
    public static string ToHexString(byte[] bytes) => string.Join(" ", bytes.Select(b => b.ToString("X2")));

    /// <summary>Loads a second capture to diff against the current one.</summary>

    /// <summary>Loads a second capture to diff against the current one.</summary>
    public void LoadCompareCapture(string path)
    {
        _compareCapture = File.ReadAllBytes(path);
        _comparePath = path;
        StatusText = $"Compare capture loaded: {path} ({_compareCapture.Length} bytes). Tools → Show capture diff.";
    }

    /// <summary>Clears the compare capture.</summary>

    /// <summary>Clears the compare capture.</summary>
    public void ClearCompare()
    {
        _compareCapture = null;
        _comparePath = "";
        StatusText = "Capture comparison cleared.";
    }

    /// <summary>Shows a byte-level diff between the current capture and the compare capture.</summary>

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

    /// <summary>Shows a decoded-field diff between the selected payload and the same frame/field in the compare capture.</summary>

    /// <summary>Shows a decoded-field diff between the selected payload and the same frame/field in the compare capture.</summary>
    public void ShowDecodedDiff()
    {
        var type = SelectedType;
        if (type is null)
        {
            StatusText = "Select a model type first (decoded diff needs a type to decode both payloads).";
            return;
        }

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

        byte[] payloadA;
        byte[] payloadB;
        int index;
        if (IsTaggedMode)
        {
            if (SelectedTaggedField is null)
            {
                StatusText = "Select a tagged field first.";
                return;
            }

            index = SelectedTaggedField.Info.Index;
            var fieldsA = ScribeTagged.ScanFields(_capture);
            var fieldsB = ScribeTagged.ScanFields(_compareCapture);
            if (index >= fieldsB.Count)
            {
                StatusText = $"Compare capture has {fieldsB.Count} tagged field(s); field #{index} does not exist there.";
                return;
            }

            var infoA = fieldsA[index];
            var infoB = fieldsB[index];
            payloadA = CaptureSliceFrom(_capture, infoA.PayloadOffset, (int)Math.Min((long)infoA.DeclaredLength, Math.Max(0, _capture.Length - infoA.PayloadOffset)));
            payloadB = CaptureSliceFrom(_compareCapture, infoB.PayloadOffset, (int)Math.Min((long)infoB.DeclaredLength, Math.Max(0, _compareCapture.Length - infoB.PayloadOffset)));
        }
        else
        {
            if (SelectedFrame is null)
            {
                StatusText = "Select a frame first.";
                return;
            }

            index = SelectedFrame.Info.Index;
            var framing = CurrentFraming();
            var framesA = ScribeFraming.ScanFrames(_capture, framing);
            var framesB = ScribeFraming.ScanFrames(_compareCapture, framing);
            if (index >= framesB.Count)
            {
                StatusText = $"Compare capture has {framesB.Count} frame(s); frame #{index} does not exist there.";
                return;
            }

            var infoA = framesA[index];
            var infoB = framesB[index];
            payloadA = CaptureSliceFrom(_capture, infoA.PayloadOffset, (int)Math.Min((long)infoA.DeclaredLength, Math.Max(0, _capture.Length - infoA.PayloadOffset)));
            payloadB = CaptureSliceFrom(_compareCapture, infoB.PayloadOffset, (int)Math.Min((long)infoB.DeclaredLength, Math.Max(0, _compareCapture.Length - infoB.PayloadOffset)));
        }

        var entriesA = new Dictionary<string, string?>(StringComparer.Ordinal);
        var entriesB = new Dictionary<string, string?>(StringComparer.Ordinal);
        try
        {
            foreach (var entry in ScribeDebug.InspectEntries(type, payloadA))
            {
                if (!entry.IsMarker)
                {
                    entriesA[entry.Path] = entry.Preview;
                }
            }

            foreach (var entry in ScribeDebug.InspectEntries(type, payloadB))
            {
                if (!entry.IsMarker)
                {
                    entriesB[entry.Path] = entry.Preview;
                }
            }
        }
        catch (Exception ex)
        {
            StatusText = $"Decoded diff failed: {ex.Message}";
            return;
        }

        var kind = IsTaggedMode ? "field" : "frame";
        var lines = new List<string>
        {
            $"Decoded diff: {kind} #{index} of {type.Name}",
            $"A current: {payloadA.Length} B — {CapturePath}",
            $"B compare: {payloadB.Length} B — {_comparePath}",
        };
        var paths = new HashSet<string>(entriesA.Keys, StringComparer.Ordinal);
        paths.UnionWith(entriesB.Keys);
        var diffs = 0;
        foreach (var path in paths.OrderBy(p => p, StringComparer.Ordinal))
        {
            var hasA = entriesA.TryGetValue(path, out var valueA);
            var hasB = entriesB.TryGetValue(path, out var valueB);
            if (hasA && hasB && string.Equals(valueA, valueB, StringComparison.Ordinal))
            {
                continue;
            }

            diffs++;
            lines.Add($"  {path}: A={(hasA ? valueA ?? "(null)" : "<absent>")} -> B={(hasB ? valueB ?? "(null)" : "<absent>")}");
        }

        if (diffs == 0)
        {
            lines.Add("  (no decoded differences)");
        }

        ShowTextLines(lines, $"Decoded diff for {kind} #{index}: {diffs} differing field(s) ({type.Name}).");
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

}
