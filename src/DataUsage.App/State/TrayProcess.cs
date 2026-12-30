using System.Diagnostics;
using System.Runtime.InteropServices;
using DataUsage.Core;
using DataUsage.Core.Data;
using DataUsage.Core.Query;
using DataUsage.Core.View;
using Microsoft.UI.Dispatching;

namespace DataUsage.App.State;

/// <summary>
/// The tray process: the icon, its menu and tooltip, the problem
/// notifications, and the window's launcher. It is what stays when the window
/// closes, so it never loads WinUI.
/// </summary>
/// <remarks>
/// <para><b>Why two processes:</b> WinUI cannot be unloaded once loaded, so a
/// window that only hid to the tray kept it. The window is now its own
/// process (<c>--dashboard</c>), gone when it closes. Don't add a WinUI type
/// (anything under <c>Microsoft.UI.Xaml</c>) to what this class touches. The
/// pattern is AI Usage Native's, by way of Screen Time Native.</para>
/// <para><b>It reads the database for itself</b>: two small queries (the
/// newest day, the last runs) when a run lands and every ten minutes, whether
/// or not a window is open. So the tooltip and the notifications need nothing
/// from the dashboard, and <b>health is checked here only</b>: one process
/// decides that a failure has been notified.</para>
/// </remarks>
public sealed class TrayProcess : IDisposable
{
    private readonly DispatcherQueue _ui;
    private readonly TrayHost _tray;
    private readonly DispatcherQueueTimer _health;
    private readonly CancellationTokenSource _stopping = new();
    private readonly Windows.UI.ViewManagement.UISettings _systemColors = new();
    private UiSettings _settings;
    private Process? _dashboard;
    private Process? _collector;
    private string? _dataDir;
    private UsageQueries? _queries;
    private FileSystemWatcher? _watcher;
    private DispatcherQueueTimer? _debounce;
    private int _reading;

    /// <param name="openDashboard">False when started at login (<c>--tray</c>): the icon only.</param>
    public TrayProcess(DispatcherQueue ui, bool openDashboard)
    {
        _ui = ui;
        UiSettings.IsTray = true;
        _settings = UiSettings.Load();

        // Before the icon exists: its menu window takes the theme as it is made.
        ApplyMenuTheme();
        // "System" follows Windows while the app runs, not only at launch.
        _systemColors.ColorValuesChanged += (_, _) => ui.TryEnqueue(ApplyMenuTheme);

        // Onyx's standard menu: its order and wording are not the app's to choose.
        _tray = new TrayHost("DataUsageNative.Tray", new TrayMenuSpec(
            AppName: "Data Usage",
            Open: OpenDashboard,
            Exit: () => Exit(closeDashboard: true),
            StartsAtLogin: () => StartupRegistration.IsEnabled,
            ToggleStartAtLogin: () =>
            {
                try { StartupRegistration.Set(!StartupRegistration.IsEnabled); }
                catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException) { }
            })
        {
            MainAction = ("Sync now", SyncNow),
            Toggles =
            [
                TrayItem.Check("Refresh when new data lands", () => Toggle(s => s.AutoRefresh = !s.AutoRefresh), () => _settings.AutoRefresh),
                TrayItem.Check("Notify when collection fails", () => Toggle(s => s.NotifyProblems = !s.NotifyProblems), () => _settings.NotifyProblems),
            ],
        }, action => ui.TryEnqueue(() => action()));

        // A stall can begin with no write at all, so health is also checked on a clock.
        _health = ui.CreateTimer();
        _health.Interval = TimeSpan.FromMinutes(10);
        _health.Tick += (_, _) => Read();
        _health.Start();

        TrayLink.Serve(parts => ui.TryEnqueue(() => Handle(parts)), _stopping.Token);
        if (openDashboard) OpenDashboard();
        Read();
    }

    private void ApplyMenuTheme() => MenuTheme.Apply(MenuTheme.IsLight(_settings.Theme, _systemColors));

    /* ---------------------------------------------------------- Dashboard */

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    /// <summary>
    /// Opens the window: a new dashboard process, which hands itself to one
    /// already open. Windows gives the foreground to the process the user
    /// last acted on, which is this one (a click on the icon), so the right
    /// is passed on, or the window would open behind whatever is in front.
    /// </summary>
    public void OpenDashboard()
    {
        if (_dashboard is { HasExited: false } open) AllowSetForegroundWindow(open.Id);
        if (Start("--dashboard") is { } started)
        {
            AllowSetForegroundWindow(started.Id);
            started.Dispose();
        }
    }

    /// <summary>
    /// Passes a request to the open dashboard: the flag makes the new process
    /// a messenger, which never becomes a window (see <see cref="Program"/>).
    /// </summary>
    private void Tell(string flag) => Start("--dashboard " + flag)?.Dispose();

    private static Process? Start(string arguments)
    {
        try
        {
            return Process.Start(new ProcessStartInfo(Environment.ProcessPath!, arguments) { UseShellExecute = false });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }

    private void Handle(string[] parts)
    {
        switch (parts[0])
        {
            case "hello" when parts.Length > 1 && int.TryParse(parts[1], out var pid):
                Adopt(pid);
                break;
            case "settings":
                ReloadSettings();
                Read();
                break;
            case "exit":
                Exit(closeDashboard: false);
                break;
        }
    }

    /// <summary>A dashboard said hello: watch it end, however it was started.</summary>
    private void Adopt(int pid)
    {
        if (_dashboard is { } current && !current.HasExited && current.Id == pid) return;
        try
        {
            var process = Process.GetProcessById(pid);
            process.EnableRaisingEvents = true;
            process.Exited += (_, _) => _ui.TryEnqueue(() => DashboardClosed(process));
            _dashboard = process;
            if (process.HasExited) DashboardClosed(process);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Gone before it could be watched: nothing is open.
        }
    }

    private void DashboardClosed(Process process)
    {
        if (!ReferenceEquals(_dashboard, process)) return;
        _dashboard = null;
        process.Dispose();
        ReloadSettings();
        if (!_settings.CloseToTray)
        {
            Exit(closeDashboard: false);
            return;
        }
        if (!_settings.TrayNoteShown)
        {
            _settings.TrayNoteShown = true;
            _settings.Save();
            _tray.Notify("Data Usage is still running", "It keeps its numbers up to date from the notification area. Right-click the icon to exit. Collection runs on its own schedule either way.");
        }
        Read();
    }

    /* ----------------------------------------------------------- Settings */

    /// <summary>The file is the window's as much as this process's: read it again before trusting or changing it.</summary>
    private void ReloadSettings()
    {
        _settings = UiSettings.Load(_settings);
        _tray.SyncChecks();
        ApplyMenuTheme();
    }

    private UiSettings Toggle(Action<UiSettings> change)
    {
        _settings = UiSettings.Load(_settings);
        change(_settings);
        _settings.Save();
        if (_dashboard is not null) Tell("--reload-settings");
        return _settings;
    }

    /* ------------------------------------------------------------ Reading */

    /// <summary>(Re)reads where the data folder is, and watches its database: it can be chosen or moved while this runs.</summary>
    private void Open()
    {
        var dir = AppPaths.DataDir;
        if (dir == _dataDir && (_watcher is not null || dir is null)) return;
        _dataDir = dir;
        _watcher?.Dispose();
        _watcher = null;
        _queries = null;
        if (dir is null) return;
        var database = AppPaths.DatabasePath(dir);
        _queries = new UsageQueries(database, DeviceSettings.Load(dir).Split);
        var live = Path.GetDirectoryName(database)!;
        try
        {
            LiveFolder.Ensure(dir);
            _watcher = new FileSystemWatcher(live, "data-usage.db*") { EnableRaisingEvents = true, NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName };
            // Not the -shm file: every reader of a WAL database writes it, this
            // process's own read included, so each read would schedule the
            // next, one every three seconds, all day (found in Screen Time
            // Native 2026-11-11, which took this watcher from here).
            _watcher.Changed += (_, e) => { if (!IsSharedMemory(e)) Touch(); };
            _watcher.Created += (_, e) => { if (!IsSharedMemory(e)) Touch(); };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Unwatchable: the ten-minute clock still reads it.
        }
    }

    internal static bool IsSharedMemory(FileSystemEventArgs e) => e.Name?.EndsWith("-shm", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>A write burst is many events; one read a few seconds after the last.</summary>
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
                _debounce.Tick += (_, _) => Read();
            }
            _debounce.Stop();
            _debounce.Start();
        });
    }

    /// <summary>
    /// The tooltip's one line of live status under the app's name: the
    /// latest day's traffic, or that collection is failing.
    /// </summary>
    internal static string StatusLine((string? Date, Totals Totals) latest, long failedRuns)
    {
        if (failedRuns > 0) return $"Last {failedRuns} {(failedRuns == 1 ? "collection" : "collections")} failed";
        if (latest is not { Date: { } date, Totals: var t }) return "";
        var today = DateOnly.FromDateTime(DateTime.Now).ToString("yyyy-MM-dd");
        var label = date == today ? "Today" : Format.DayShort(date);
        return $"{label} {Format.Bytes(t.Total)} · ↓ {Format.Bytes(t.Received)} ↑ {Format.Bytes(t.Sent)}";
    }

    /// <summary>The tooltip's figures and the health of collection, off the UI thread.</summary>
    private async void Read()
    {
        if (Interlocked.Exchange(ref _reading, 1) == 1) return;
        try
        {
            Open();
            var queries = _queries;
            var (sync, latest) = await Task.Run(() =>
            {
                if (queries is null || !queries.DatabaseExists) return ((RunHealth?)null, ((string?)null, Totals.Empty));
                return (queries.Runs(), queries.Latest());
            });
            _tray.ShowStatus(StatusLine(latest, sync?.ConsecutiveFailures ?? 0));
            // Afresh: CheckHealth may save, and must not write back a zoom or
            // theme the window has changed since.
            _settings = UiSettings.Load(_settings);
            CheckHealth(sync);
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or IOException)
        {
            // Mid-write, or the drive is gone: the next change tries again.
        }
        finally
        {
            Interlocked.Exchange(ref _reading, 0);
        }
    }

    /// <summary>
    /// One notification per failed run, and one per stall. A little over
    /// the schedule is a laptop that slept - the task catches up on
    /// waking - so a stall is called once two reads are missed.
    /// </summary>
    private void CheckHealth(RunHealth? sync)
    {
        if (!_settings.NotifyProblems || sync is null) return;
        var newest = sync.Newest;
        if (newest is { Status: "failed" } && newest.Id > _settings.NotifiedFailureId)
        {
            _settings.NotifiedFailureId = newest.Id;
            _settings.Save();
            _tray.Notify("Data Usage collection failed", Trim(newest.Error ?? "The collector reported a failure. Open Sync Status for details."), warning: true);
            return;
        }
        if (AppPaths.DataDir is { } dir && sync.HoursSinceSuccess > DeviceSettings.Load(dir).Schedule.StalledHours && sync.LastSuccess?.StartedAt is { } since && since != _settings.NotifiedStallSince)
        {
            _settings.NotifiedStallSince = since;
            _settings.Save();
            _tray.Notify("Data Usage has stopped collecting", $"No successful collection in {Math.Round(sync.HoursSinceSuccess.Value)} hours. Open Sync Status to check the scheduled task.", warning: true);
        }
    }

    private static string Trim(string s) => s.Length > 200 ? s[..197] + "..." : s;

    /// <summary>
    /// The menu's Sync now: a collection straight away, as a process of its
    /// own (<c>--collect --force</c>, what the scheduled task runs), because
    /// a collection loads the ESE engine and reads tens of thousands of rows,
    /// which this process should never hold. An open window sees the database
    /// change; a failure is a failed run, which <see cref="CheckHealth"/>
    /// reports.
    /// </summary>
    private void SyncNow()
    {
        if (AppPaths.DataDir is null || _collector is { HasExited: false }) return;
        _collector?.Dispose();
        _collector = Start("--collect --force");
        if (_collector is not { } collector) return;
        collector.EnableRaisingEvents = true;
        collector.Exited += (_, _) => _ui.TryEnqueue(Read);
    }

    /* --------------------------------------------------------------- Exit */

    private void Exit(bool closeDashboard)
    {
        if (closeDashboard && _dashboard is not null) Tell("--exit");
        Dispose();
        Environment.Exit(0);
    }

    public void Dispose()
    {
        _stopping.Cancel();
        _health.Stop();
        _watcher?.Dispose();
        _tray.Dispose();
    }
}
