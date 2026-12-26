using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using StreamScribe.Studio.Services;
using StreamScribe.Studio.ViewModels;

namespace StreamScribe.Studio.Views;

public partial class MainWindow
{
    private async void OnExportFramesJson(object? sender, RoutedEventArgs e)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export decoded frames (JSON)",
            SuggestedFileName = "decoded-frames.json",
        });
        var path = file?.TryGetLocalPath();
        if (path is not null)
        {
            Run(() => _viewModel.ExportFramesJson(path));
        }
    }

    private async void OnExportFramesCsv(object? sender, RoutedEventArgs e)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export decoded frames (CSV)",
            SuggestedFileName = "decoded-frames.csv",
        });
        var path = file?.TryGetLocalPath();
        if (path is not null)
        {
            Run(() => _viewModel.ExportFramesCsv(path));
        }
    }

    private async void OnCopyPayloadCSharp(object? sender, RoutedEventArgs e) => await CopyPayloadLiteralAsync("C#");

    private async void OnCopyPayloadRust(object? sender, RoutedEventArgs e) => await CopyPayloadLiteralAsync("Rust");

    private async void OnCopyPayloadPython(object? sender, RoutedEventArgs e) => await CopyPayloadLiteralAsync("Python");

    private async System.Threading.Tasks.Task CopyPayloadLiteralAsync(string kind)
    {
        var text = _viewModel.BuildSelectedPayloadLiteral(kind);
        if (text is null)
        {
            return;
        }

        try
        {
            if (Clipboard is not null)
            {
                await Clipboard.SetTextAsync(text);
            }

            _viewModel.SetStatus($"Selected payload copied as {kind} array literal ({text.Length} chars).");
        }
        catch (Exception ex)
        {
            _viewModel.SetStatus($"Copy payload failed: {ex.Message}");
        }
    }

    private async void OnCopySchema(object? sender, RoutedEventArgs e)
    {
        var text = _viewModel.BuildSchemaText();
        if (text is null)
        {
            return;
        }

        try
        {
            if (Clipboard is not null)
            {
                await Clipboard.SetTextAsync(text);
            }

            _viewModel.SetStatus($"Schema ({_viewModel.SelectedSchemaKind}) copied to clipboard ({text.Length} chars).");
        }
        catch (Exception ex)
        {
            _viewModel.SetStatus($"Copy schema failed: {ex.Message}");
        }
    }

    private async void OnSaveSchema(object? sender, RoutedEventArgs e)
    {
        var text = _viewModel.BuildSchemaText();
        if (text is null)
        {
            return;
        }

        var suggestedName = _viewModel.SelectedSchemaKind switch
        {
            "C#" => "schema.cs",
            "TypeScript" => "schema.ts",
            "Python" => "schema.py",
            "Go" => "schema.go",
            "Rust" => "schema.rs",
            "Dart" => "schema.dart",
            "Kotlin" => "schema.kt",
            _ => "schema.json",
        };
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save schema to",
            SuggestedFileName = suggestedName,
        });
        var path = file?.TryGetLocalPath();
        if (path is not null)
        {
            Run(() =>
            {
                File.WriteAllText(path, text);
                _viewModel.SetStatus($"Schema ({_viewModel.SelectedSchemaKind}) written to {path}.");
            });
        }
    }

}
