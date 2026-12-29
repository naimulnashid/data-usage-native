using System.Text.Json;

namespace DataUsage.Core;

/// <summary>
/// Settings that belong to the history rather than the install, so they live
/// in the data folder and survive a reset: <c>settings.json</c>.
/// </summary>
public sealed class DeviceSettings
{
    /// <summary>
    /// What this machine is called on the page head. Windows has nothing to
    /// read for it, and a hostname is rarely what a person calls their laptop.
    /// </summary>
    public string? DeviceLabel { get; set; }

    /// <summary>
    /// The app the overview splits out from everything else, by its resolved
    /// (original, not renamed) name - for a machine where one app dwarfs the
    /// rest. Null for no split card.
    /// </summary>
    public string? SplitApp { get; set; }

    /// <summary>
    /// The phones' cloud inbox, emptied on every collector run; null when no
    /// phone reports to this PC. See <see cref="Android.Inbox"/>.
    /// </summary>
    public Android.InboxSettings? Inbox { get; set; }

    /// <summary>
    /// How often Windows' usage database is read, one of
    /// <see cref="ReadSchedule.Choices"/>; null for the default. Here rather
    /// than with the app's preferences because the collector obeys it.
    /// </summary>
    public int? ReadEveryHours { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public ReadSchedule Schedule => ReadSchedule.From(ReadEveryHours);

    /// <summary>
    /// The folder of the working database when it is not <c>live\</c> in the
    /// data folder, so a sync client need not see it. Kept here, with the
    /// history, so a reinstall after a reset finds it. Set by
    /// <see cref="Data.LiveFolder.Move"/>.
    /// </summary>
    public string? LiveDir { get; set; }

    /// <summary>
    /// <see cref="LiveDir"/> alone, read strictly: an unreadable file throws
    /// rather than passing for "not set". Retried, since a sync client can hold
    /// the file for a moment.
    /// </summary>
    internal static string? LiveDirOf(string dataDir) =>
        ForChange(dataDir).LiveDir is { } dir && !string.IsNullOrWhiteSpace(dir) ? Path.GetFullPath(dir.Trim()) : null;

    /// <summary>
    /// The settings to change and <see cref="Save"/>: read strictly, where
    /// <see cref="Load"/> gives the defaults for a file it cannot read, which
    /// saved back would drop the phones' inbox and the database's folder.
    /// </summary>
    public static DeviceSettings ForChange(string dataDir)
    {
        var path = AppPaths.SettingsPath(dataDir);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return File.Exists(path) ? JsonSerializer.Deserialize<DeviceSettings>(File.ReadAllText(path), Options) ?? new() : new();
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
            {
                if (attempt == 5) throw new IOException($"{path} could not be read, so the settings in it (the database's folder among them) are unknown: {ex.Message}", ex);
                Thread.Sleep(100);
            }
        }
    }

    public string Label => string.IsNullOrWhiteSpace(DeviceLabel) ? Environment.MachineName : DeviceLabel.Trim();

    public string? Split => string.IsNullOrWhiteSpace(SplitApp) ? null : SplitApp.Trim();

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static DeviceSettings Load(string dataDir)
    {
        try
        {
            var path = AppPaths.SettingsPath(dataDir);
            if (File.Exists(path)) return JsonSerializer.Deserialize<DeviceSettings>(File.ReadAllText(path), Options) ?? new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
        }
        return new();
    }

    public void Save(string dataDir)
    {
        Directory.CreateDirectory(dataDir);
        var path = AppPaths.SettingsPath(dataDir);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Options));
        File.Move(tmp, path, overwrite: true);
    }
}
