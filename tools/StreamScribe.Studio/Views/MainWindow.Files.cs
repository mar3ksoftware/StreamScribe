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
    private async void OnTailPcap(object? sender, RoutedEventArgs e)
    {
        var path = await PickFileAsync(
            "Pcap/pcapng file to tail (e.g. dumpcap output)",
            new FilePickerFileType("Packet captures") { Patterns = new[] { "*.pcap", "*.pcapng", "*.cap", "*.*" } });
        if (path is not null)
        {
            Run(() => _viewModel.StartPcapTail(path));
        }
    }

    private async void OnOpenAssembly(object? sender, RoutedEventArgs e)
    {
        var path = await PickFileAsync(
            "Open model assembly (your DLL with [ScribeSerializable] types)",
            new FilePickerFileType("DLL assemblies") { Patterns = new[] { "*.dll" } });
        if (path is not null)
        {
            Run(() => _viewModel.LoadAssembly(path));
        }
    }

    private void OnOpenCapture(object? sender, RoutedEventArgs e) => _ = OpenCaptureAsync();

    private async System.Threading.Tasks.Task OpenCaptureAsync()
    {
        var path = await PickFileAsync(
            "Open capture",
            new FilePickerFileType("Capture files") { Patterns = new[] { "*.bin", "*.cap", "*.dat", "*.*" } });
        if (path is not null)
        {
            Run(() => _viewModel.LoadCapture(path));
        }
    }

    /// <summary>Keyboard shortcuts: F5 rescan, Ctrl+O open capture, Ctrl+L load demo.</summary>

    private void OnLoadDemo(object? sender, RoutedEventArgs e) => Run(() => _viewModel.LoadDemo());

    private async void OnTailCaptureFile(object? sender, RoutedEventArgs e)
    {
        var path = await PickFileAsync(
            "Capture file to tail",
            new FilePickerFileType("Capture files") { Patterns = new[] { "*.bin", "*.cap", "*.dat", "*.*" } });
        if (path is not null)
        {
            Run(() =>
            {
                _viewModel.SelectedLiveKind = "File tail";
                _viewModel.LiveTarget = path;
                _viewModel.StartLive();
            });
        }
    }

    private async void OnPickTailFile(object? sender, RoutedEventArgs e)
    {
        var path = await PickFileAsync(
            "Capture file to tail",
            new FilePickerFileType("Capture files") { Patterns = new[] { "*.bin", "*.cap", "*.dat", "*.*" } });
        if (path is not null)
        {
            _viewModel.LiveTarget = path;
        }
    }

    private void OnToggleLive(object? sender, RoutedEventArgs e) => Run(() => _viewModel.ToggleLive());

    private void OnShowSchema(object? sender, RoutedEventArgs e) => Run(() => _viewModel.ShowSchema());

}
