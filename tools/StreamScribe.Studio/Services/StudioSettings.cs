using System.Text.Json;

namespace StreamScribe.Studio.Services;

/// <summary>
/// Persisted Studio preferences (JSON under the per-user application-data
/// folder): recent files, light/dark theme choice, window bounds, and the
/// two adjustable pane widths. Loading never throws — a missing or corrupt
/// settings file simply yields defaults.
/// </summary>
public sealed class StudioSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    /// <summary>Recently opened files, most recent first (capped at 10).</summary>
    public List<string> RecentFiles { get; set; } = new();

    /// <summary>Whether the dark theme is active (default) or the light theme.</summary>
    public bool ThemeDark { get; set; } = true;

    /// <summary>Whether schema previews use annotated (copy-paste-ready) model forms by default.</summary>
    public bool AnnotateModels { get; set; }

    /// <summary>Saved main-window width in device-independent pixels (0 = unset).</summary>
    public double WindowWidth { get; set; }

    /// <summary>Saved main-window height in device-independent pixels (0 = unset).</summary>
    public double WindowHeight { get; set; }

    /// <summary>Saved main-window left position (0 = unset).</summary>
    public double WindowLeft { get; set; }

    /// <summary>Saved main-window top position (0 = unset).</summary>
    public double WindowTop { get; set; }

    /// <summary>Saved width of the frames pane column (0 = default).</summary>
    public double PaneLeftWidth { get; set; }

    /// <summary>Saved width of the hex pane column (0 = default).</summary>
    public double PaneCenterWidth { get; set; }

    private static string SettingsDirectory =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "StreamScribe.Studio");

    private static string SettingsPath => Path.Combine(SettingsDirectory, "settings.json");

    /// <summary>Loads the persisted settings, or defaults when none exist yet.</summary>
    public static StudioSettings Load()
    {
        try
        {
            var path = SettingsPath;
            if (File.Exists(path))
            {
                return JsonSerializer.Deserialize<StudioSettings>(File.ReadAllText(path), JsonOptions)
                    ?? new StudioSettings();
            }
        }
        catch (Exception)
        {
            // Corrupt or inaccessible settings: fall back to defaults.
        }

        return new StudioSettings();
    }

    /// <summary>Saves the settings (best effort; failures are ignored).</summary>
    public void Save()
    {
        try
        {
            Directory.CreateDirectory(SettingsDirectory);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch (Exception)
        {
            // Preferences are cosmetic; never block shutdown on them.
        }
    }

    /// <summary>
    /// Moves <paramref name="path"/> to the front of the recent-files list and
    /// persists the change.
    /// </summary>
    /// <returns>Whether the list changed.</returns>
    public bool TouchRecent(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.StartsWith('('))
        {
            return false; // Placeholders such as "(demo capture)" are not files.
        }

        var before = string.Join("\n", RecentFiles);
        RecentFiles.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        RecentFiles.Insert(0, path);
        if (RecentFiles.Count > 10)
        {
            RecentFiles.RemoveRange(10, RecentFiles.Count - 10);
        }

        var changed = !string.Equals(before, string.Join("\n", RecentFiles), StringComparison.Ordinal);
        if (changed)
        {
            Save();
        }

        return changed;
    }
}
