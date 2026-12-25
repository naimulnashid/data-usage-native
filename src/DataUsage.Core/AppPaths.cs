using System.Text.Json;
using System.Text.Json.Nodes;

namespace DataUsage.Core;

/// <summary>
/// Where everything lives. Two places, on purpose:
/// <list type="bullet">
/// <item><b>The data folder</b> (default <c>D:\PersistentData\data-usage-native</c>)
/// holds what must survive a Windows reset: the database, its backup, logos
/// and settings. It must not be on the system drive - that is the whole point.</item>
/// <item><b>The local folder</b> (<c>%LOCALAPPDATA%\Data Usage Native</c>) holds
/// what is cheap to lose: UI preferences, the pointer to the data folder, logs
/// and scratch. Scratch holds a ~99 MB snapshot mid-run, so it must stay out of
/// the synced data folder: every run would upload a full copy of the raw
/// usage history and then delete it.</item>
/// </list>
/// Scratch is the exception: see <see cref="ScratchDir"/>.
/// </summary>
public static class AppPaths
{
    public const string DataDirVariable = "DATAUSAGE_DATA_DIR";

    /// <summary>What the installer offers, and what this machine uses.</summary>
    public const string DefaultDataDir = @"D:\PersistentData\data-usage-native";

    private const string LocalDirVariable = "DATAUSAGE_LOCAL_DIR";

    public static string LocalDir { get; } = Environment.GetEnvironmentVariable(LocalDirVariable) is { Length: > 0 } local
        ? local
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Data Usage Native");

    /// <summary>A demo or test run, with both folders moved: it must not reach outside this PC.</summary>
    public static bool IsDemoRun => Environment.GetEnvironmentVariable(LocalDirVariable) is { Length: > 0 };

    public static string LocationFile => Path.Combine(LocalDir, "location.json");

    /// <summary>
    /// <c>DataUsageNative-scratch</c> at the root of the data folder's drive
    /// (<c>D:\DataUsageNative-scratch</c>) - beside the synced tree, not in it -
    /// and the local folder's <c>scratch</c> only when the data folder is on the
    /// system drive or <c>DATAUSAGE_LOCAL_DIR</c> is set (demo and test runs).
    /// <para>Not the system drive, because every hourly read writes ~99 MB plus
    /// journal replay there and deletes it - about 5 GB a day of churn on the
    /// drive Windows itself runs from, often the smallest and fullest one, and
    /// the one System Restore's shadow copies live on.</para>
    /// </summary>
    public static string ScratchDir =>
        Environment.GetEnvironmentVariable(LocalDirVariable) is not { Length: > 0 }
        && DataDir is { } data && !IsOnSystemDrive(data)
            ? Path.Combine(Path.GetPathRoot(Path.GetFullPath(data))!, "DataUsageNative-scratch")
            : Path.Combine(LocalDir, "scratch");

    public static string LogsDir => Path.Combine(LocalDir, "logs");

    /// <summary>
    /// The data folder, or null when none has been chosen yet (a fresh install
    /// before its first run, or after a reset). <see cref="DataDirVariable"/>
    /// overrides it, which the demo and screenshot runs rely on.
    /// </summary>
    public static string? DataDir => Environment.GetEnvironmentVariable(DataDirVariable) is { Length: > 0 } env
        ? Path.GetFullPath(env)
        : ReadLocation().DataDir;

    /// <summary>
    /// The working database: in the folder <c>settings.json</c> names, else
    /// <c>live\</c> in the data folder. Throws <see cref="IOException"/> when that
    /// file is there and cannot be read: guessing would open the wrong database.
    /// </summary>
    public static string DatabasePath(string dataDir) =>
        Path.Combine(DeviceSettings.LiveDirOf(dataDir) ?? DefaultLiveDir(dataDir), "data-usage.db");

    public static string DefaultLiveDir(string dataDir) => Path.Combine(dataDir, "live");

    /// <summary>
    /// The restore source. Written with SQLite's backup API, so it is one
    /// internally consistent file - unlike the live database, whose WAL
    /// sidecars a sync client can upload out of step with it.
    /// </summary>
    public static string BackupPath(string dataDir) => Path.Combine(dataDir, "data-usage.db");

    public static string LogosDir(string dataDir) => Path.Combine(dataDir, "logos");

    /// <summary>
    /// A phone's own logos, <c>logos\&lt;slug&gt;</c>. Apart from the PC's
    /// because an alias maps a name to a mark for one device only: both
    /// phones have an app called Settings, and on the PC that is Windows.
    /// </summary>
    public static string PhoneLogosDir(string dataDir, string slug) => Path.Combine(LogosDir(dataDir), slug);

    public static string SettingsPath(string dataDir) => Path.Combine(dataDir, "settings.json");

    /// <summary>The SRUM database this machine writes.</summary>
    public static string SrumPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"System32\sru\SRUDB.dat");

    /// <summary>
    /// Where the elevated snapshot task left its copy before the task said
    /// where (<see cref="Collect.ScheduledTasks.SnapshotDir"/> reads that, and
    /// falls back to this). Created by the installer as admin-writable,
    /// user-readable, so nothing the user runs can plant a link in a directory
    /// an administrator writes to.
    /// </summary>
    public static string SnapshotDir =>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Data Usage Native", "work");

    public sealed record Location(string? DataDir, bool AllowSystemDrive);

    public static Location ReadLocation()
    {
        try
        {
            if (!File.Exists(LocationFile)) return new(null, false);
            var node = JsonNode.Parse(File.ReadAllText(LocationFile));
            var dir = node?["dataDir"]?.GetValue<string>();
            var allow = node?["allowSystemDrive"]?.GetValue<bool>() ?? false;
            return new(string.IsNullOrWhiteSpace(dir) ? null : dir, allow);
        }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidOperationException or UnauthorizedAccessException)
        {
            return new(null, false);
        }
    }

    public static void WriteLocation(string dataDir, bool allowSystemDrive)
    {
        Directory.CreateDirectory(LocalDir);
        var json = new JsonObject { ["dataDir"] = Path.GetFullPath(dataDir), ["allowSystemDrive"] = allowSystemDrive };
        File.WriteAllText(LocationFile, json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>True when <paramref name="path"/> is on the drive Windows is installed on.</summary>
    public static bool IsOnSystemDrive(string path)
    {
        var system = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? @"C:\";
        return string.Equals(Path.GetPathRoot(Path.GetFullPath(path)), system, StringComparison.OrdinalIgnoreCase);
    }
}
