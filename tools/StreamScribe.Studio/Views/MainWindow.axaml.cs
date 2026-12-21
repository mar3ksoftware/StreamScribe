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

/// <summary>Main window hosts the view model and the file-picker menu actions.</summary>
public partial class MainWindow : Window
{
    private readonly MainWindowViewModel _viewModel;
    private readonly StudioSettings _settings;

    /// <summary>Creates the window, wires its view model, sets the app icon and loads the demo capture.</summary>
    public MainWindow()
    {
        _settings = StudioSettings.Load();
        _viewModel = new MainWindowViewModel(_settings);
        InitializeComponent();
        DataContext = _viewModel;
        ApplyPersistedWindowState();
        WireWindowChrome();
        // Stop live sources on every close path (window X, Alt+F4, File > Exit):
        // background capture tasks must not post to the dispatcher while the
        // application is shutting down.
        Closed += (_, _) => _viewModel.StopLive();
        Closing += (_, _) => SaveWindowState();
        try
        {
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://StreamScribe.Studio/Assets/icon.png")));
        }
        catch (Exception)
        {
            // The icon is decorative; run without it if the asset cannot load.
        }

        Run(() => _viewModel.LoadDemo());
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private void ApplyPersistedWindowState()
    {
        try
        {
            if (Avalonia.Application.Current is { } app)
            {
                app.RequestedThemeVariant = _settings.ThemeDark ? ThemeVariant.Dark : ThemeVariant.Light;
            }

            if (_settings.WindowWidth > 0)
            {
                Width = _settings.WindowWidth;
            }

            if (_settings.WindowHeight > 0)
            {
                Height = _settings.WindowHeight;
            }

            if (_settings.WindowWidth > 0 && (_settings.WindowLeft != 0 || _settings.WindowTop != 0))
            {
                Position = new Avalonia.PixelPoint((int)_settings.WindowLeft, (int)_settings.WindowTop);
            }

            var panes = this.FindControl<Grid>("PanesGrid");
            if (panes is not null && panes.ColumnDefinitions.Count >= 5)
            {
                if (_settings.PaneLeftWidth > 0)
                {
                    panes.ColumnDefinitions[0].Width = new GridLength(_settings.PaneLeftWidth);
                }

                if (_settings.PaneCenterWidth > 0)
                {
                    panes.ColumnDefinitions[2].Width = new GridLength(_settings.PaneCenterWidth);
                }
            }
        }
        catch (Exception)
        {
            // Persisted window state is cosmetic; ignore any failure.
        }
    }

    private void SaveWindowState()
    {
        try
        {
            _settings.WindowWidth = Width;
            _settings.WindowHeight = Height;
            _settings.WindowLeft = Position.X;
            _settings.WindowTop = Position.Y;
            var panes = this.FindControl<Grid>("PanesGrid");
            if (panes is not null && panes.ColumnDefinitions.Count >= 5)
            {
                _settings.PaneLeftWidth = panes.ColumnDefinitions[0].Width.Value;
                _settings.PaneCenterWidth = panes.ColumnDefinitions[2].Width.Value;
            }

            _settings.Save();
        }
        catch (Exception)
        {
            // Persisted window state is cosmetic; ignore any failure.
        }
    }

    private void WireWindowChrome()
    {
        try
        {
            DragDrop.SetAllowDrop(this, true);
            AddHandler(DragDrop.DragOverEvent, OnDragOver);
            AddHandler(DragDrop.DropEvent, OnDrop);
        }
        catch (Exception)
        {
            // Drag & drop is best-effort.
        }

        RebuildRecentMenu();
        _viewModel.RecentFiles.CollectionChanged += (_, _) => RebuildRecentMenu();
    }

    private void RebuildRecentMenu()
    {
        var menu = this.FindControl<MenuItem>("RecentMenu");
        if (menu is null)
        {
            return;
        }

        menu.Items.Clear();
        if (_viewModel.RecentFiles.Count == 0)
        {
            menu.Items.Add(new MenuItem { Header = "(no recent files)", IsEnabled = false });
            return;
        }

        foreach (var path in _viewModel.RecentFiles)
        {
            var captured = path;
            var item = new MenuItem { Header = path };
            ToolTip.SetTip(item, path);
            item.Click += (_, _) => OpenPathByExtension(captured);
            menu.Items.Add(item);
        }
    }

    private void OnClearRecent(object? sender, RoutedEventArgs e)
    {
        _settings.RecentFiles.Clear();
        _settings.Save();
        _viewModel.RecentFiles.Clear();
    }

    private void OpenPathByExtension(string path)
    {
        switch (Path.GetExtension(path).ToLowerInvariant())
        {
            case ".dll":
                Run(() => _viewModel.LoadAssembly(path));
                break;
            case ".pcap":
            case ".pcapng":
            case ".cap":
                Run(() => _viewModel.LoadPcap(path));
                break;
            case ".json":
                Run(() => _viewModel.LoadSession(path));
                break;
            default:
                Run(() => _viewModel.LoadCapture(path));
                break;
        }
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        try
        {
            e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
        }
        catch (Exception)
        {
            e.DragEffects = DragDropEffects.None;
        }

        e.Handled = true;
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        try
        {
            var path = e.DataTransfer.TryGetFiles()?.FirstOrDefault()?.TryGetLocalPath();
            if (path is not null)
            {
                OpenPathByExtension(path);
            }
        }
        catch (Exception ex)
        {
            _viewModel.SetStatus(ex.Message);
        }
    }

    private void OnToggleTheme(object? sender, RoutedEventArgs e)
    {
        _settings.ThemeDark = !_settings.ThemeDark;
        if (Avalonia.Application.Current is { } app)
        {
            app.RequestedThemeVariant = _settings.ThemeDark ? ThemeVariant.Dark : ThemeVariant.Light;
        }

        _settings.Save();
        _viewModel.SetStatus(_settings.ThemeDark ? "Dark theme (saved for next run)." : "Light theme (saved for next run).");
    }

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

    private void OnAutoDetectFraming(object? sender, RoutedEventArgs e) => Run(() => _viewModel.AutoDetectFraming());

    private void OnChartMember(object? sender, RoutedEventArgs e) => Run(() => _viewModel.ShowNumericChart());

    private void OnNextHexPage(object? sender, RoutedEventArgs e) => Run(() => _viewModel.NextHexPage());

    private void OnPrevHexPage(object? sender, RoutedEventArgs e) => Run(() => _viewModel.PreviousHexPage());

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
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.F3)
        {
            Run(() =>
            {
                if ((e.KeyModifiers & KeyModifiers.Shift) == KeyModifiers.Shift)
                {
                    _viewModel.FindPreviousSearch();
                }
                else
                {
                    _viewModel.FindNextSearch();
                }
            });
            e.Handled = true;
        }
        else if (e.Key == Key.F5)
        {
            Run(() => _viewModel.Rescan());
            e.Handled = true;
        }
        else if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.O)
        {
            _ = OpenCaptureAsync();
            e.Handled = true;
        }
        else if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.L)
        {
            Run(() => _viewModel.LoadDemo());
            e.Handled = true;
        }
    }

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

    private void Run(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            _viewModel.SetStatus(ex.Message);
        }
    }

    private async System.Threading.Tasks.Task<string?> PickFileAsync(string title, FilePickerFileType filter)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = new[] { filter },
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }
}
