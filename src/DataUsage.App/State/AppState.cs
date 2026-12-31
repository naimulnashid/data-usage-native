using DataUsage.Core;
using DataUsage.Core.Collect;
using DataUsage.Core.Data;
using DataUsage.Core.Naming;
using DataUsage.Core.Query;
using Microsoft.UI.Dispatching;

namespace DataUsage.App.State;

/// <summary>
/// Where the app's data comes from, and when it changes.
/// </summary>
/// <remarks>
/// <para>The pages read only the database; the scheduled collector is what
/// writes it. So "live refresh" is watching the database file and reloading
/// when a run lands - throttled, since the network sample writes every 15
/// minutes and a collection writes several times in a few seconds.</para>
/// <para>Queries run off the UI thread (a full-history query reads ~60k rows),
/// and each page asks for its own data; this class only holds what every page
/// shares: the device settings, the range, the colour map and the logos.</para>
/// </remarks>
public sealed class AppState : IDisposable
{
    private readonly DispatcherQueue _ui;
    private readonly UiSettings _settings;
    private FileSystemWatcher? _watcher;
    private DispatcherQueueTimer? _debounce;
    private string? _signature;
    private readonly DispatcherQueueTimer _health;

    public AppState(DispatcherQueue ui, UiSettings settings)
    {
        _ui = ui;
        _settings = settings;
        Logos = new LogoStore(ui);
        Logos.Changed += () => _ = ReloadAsync();
        Open();
        // A collection that stopped writes nothing, so its mark comes from a clock.
        _health = ui.CreateTimer();
        _health.Interval = TimeSpan.FromMinutes(1);
        _health.Tick += (_, _) => CheckHealth();
        _health.Start();
    }

    /// <summary>Raised on the UI thread when a device's sidebar mark comes or goes.</summary>
    public event Action? HealthChanged;

    /// <summary>What is wrong with a device (null for this PC), for the sidebar; null when nothing is.</summary>
    public DeviceProblem? Problem(PhoneDevice? phone) => phone is null ? Sync?.Problem(DateTime.UtcNow, Device.Schedule) : phone.Problem(DateTime.UtcNow);

    private string _problems = "";

    private void CheckHealth()
    {
        var now = string.Join('|', Phones.Select(Problem).Prepend(Problem(null)).Select(p => p?.Text));
        if (now == _problems) return;
        _problems = now;
        HealthChanged?.Invoke();
    }

    public string? DataDir { get; private set; }

    public DeviceSettings Device { get; private set; } = new();

    /// <summary>This PC's queries, whichever device is showing. The tray, the collector and Sync Status read these.</summary>
    public UsageQueries? Queries { get; private set; }

    /// <summary>Every phone that has reported, largest first, as of the last reload.</summary>
    public IReadOnlyList<PhoneDevice> Phones { get; private set; } = [];

    /// <summary>The phone being shown; null for this PC.</summary>
    public PhoneDevice? Phone { get; private set; }

    /// <summary>The phone's own queries when one is shown.</summary>
    public PhoneQueries? PhoneQueries { get; private set; }

    /// <summary>What the shared pages read: the phone's queries, or this PC's.</summary>
    public IDeviceQueries? Current => (IDeviceQueries?)PhoneQueries ?? Queries;

    /// <summary>The name on the page head and the sidebar's active row.</summary>
    public string DeviceLabel => Phone?.Label ?? Device.Label;

    /// <summary>
    /// Show a phone, or this PC with null. Its colours, logos and names are
    /// read afresh: each device has its own, and an alias that is right on
    /// the PC (Settings is Windows) is wrong on a phone.
    /// </summary>
    public async Task SelectAsync(string? phoneId)
    {
        if (phoneId == Phone?.Id) return;
        Phone = phoneId is null ? null : Phones.FirstOrDefault(p => p.Id == phoneId);
        SetDeviceQueries();
        await ReloadAsync();
    }

    private void SetDeviceQueries()
    {
        if (Phone is { } phone && DataDir is { } dir)
        {
            PhoneQueries = new PhoneQueries(_databasePath, phone.Id);
            Logos.SetFolder(AppPaths.PhoneLogosDir(dir, phone.Slug));
        }
        else
        {
            Phone = null;
            PhoneQueries = null;
            if (DataDir is { } d) Logos.SetFolder(AppPaths.LogosDir(d));
        }
    }

    /// <summary>
    /// By App's list as a table or a grid, remembered with the app's other
    /// preferences. Pages have no range any more: every figure covers all
    /// history, and the daily charts carry their own.
    /// </summary>
    public string AppsView
    {
        get => _settings.AppsView == "grid" ? "grid" : "table";
        set
        {
            _settings.AppsView = value;
            _settings.Save();
        }
    }

    public LogoStore Logos { get; }

    /// <summary>App name to colour, from all-time totals.</summary>
    public IReadOnlyDictionary<string, string> Colors { get; private set; } = new Dictionary<string, string>();

    /// <summary>Family group key to the colour the user chose, for the apps that have one.</summary>
    public IReadOnlyDictionary<string, string> ColorOverrides { get; private set; } = new Dictionary<string, string>();

    /// <summary>Name to logo, renames included.</summary>
    public IReadOnlyDictionary<string, AppIcon> Icons { get; private set; } = new Dictionary<string, AppIcon>();

    /// <summary>Health of the collector, as of the last reload.</summary>
    public SyncData? Sync { get; private set; }

    public (string? Date, Totals Totals) Latest { get; private set; }

    /// <summary>Hours since the shown phone's last successful upload, as of the last reload.</summary>
    public double? PhoneHoursSinceSuccess { get; private set; }

    private DateTime _readAt;

    /// <summary>When the shown device last synced (UTC): a moment, so what is said of it can grow old between reloads.</summary>
    public DateTime? SyncedAt => (Phone is null ? Sync?.HoursSinceSuccess : PhoneHoursSinceSuccess) is { } hours ? _readAt.AddHours(-hours) : null;

    /// <summary>Bumped whenever something a page shows may have changed.</summary>
    public int Version { get; private set; }

    public bool HasData => Queries is { DatabaseExists: true };

    /// <summary>Raised on the UI thread after a reload.</summary>
    public event Action? Changed;

    public void OnUi(Action action) => _ui.TryEnqueue(() => action());

    private string _databasePath = "";

    /// <summary>
    /// The database to read. With settings.json unreadable, the default path:
    /// pages then say there is no data, where a crash would say nothing. Every
    /// write asks <see cref="LiveFolder.Open"/>, which refuses to guess.
    /// </summary>
    internal static string ReadablePath(string dataDir)
    {
        try { return AppPaths.DatabasePath(dataDir); }
        catch (IOException) { return Path.Combine(AppPaths.DefaultLiveDir(dataDir), "data-usage.db"); }
    }

    /// <summary>(Re)reads where the data folder is, and watches its database.</summary>
    public void Open()
    {
        DataDir = AppPaths.DataDir;
        _watcher?.Dispose();
        _watcher = null;
        if (DataDir is null)
        {
            Queries = null;
            return;
        }
        Device = DeviceSettings.Load(DataDir);
        _databasePath = ReadablePath(DataDir);
        Queries = new UsageQueries(_databasePath, Device.Split);
        Phones = PhoneQueries.Devices(_databasePath);
        if (Phone is { } shown) Phone = Phones.FirstOrDefault(p => p.Id == shown.Id);
        SetDeviceQueries();

        var live = Path.GetDirectoryName(_databasePath)!;
        try
        {
            LiveFolder.Ensure(DataDir);
            _watcher = new FileSystemWatcher(live, "data-usage.db*") { EnableRaisingEvents = true, NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName };
            // Not the -shm file: every reader of a WAL database writes it, this
            // process's own reload included, so each reload scheduled the
            // next - one every three seconds for as long as the window was up.
            _watcher.Changed += (_, e) => { if (!TrayProcess.IsSharedMemory(e)) Touch(); };
            _watcher.Created += (_, e) => { if (!TrayProcess.IsSharedMemory(e)) Touch(); };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Unwatchable: the Refresh command still works.
        }
    }

    public void SaveDevice(DeviceSettings device)
    {
        if (DataDir is null) return;
        device.Save(DataDir);
        Open();
        _ = ReloadAsync();
    }

    /// <summary>A write burst is many events; one reload a few seconds after the last.</summary>
    private void Touch()
    {
        if (!_settings.AutoRefresh) return;
        _ui.TryEnqueue(() =>
        {
            if (_debounce is null)
            {
                _debounce = _ui.CreateTimer();
                _debounce.Interval = TimeSpan.FromSeconds(3);
                _debounce.IsRepeating = false;
                _debounce.Tick += (_, _) => _ = ReloadAsync(onlyIfChanged: true);
            }
            _debounce.Stop();
            _debounce.Start();
        });
    }

    // UI thread only.
    private bool _reloading, _again, _againAlways;

    /// <summary>
    /// Re-reads the shared data. With <paramref name="onlyIfChanged"/>, a write
    /// that changed nothing a page shows (a WAL checkpoint, a network sample)
    /// does not rebuild the page.
    /// </summary>
    /// <remarks>
    /// Asked for while one is running, it runs again after it, never not at all:
    /// the one running may have read before the rename, or for the device just
    /// left, whose colours and logos a phone's pages then kept (0.11.2).
    /// </remarks>
    public async Task ReloadAsync(bool onlyIfChanged = false)
    {
        if (_reloading)
        {
            _again = true;
            _againAlways |= !onlyIfChanged;
            return;
        }
        _reloading = true;
        try
        {
            do
            {
                _again = _againAlways = false;
                await ReadAsync(onlyIfChanged);
                onlyIfChanged = !_againAlways;
            }
            while (_again);
        }
        finally
        {
            _reloading = false;
        }
    }

    private async Task ReadAsync(bool onlyIfChanged)
    {
        try
        {
            var pc = Queries;
            var queries = Current;
            if (pc is null || queries is null || !queries.DatabaseExists)
            {
                Version++;
                Changed?.Invoke();
                return;
            }
            var logos = Logos.Folder;
            var result = await Task.Run(() =>
            {
                // First, so a write that changed nothing shown (a network
                // sample every 15 minutes) costs these counts and no more.
                var signature = Signature(queries.DatabasePath);
                if (onlyIfChanged && signature == _signature) return default;
                var names = queries.AppNamesByKey();
                return (Signature: signature,
                    Colors: queries.ColorMap(),
                    Overrides: queries.ColorOverrideMap(),
                    Icons: AppIcons.Map(logos, names.Values.Select(v => (v.Name, v.Base))),
                    Sync: pc.Sync(10),
                    Latest: pc.Latest(),
                    Phones: PhoneQueries.Devices(pc.DatabasePath),
                    PhoneHours: (queries as PhoneQueries)?.HoursSinceSuccess());
            });
            // Another device was chosen meanwhile: this is the last one's data,
            // and choosing it has asked for its own read.
            if (result.Signature is null || !ReferenceEquals(queries, Current)) return;
            _signature = result.Signature;
            Colors = result.Colors;
            ColorOverrides = result.Overrides;
            Icons = result.Icons;
            Sync = result.Sync;
            _readAt = DateTime.UtcNow;
            Latest = result.Latest;
            PhoneHoursSinceSuccess = result.PhoneHours;
            // A phone's first upload adds it to the sidebar without a restart.
            Phones = result.Phones;
            CheckHealth();
            Version++;
            Changed?.Invoke();
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or IOException)
        {
            // Mid-write, or the drive is gone: the next change tries again.
        }
    }

    /// <summary>What changes when anything a page shows changes.</summary>
    private static string Signature(string db)
    {
        using var conn = UsageDb.OpenRead(db);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT (SELECT COUNT(*) FROM usage_records) || '|' ||
                   (SELECT COALESCE(MAX(id), 0) || ':' || COALESCE(MAX(finished_at), '') FROM sync_log) || '|' ||
                   (SELECT COALESCE(SUM(votes), 0) FROM network_names) || '|' ||
                   (SELECT COUNT(*) || ':' || COALESCE(MAX(updated_at), '') FROM app_renames)
            """;
        var signature = cmd.ExecuteScalar() as string ?? "";
        // Apart, because a database no new-version write path has touched yet
        // has no app_colors, app_hidden or app_merges table, and the query
        // above must not fail for it.
        foreach (var sql in new[]
                 {
                     "SELECT COUNT(*) || ':' || COALESCE(MAX(updated_at), '') FROM app_colors",
                     "SELECT COUNT(*) || ':' || COALESCE(MAX(hidden_at), '') FROM app_hidden",
                     "SELECT COUNT(*) || ':' || COALESCE(MAX(updated_at), '') FROM app_merges",
                     "SELECT CAST(COUNT(*) AS TEXT) FROM exe_spellings",
                     // A phone upload drained from the inbox changes these and nothing above.
                     "SELECT COUNT(*) || ':' || COALESCE(MAX(id), 0) FROM android_sync_log",
                 })
        {
            try
            {
                cmd.CommandText = sql;
                signature += "|" + (cmd.ExecuteScalar() as string ?? "");
            }
            catch (Microsoft.Data.Sqlite.SqliteException)
            {
            }
        }
        return signature;
    }

    /// <summary>The Sync button: a collection now, whatever the schedule says.</summary>
    public async Task<int> CollectNowAsync(Action<string> progress)
    {
        var code = await Task.Run(() => Collector.Run(new CollectOptions
        {
            Force = true,
            Log = (_, message) => _ui.TryEnqueue(() => progress(message)),
        }));
        // The ESE engine and the 33k rows it read are garbage now.
        GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        await ReloadAsync();
        return code;
    }

    // The problem notifications (a failed run, a stall) are the tray
    // process's: see TrayProcess.CheckHealth.

    public void Dispose()
    {
        _health.Stop();
        _watcher?.Dispose();
        Logos.Dispose();
    }
}
