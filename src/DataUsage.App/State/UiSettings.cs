using System.Text.Json;
using System.Text.Json.Serialization;
using DataUsage.Core;
using DataUsage.Core.View;

namespace DataUsage.App.State;

/// <summary>
/// The app's own preferences, in the local folder: cheap to lose, so they do
/// not belong with the history on the data drive. A file that cannot be
/// read means the defaults for now, and is never saved over with them.
/// </summary>
public sealed class UiSettings
{
    /// <summary>
    /// By App's list: "table" or "grid". The range chips that sat beside it
    /// (ScopeDays) went in 0.3.0; an old file's value is ignored on load.
    /// </summary>
    public string AppsView { get; set; } = "table";

    /// <summary>The device sidebar folded to its icon rail.</summary>
    public bool SidebarCollapsed { get; set; }

    /// <summary>Re-read the database when a collector run lands in it.</summary>
    public bool AutoRefresh { get; set; } = true;

    /// <summary>Closing the window keeps the app in the tray rather than exiting.</summary>
    public bool CloseToTray { get; set; } = true;

    /// <summary>A Windows notification when collection fails or stalls.</summary>
    public bool NotifyProblems { get; set; } = true;

    /// <summary>
    /// "dark", "light" or "system". Dark by default: it is what this app has
    /// always been. System follows Windows' app mode and keeps following it.
    /// </summary>
    public string Theme { get; set; } = "dark";

    /// <summary>Page zoom, 0.5 to 2: Ctrl+Plus / Ctrl+Minus / Ctrl+0, as in a browser.</summary>
    public double Zoom { get; set; } = 1;

    /// <summary>Whether the "still running in the tray" note has been shown once.</summary>
    public bool TrayNoteShown { get; set; }

    /// <summary>The newest failed run already notified, so one failure is one notification.</summary>
    public long NotifiedFailureId { get; set; }

    /// <summary>The last success a stall was notified against, so one stall is one notification.</summary>
    public string? NotifiedStallSince { get; set; }

    private static string FilePath => Path.Combine(AppPaths.LocalDir, "app-settings.json");

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>These are defaults standing in for a file that could not be read: saving them would lose what it holds.</summary>
    [JsonIgnore]
    public bool StandIn { get; private init; }

    /// <param name="known">What to go on with when the file cannot be read; null for the defaults.</param>
    public static UiSettings Load(UiSettings? known = null)
    {
        try
        {
            return SettingsFile.Read(FilePath) is { } text ? JsonSerializer.Deserialize<UiSettings>(text) ?? new UiSettings() : new UiSettings();
        }
        catch (IOException)
        {
            return known ?? new UiSettings { StandIn = true };
        }
        catch (JsonException)
        {
            // Damaged: nothing in it to keep.
            return new UiSettings();
        }
    }

    /// <summary>
    /// Set by the tray process. The file has two writers: the tray owns what
    /// has been notified (<see cref="TrayNoteShown"/>,
    /// <see cref="NotifiedFailureId"/>, <see cref="NotifiedStallSince"/>) and
    /// loads the file afresh before it changes anything; the window keeps its
    /// copy for as long as it is open, so its saves take those three from the
    /// file rather than write back what they were when it opened.
    /// </summary>
    public static bool IsTray { get; set; }

    public void Save()
    {
        if (StandIn) return;
        try
        {
            if (!IsTray)
            {
                var onDisk = Load(this);
                TrayNoteShown = onDisk.TrayNoteShown;
                NotifiedFailureId = onDisk.NotifiedFailureId;
                NotifiedStallSince = onDisk.NotifiedStallSince;
            }
            SettingsFile.Write(FilePath, JsonSerializer.Serialize(this, Options));
        }
        catch (IOException)
        {
            // A preference that did not stick is not worth an error.
        }
    }
}
