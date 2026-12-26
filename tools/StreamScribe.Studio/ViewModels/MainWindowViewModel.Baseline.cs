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

}
