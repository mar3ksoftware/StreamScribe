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

    /// <summary>Finds the next hex/text search hit (wraps around), selecting its frame, line and covering entry.</summary>
    public void FindNextSearch() => FindSearch(next: true);

    /// <summary>Finds the previous hex/text search hit (wraps around).</summary>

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

}
