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
    private void OnAutoDetectFraming(object? sender, RoutedEventArgs e) => Run(() => _viewModel.AutoDetectFraming());

    private void OnChartMember(object? sender, RoutedEventArgs e) => Run(() => _viewModel.ShowNumericChart());

    private void OnNextHexPage(object? sender, RoutedEventArgs e) => Run(() => _viewModel.NextHexPage());

    private void OnPrevHexPage(object? sender, RoutedEventArgs e) => Run(() => _viewModel.PreviousHexPage());

    private async void OnVerifyBaseline(object? sender, RoutedEventArgs e)
    {
        var path = await PickFileAsync(
            "Baseline file (ScribeBaseline.txt)",
            new FilePickerFileType("Text baselines") { Patterns = new[] { "*.txt", "*.*" } });
        if (path is not null)
        {
            Run(() => _viewModel.VerifyBaselineFromFile(path));
        }
    }

    private async void OnDumpBaseline(object? sender, RoutedEventArgs e)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Dump baseline to",
            SuggestedFileName = "ScribeBaseline.txt",
            FileTypeChoices = new[] { new FilePickerFileType("Text baselines") { Patterns = new[] { "*.txt" } } },
        });
        var path = file?.TryGetLocalPath();
        if (path is not null)
        {
            Run(() => _viewModel.DumpBaselineToFile(path));
        }
    }

    private async void OnOpenPcap(object? sender, RoutedEventArgs e)
    {
        var path = await PickFileAsync(
            "Open pcap/pcapng capture",
            new FilePickerFileType("Packet captures") { Patterns = new[] { "*.pcap", "*.pcapng", "*.cap", "*.*" } });
        if (path is not null)
        {
            Run(() => _viewModel.LoadPcap(path));
        }
    }

    private async void OnImportSchema(object? sender, RoutedEventArgs e)
    {
        var path = await PickFileAsync(
            "Import JSON Schema (generates a C# model)",
            new FilePickerFileType("JSON Schema") { Patterns = new[] { "*.json", "*.*" } });
        if (path is not null)
        {
            Run(() => _viewModel.ImportJsonSchema(path));
        }
    }

    private async void OnOpenSession(object? sender, RoutedEventArgs e)
    {
        var path = await PickFileAsync(
            "Open session/share file",
            new FilePickerFileType("Studio session/share (JSON)") { Patterns = new[] { "*.json", "*.*" } });
        if (path is not null)
        {
            Run(() => _viewModel.LoadSession(path));
        }
    }

    private async void OnSaveSession(object? sender, RoutedEventArgs e)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save session to",
            SuggestedFileName = "streamscribe-session.json",
        });
        var path = file?.TryGetLocalPath();
        if (path is not null)
        {
            Run(() => _viewModel.SaveSession(path));
        }
    }

    private async void OnOpenShare(object? sender, RoutedEventArgs e)
    {
        var path = await PickFileAsync(
            "Open share file",
            new FilePickerFileType("Studio share payload (JSON)") { Patterns = new[] { "*.json", "*.*" } });
        if (path is not null)
        {
            Run(() => _viewModel.LoadSession(path));
        }
    }

    private async void OnCompareCapture(object? sender, RoutedEventArgs e)
    {
        var path = await PickFileAsync(
            "Compare capture to load",
            new FilePickerFileType("Capture files") { Patterns = new[] { "*.bin", "*.cap", "*.dat", "*.*" } });
        if (path is not null)
        {
            Run(() => _viewModel.LoadCompareCapture(path));
        }
    }

    private void OnShowCaptureDiff(object? sender, RoutedEventArgs e) => Run(() => _viewModel.ShowCaptureDiff());

    private void OnShowDecodedDiff(object? sender, RoutedEventArgs e) => Run(() => _viewModel.ShowDecodedDiff());

    private void OnClearCompare(object? sender, RoutedEventArgs e) => Run(() => _viewModel.ClearCompare());

    private void OnWatchMember(object? sender, RoutedEventArgs e) => Run(() => _viewModel.ShowFieldWatch());

    private void OnCaptureStats(object? sender, RoutedEventArgs e) => Run(() => _viewModel.ShowCaptureStats());

    private void OnTimeline(object? sender, RoutedEventArgs e) => Run(() => _viewModel.ShowTimeline());

    private void OnToggleHexEditor(object? sender, RoutedEventArgs e) => Run(() => _viewModel.ToggleHexEditor());

    private void OnApplyHexEdit(object? sender, RoutedEventArgs e) => Run(() => _viewModel.ApplyHexEdit());

    private void OnCloseHexEditor(object? sender, RoutedEventArgs e) => _viewModel.CloseHexEditor();

    private void OnShowEdits(object? sender, RoutedEventArgs e) => Run(() => _viewModel.ShowEdits());

    private void OnRevertEdits(object? sender, RoutedEventArgs e) => Run(() => _viewModel.RevertEdits());

    private void OnToggleSendEditor(object? sender, RoutedEventArgs e) => Run(() => _viewModel.ToggleSendEditor());

    private async void OnSendFrameClick(object? sender, RoutedEventArgs e)
    {
        await _viewModel.SendFrameAsync();
    }

    private void OnCloseSendEditor(object? sender, RoutedEventArgs e) => _viewModel.CloseSendEditor();

    private async void OnRunJsDissector(object? sender, RoutedEventArgs e)
    {
        var path = await PickFileAsync(
            "JavaScript dissector script",
            new FilePickerFileType("JavaScript") { Patterns = new[] { "*.js", "*.*" } });
        if (path is not null)
        {
            Run(() => _viewModel.RunJsDissector(path));
        }
    }

    private async void OnCopyShare(object? sender, RoutedEventArgs e)
    {
        var text = _viewModel.BuildShareJson();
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

            _viewModel.SetStatus($"Share payload copied to clipboard ({text.Length} chars). Paste it into a file and share it; opening is File → Open session/share….");
        }
        catch (Exception ex)
        {
            _viewModel.SetStatus($"Copy share payload failed: {ex.Message}");
        }
    }

    private async void OnSaveShare(object? sender, RoutedEventArgs e)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save share payload to",
            SuggestedFileName = "streamscribe-share.json",
        });
        var path = file?.TryGetLocalPath();
        if (path is not null)
        {
            Run(() => _viewModel.SaveShareFile(path));
        }
    }

    private void OnAddFrameNote(object? sender, RoutedEventArgs e) => Run(() => _viewModel.AddFrameNote());

    private void OnToggleBookmark(object? sender, RoutedEventArgs e) => Run(() => _viewModel.ToggleBookmark());

    private void OnFindNextSearch(object? sender, RoutedEventArgs e) => Run(() => _viewModel.FindNextSearch());

    private void OnFindPrevSearch(object? sender, RoutedEventArgs e) => Run(() => _viewModel.FindPreviousSearch());

    private void OnRescan(object? sender, RoutedEventArgs e) => Run(() => _viewModel.Rescan());

    private void OnExit(object? sender, RoutedEventArgs e)
    {
        _viewModel.StopLive();
        Close();
    }

}
