using DataUsage.App.State;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using DataUsage.Core.View;

namespace DataUsage.App;

/// <summary>
/// The dashboard process: the window and its state. The tray icon and the
/// problem notifications are another process (<see cref="TrayProcess"/>),
/// told what it needs over <see cref="TrayLink"/>.
/// </summary>
public partial class App : Application
{
    private readonly SingleInstance _single;
    private MainWindow? _window;
    private AppState? _state;
    private DispatcherQueueTimer? _clock;
    private UiSettings _settings = new();
    private string? _dataDir;
    private bool _quitting;

    public App(SingleInstance single)
    {
        _single = single;
        InitializeComponent();
    }

    /// <summary>
    /// A second <c>--dashboard</c> launch was handed over: one of the
    /// tray's requests (<see cref="Program.Requests"/>), or else someone
    /// asking for the window.
    /// </summary>
    private void Requested(string arguments)
    {
        var args = arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        bool Asked(string flag) => args.Contains(flag, StringComparer.OrdinalIgnoreCase);

        if (Asked("--exit")) Quit();
        else if (Asked("--reload-settings"))
        {
            // The two settings the tray's menu changes; the rest are this window's own.
            var onDisk = UiSettings.Load(_settings);
            _settings.AutoRefresh = onDisk.AutoRefresh;
            _settings.NotifyProblems = onDisk.NotifyProblems;
        }
        else
        {
            // A tray started after this window does not know it yet.
            Hello();
            _window!.ShowAndActivate();
        }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var ui = DispatcherQueue.GetForCurrentThread();
        _settings = UiSettings.Load();
        _state = new AppState(ui, _settings);
        _window = new MainWindow(_state, _settings, QuitAll);
        _window.SettingsChanged += () => TrayLink.Send("settings");
        // The window is the process: closing it gives WinUI's memory back.
        // Whether the tray icon stays is the tray's business ("Keep running
        // in the tray when closed").
        _window.Closed += (_, _) => Quit();

        // The tray watches the database of the data folder it knows: tell it
        // when the setup screen chooses one.
        _dataDir = _state.DataDir;
        _state.Changed += () =>
        {
            if (_state.DataDir == _dataDir) return;
            _dataDir = _state.DataDir;
            TrayLink.Send("settings");
        };

        // What the page says about time passing ("collected 2 h ago", a stall)
        // changes with no write at all, so it is also re-read on a clock.
        _clock = ui.CreateTimer();
        _clock.Interval = TimeSpan.FromMinutes(10);
        _clock.Tick += (_, _) => _ = _state.ReloadAsync();
        _clock.Start();

        Hello();
        _window.OpenMaximized();
        _ = FirstLoadAsync(_state, _window);
        // Last: a launch handed over needs the window to show.
        _single.Serve(action => ui.TryEnqueue(() => action()), Requested, action => ui.TryEnqueue(DispatcherQueuePriority.Low, () => action()));
    }

    /// <summary>
    /// The first read draws the page, through Changed. When it could not (the
    /// drive is gone, a write in the way), the page is asked for anyway, so it
    /// says why instead of showing its skeleton for good.
    /// </summary>
    private static async Task FirstLoadAsync(AppState state, MainWindow window)
    {
        await state.ReloadAsync();
        if (state.Version == 0) window.BuildPage();
    }

    /// <summary>Tells the tray this window exists. No tray: a window on its own.</summary>
    private static void Hello() => TrayLink.Send("hello", Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>Exit, chosen in the window: the tray goes too.</summary>
    private void QuitAll()
    {
        TrayLink.Send("exit");
        Quit();
    }

    private void Quit()
    {
        // Exit() closes the window, whose Closed comes back here.
        if (_quitting) return;
        _quitting = true;
        _clock?.Stop();
        _state?.Dispose();
        Exit();
        Environment.Exit(0);
    }
}
