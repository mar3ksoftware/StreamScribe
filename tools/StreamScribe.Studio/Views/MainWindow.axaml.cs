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
