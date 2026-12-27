using System.Runtime.InteropServices;
using DataUsage.App.Controls;
using DataUsage.App.Imaging;
using DataUsage.App.State;
using DataUsage.App.Theme;
using DataUsage.App.Views;
using DataUsage.Core;
using DataUsage.Core.Query;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

namespace DataUsage.App;

/// <summary>
/// The shell: title bar, the device sidebar, the top bar, and the page area.
/// The sidebar is the web dashboard's: one row per device, this PC and every
/// phone that reports to it, each in its own accent. It appears once a phone
/// has reported; a PC on its own has nothing to choose between.
/// </summary>
/// <remarks>
/// The top bar is the web's: page tabs on the left; Sync now and the settings
/// menu on the right. The range chips that sat between them went in 0.3.0:
/// every page covers all history, and the daily charts carry a range menu of
/// their own.
/// </remarks>
public sealed partial class MainWindow : Window
{
    private readonly AppState _state;
    private readonly UiSettings _settings;
    private readonly Action _exit;
    private readonly PageContext _ctx;

    private readonly Dictionary<PageKind, Button> _tabs = [];
    private readonly Button _sync;
    private readonly TextBlock _syncText = Ui.Text("Sync now", TextStyle.Small, 500, OnyxTheme.TextDimBrush, selectable: false);
    private readonly RotateTransform _syncTurn = new() { CenterX = 12, CenterY = 12 };
    private readonly Microsoft.UI.Xaml.Shapes.Path _syncIcon;
    private Microsoft.UI.Xaml.Media.Animation.Storyboard? _syncSpin;
    private readonly ScrollViewer _scroller = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly ContentControl _pageHost = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, IsTabStop = false };
    private Grid _frame = null!;
    private Border _topBar = null!;
    private Border _sidebar = null!;
    private Button _sidebarBurger = null!;
    private readonly StackPanel _devices = new() { Spacing = 8 };

    private Route _route = new(PageKind.Overview);
    private IPage? _page;
    private int _buildToken;
    private bool _syncing;
    private Action? _themeShown;
    // Takes the keyboard from a search box on a click elsewhere (AddKeys).
    private readonly Border _focusSink = new() { Width = 0, Height = 0, IsTabStop = false };

    public MainWindow(AppState state, UiSettings settings, Action exit)
    {
        InitializeComponent();
        _state = state;
        _settings = settings;
        _exit = exit;
        _ctx = new PageContext { State = state, Navigate = Navigate, Redraw = () => Rebuild(keepScroll: true), Window = this };
        _syncIcon = new Microsoft.UI.Xaml.Shapes.Path
        {
            Data = SyncArrows(),
            Width = 24,
            Height = 24,
            Stroke = OnyxTheme.TextDimBrush,
            StrokeThickness = 2.2,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            RenderTransform = _syncTurn,
        };
        _sync = BuildSyncButton();

        Zoom.Set(settings.Zoom);
        Zoom.Changed += OnZoomChanged;
        // Before anything is built, so the first frame is already the right theme.
        AppTheme.Apply(ResolveTheme(settings.Theme), phone: false);
        _systemColors.ColorValuesChanged += (_, _) => DispatcherQueue.TryEnqueue(() =>
        {
            if (_settings.Theme == "system") AppTheme.Apply(ResolveTheme("system"), AppTheme.IsPhone);
        });
        OnyxTheme.Changed += OnThemeChanged;
        ConfigureWindow();
        BuildShell();
        Root.RequestedTheme = OnyxTheme.IsLight ? ElementTheme.Light : ElementTheme.Dark;
        MenuTheme.Apply(OnyxTheme.IsLight);

        state.HealthChanged += UpdateSidebar;
        state.Changed += () =>
        {
            UpdateChrome();
            Rebuild(keepScroll: true);
        };
        UpdateChrome();
    }

    /* ------------------------------------------------------------- Window */

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    /* -------------------------------------------------------------- Theme */

    private readonly Windows.UI.ViewManagement.UISettings _systemColors = new();

    /// <summary>Whether a theme choice means light, reading Windows' app mode for "system".</summary>
    private bool ResolveTheme(string choice) => MenuTheme.IsLight(choice, _systemColors);

    private void SetTheme(string choice)
    {
        _settings.Theme = choice;
        _settings.Save();
        AppTheme.Apply(ResolveTheme(choice), AppTheme.IsPhone);
        // The tray's menu is the tray process's: it re-reads the choice.
        SettingsChanged?.Invoke();
    }

    /// <summary>
    /// The shared brushes have already been retinted (OnyxTheme.Apply); what is
    /// left is what baked a colour in when it was built - the caption buttons,
    /// the controls' own theme, the page's charts - so the page is rebuilt.
    /// </summary>
    private void OnThemeChanged()
    {
        Root.RequestedTheme = OnyxTheme.IsLight ? ElementTheme.Light : ElementTheme.Dark;
        MenuTheme.Apply(OnyxTheme.IsLight);
        PaintCaptionButtons();
        _themeShown?.Invoke();
        UpdateChrome();
        // A device switch rebuilds the page itself, once its data is read.
        if (!_switchingDevice) Rebuild(keepScroll: true);
    }

    private bool _switchingDevice;

    private void PaintCaptionButtons()
    {
        var bar = AppWindow.TitleBar;
        bar.ButtonBackgroundColor = Colors.Transparent;
        bar.ButtonInactiveBackgroundColor = Colors.Transparent;
        bar.ButtonForegroundColor = OnyxTheme.TextDimBrush.Color;
        bar.ButtonInactiveForegroundColor = OnyxTheme.TextFaintBrush.Color;
        bar.ButtonHoverBackgroundColor = Ui.HoverOn(OnyxTheme.TopbarBrush.Color);
        bar.ButtonHoverForegroundColor = OnyxTheme.TextBrush.Color;
        bar.ButtonPressedBackgroundColor = OnyxTheme.BorderStrongBrush.Color;
        bar.ButtonPressedForegroundColor = OnyxTheme.TextBrush.Color;
    }

    private void ConfigureWindow()
    {
        ExtendsContentIntoTitleBar = true;
        PaintCaptionButtons();
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico"));
        AppWindow.Title = "Data Usage";

        // A restored size for when the user un-maximises: 1440 x 960 at the
        // display's scale, never larger than its work area.
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var scale = GetDpiForWindow(hwnd) / 96.0;
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var width = Math.Min((int)(1440 * scale), area.Width - 40);
        var height = Math.Min((int)(960 * scale), area.Height - 40);
        AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = (int)(760 * scale);
            presenter.PreferredMinimumHeight = (int)(520 * scale);
        }
    }

    /// <summary>Raised when a setting the tray process also goes by was changed here.</summary>
    public event Action? SettingsChanged;

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    /// <summary>
    /// Brings the window forward: asked for again while already open (the
    /// tray icon, a second launch). Activate alone leaves it behind whatever
    /// is in front when the request came from another process.
    /// </summary>
    public void ShowAndActivate()
    {
        AppWindow.Show();
        Maximize();
        Activate();
        SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(this));
    }

    /// <summary>The window always opens maximised - at launch and when asked for again.</summary>
    public void OpenMaximized()
    {
        Maximize();
        Activate();
        if (_state.DataDir is null || !_state.HasData)
        {
            BuildPage();
            return;
        }
        // The page itself waits for the shared data (colours, logos), whose
        // Changed builds it: building it here too read all of history twice.
        _pageHost.Content = SkeletonFor(_route);
        _skeletonUp = true;
    }

    /// <summary>Loads and draws the current page.</summary>
    public void BuildPage() => Rebuild(keepScroll: false);

    /// <summary>The skeleton of the page about to be built is already showing.</summary>
    private bool _skeletonUp;

    private void Maximize()
    {
        if (AppWindow.Presenter is OverlappedPresenter presenter && presenter.State != OverlappedPresenterState.Maximized) presenter.Maximize();
    }

    /* -------------------------------------------------------------- Shell */

    private ZoomBox _zoomBox = null!;

    private void BuildShell()
    {
        Root.Background = OnyxTheme.CanvasBrush;
        Root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });
        Root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // Title bar: draggable, the app's mark and name, room for the caption buttons.
        var titleBar = new Grid { Background = OnyxTheme.TopbarBrush, Padding = new Thickness(16, 0, 150, 0) };
        var title = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        var icon = new Image { Width = 16, Height = 16 };
        title.Children.Add(icon);
        title.Children.Add(Ui.Text("Data Usage", TextStyle.Caption, 500, OnyxTheme.TextFaintBrush, selectable: false));
        titleBar.Children.Add(title);
        Root.Children.Add(titleBar);
        SetTitleBar(titleBar);
        titleBar.Loaded += async (_, _) => icon.Source = await ImageLoader.LoadAsync(Path.Combine(AppContext.BaseDirectory, "Assets", "app-icon.svg"), 16, titleBar.XamlRoot?.RasterizationScale ?? 1);

        var shell = new Grid();
        shell.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        shell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _sidebar = BuildSidebar();
        shell.Children.Add(_sidebar);
        var main = new Grid();
        main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(main, 1);
        shell.Children.Add(main);
        // The shell's own width, so page zoom counts as a narrower window.
        shell.SizeChanged += (_, e) =>
        {
            var narrow = e.NewSize.Width < SidebarNeeds;
            if (narrow == _narrow) return;
            _narrow = narrow;
            _openWhileNarrow = false;
            UpdateSidebar();
        };
        // Everything below the title bar zooms, as a browser zooms the page and
        // not its own chrome. See Controls/ZoomBox.
        _zoomBox = new ZoomBox(shell) { Zoom = Zoom.Level };
        Grid.SetRow(_zoomBox, 1);
        Root.Children.Add(_zoomBox);
        Root.Children.Add(ZoomIndicator());

        _topBar = BuildTopBar();
        main.Children.Add(_topBar);

        // Onyx content-max, gutters included (rulebook: ui, "Layout" 1).
        var column = new StackPanel { MaxWidth = OnyxMetrics.ContentMax, Padding = new Thickness(OnyxMetrics.GutterPage, 48, OnyxMetrics.GutterPage, 40) };
        column.Children.Add(_pageHost);
        column.Children.Add(Footer());
        // The frame is pinned to the viewport's width and the column centres in
        // it: a ScrollViewer centres a MaxWidth column by its DESIRED width, so a
        // narrow page slid sideways away from the top bar.
        _frame = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
        _frame.Children.Add(column);
        _scroller.SizeChanged += (_, e) => _frame.Width = e.NewSize.Width;
        _scroller.Content = _frame;
        // Behind the page, a surface for the light theme's card shadows to fall
        // on (see Ui.ShadowReceiver): the page's own ancestors cannot receive.
        var shadowReceiver = new Grid { Background = OnyxTheme.CanvasBrush };
        Grid.SetRow(shadowReceiver, 1);
        main.Children.Add(shadowReceiver);
        Ui.ShadowReceiver = shadowReceiver;
        Grid.SetRow(_scroller, 1);
        main.Children.Add(_scroller);

        AddKeys();
    }

    /// <summary>A device by its shortcut: nothing happens when it is the one already open.</summary>
    private void OpenDevice(string? phoneId)
    {
        if (phoneId != _state.Phone?.Id) _ = ShowDeviceAsync(phoneId);
    }

    /// <summary>By App with the keyboard in its search box, from whichever page is open.</summary>
    private void SearchApps()
    {
        if (_page?.FocusSearch() == true) return;
        _searchOnBuild = true;
        Navigate(new Route(PageKind.Apps));
    }

    private bool _searchOnBuild;

    private void AddKeys()
    {
        // F5 re-reads the database, as a browser reloads.
        var f5 = new KeyboardAccelerator { Key = Windows.System.VirtualKey.F5 };
        f5.Invoked += (sender, e) =>
        {
            e.Handled = true;
            _ = _state.ReloadAsync();
        };
        Root.KeyboardAccelerators.Add(f5);

        // Backspace follows the page's "←" link, as a browser's once did. A
        // KeyDown handler rather than an accelerator, and never while a text
        // field has focus, so editing a name still deletes.
        Root.KeyDown += (_, e) =>
        {
            if (e.Key != Windows.System.VirtualKey.Back || _page?.Back is not { } back) return;
            if (FocusManager.GetFocusedElement(Root.XamlRoot) is TextBox or PasswordBox or RichEditBox or NumberBox or AutoSuggestBox) return;
            e.Handled = true;
            Navigate(back);
        };
        // Alt+Left too, Windows' own back key (rulebook: ui, "Keyboard"). An
        // accelerator: Alt combinations arrive as system keys, not KeyDown.
        var altLeft = new KeyboardAccelerator { Key = Windows.System.VirtualKey.Left, Modifiers = Windows.System.VirtualKeyModifiers.Menu };
        altLeft.Invoked += (_, e) =>
        {
            if (_page?.Back is not { } back) return;
            e.Handled = true;
            Navigate(back);
        };
        Root.KeyboardAccelerators.Add(altLeft);

        // Alt+1 to Alt+9: the sidebar's devices, top to bottom - this PC, then
        // the phones. Read when pressed: a first upload can add a phone.
        for (var i = 0; i < 9; i++)
        {
            var at = i;
            var key = new KeyboardAccelerator { Key = Windows.System.VirtualKey.Number1 + i, Modifiers = Windows.System.VirtualKeyModifiers.Menu };
            key.Invoked += (sender, e) =>
            {
                var phones = _state.Phones;
                if (phones.Count == 0 || at > phones.Count) return;
                e.Handled = true;
                OpenDevice(at == 0 ? null : phones[at - 1].Id);
            };
            Root.KeyboardAccelerators.Add(key);
        }

        // A search box lets go on a click outside it (rulebook: ui, "Controls"),
        // so "/" and Backspace work again. A click on a control moves focus
        // there by itself; this covers text, cards and empty page.
        Root.Children.Add(_focusSink);
        _focusSink.LostFocus += (_, _) => _focusSink.IsTabStop = false;
        Root.AddHandler(UIElement.PointerPressedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, e) =>
        {
            if (_page?.Search is not { } search || !ReferenceEquals(FocusManager.GetFocusedElement(Root.XamlRoot), search)) return;
            for (var d = e.OriginalSource as DependencyObject; d is not null; d = VisualTreeHelper.GetParent(d))
                if (ReferenceEquals(d, search)) return;
            _focusSink.IsTabStop = true;
            _focusSink.Focus(FocusState.Pointer);
        }), handledEventsToo: true);

        // "/" and Ctrl+F go to the page's search box, where it has one (By App).
        // "/" by the character, not the key, so it works on any layout, and
        // never while a field has focus; Ctrl+F carries a modifier, so it does.
        Root.CharacterReceived += (_, e) =>
        {
            if (e.Character != '/' || _page is null) return;
            if (FocusManager.GetFocusedElement(Root.XamlRoot) is TextBox or PasswordBox or RichEditBox or NumberBox or AutoSuggestBox) return;
            if (_page.FocusSearch()) e.Handled = true;
        };
        var find = new KeyboardAccelerator { Key = Windows.System.VirtualKey.F, Modifiers = Windows.System.VirtualKeyModifiers.Control };
        find.Invoked += (_, e) =>
        {
            if (_page?.FocusSearch() == true) e.Handled = true;
        };
        Root.KeyboardAccelerators.Add(find);

        // Page zoom, with a browser's keys: Ctrl with =/+ (and Shift, which "+"
        // needs on most layouts), the numpad's + and -, and 0 to reset.
        const Windows.System.VirtualKey Plus = (Windows.System.VirtualKey)0xBB, Minus = (Windows.System.VirtualKey)0xBD;
        void ZoomKey(Windows.System.VirtualKey key, Func<bool> action, bool shift = false)
        {
            var accelerator = new KeyboardAccelerator
            {
                Key = key,
                Modifiers = Windows.System.VirtualKeyModifiers.Control | (shift ? Windows.System.VirtualKeyModifiers.Shift : 0),
            };
            accelerator.Invoked += (_, e) =>
            {
                e.Handled = true;
                action();
            };
            Root.KeyboardAccelerators.Add(accelerator);
        }
        ZoomKey(Plus, Zoom.In);
        ZoomKey(Plus, Zoom.In, shift: true);
        ZoomKey(Windows.System.VirtualKey.Add, Zoom.In);
        ZoomKey(Minus, Zoom.Out);
        ZoomKey(Windows.System.VirtualKey.Subtract, Zoom.Out);
        ZoomKey(Windows.System.VirtualKey.Number0, Zoom.Reset);
        ZoomKey(Windows.System.VirtualKey.NumberPad0, Zoom.Reset);
        // Ctrl+wheel. handledEventsToo: the scroller marks wheel events handled.
        Root.AddHandler(UIElement.PointerWheelChangedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, e) =>
        {
            // KeyModifiers was seen to arrive empty with Ctrl held, so the key's
            // own state is checked too.
            var ctrl = e.KeyModifiers.HasFlag(Windows.System.VirtualKeyModifiers.Control)
                || Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Control)
                    .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
            if (!ctrl) return;
            var delta = e.GetCurrentPoint(Root).Properties.MouseWheelDelta;
            if (delta > 0) Zoom.In();
            else if (delta < 0) Zoom.Out();
            e.Handled = true;
        }), handledEventsToo: true);
        // WinUI shows a root accelerator's key as a tooltip over any spot without
        // one of its own - "F5" floated over the title bar. The keys still work.
        Root.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
    }

    private Border Footer()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        // The phones' inbox is the one outbound connection, and only once one
        // is set up: it carries their uploads, sealed so the inbox reads nothing.
        var local = _state.Device.Inbox is { IsSet: true }
            ? "Local only · no telemetry · the phones' inbox is end-to-end encrypted"
            : "Local only · no telemetry, no outbound requests";
        grid.Children.Add(Ui.Text(local, TextStyle.Caption, 400, OnyxTheme.TextFaintBrush));
        var right = Ui.Text($"© 2026 Naimul Nashid · v{typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}", TextStyle.Caption, 400, OnyxTheme.TextFaintBrush);
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        return new Border
        {
            Margin = new Thickness(0, 54, 0, 0),
            Padding = new Thickness(0, 22, 0, 0),
            // The strong one: straight on the light page, the card border is 1.01:1, unseen.
            BorderBrush = OnyxTheme.BorderStrongBrush,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = grid,
        };
    }

    /* ------------------------------------------------------------ Sidebar */

    /// <summary>Below this width the open sidebar leaves the page too little room, so it folds to its rail.</summary>
    private const double SidebarNeeds = 1000;

    private bool _narrow;
    private bool _openWhileNarrow;

    private bool SidebarFolded => _narrow ? !_openWhileNarrow : _settings.SidebarCollapsed;

    private Border BuildSidebar()
    {
        var stack = new StackPanel { Padding = new Thickness(10, 14, 10, 10) };
        var burger = new Button
        {
            Content = new FontIcon { Glyph = "\uE700", FontSize = 15, Foreground = OnyxTheme.TextDimBrush },
            Width = 34,
            Height = 34,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(Ui.RadiusSmall),
            BorderThickness = new Thickness(1),
            Background = OnyxTheme.TransparentBrush,
            BorderBrush = OnyxTheme.TransparentBrush,
            Margin = new Thickness(2, 0, 0, 18),
        };
        burger.Resources["ButtonBackgroundPointerOver"] = OnyxTheme.HoverFillBrush;
        burger.Resources["ButtonBorderBrushPointerOver"] = OnyxTheme.BorderStrongBrush;
        OnyxCursor.Hand(burger);
        burger.Click += (_, _) =>
        {
            // In a narrow window the rail opens for now; the remembered choice is a wide window's.
            if (_narrow) _openWhileNarrow = !_openWhileNarrow;
            else
            {
                _settings.SidebarCollapsed = !_settings.SidebarCollapsed;
                _settings.Save();
            }
            UpdateSidebar();
        };
        stack.Children.Add(burger);
        stack.Children.Add(_devices);
        _sidebarBurger = burger;
        return new Border
        {
            Background = OnyxTheme.SurfaceBrush,
            BorderBrush = OnyxTheme.BorderBrush,
            BorderThickness = new Thickness(0, 0, 1, 0),
            Child = stack,
            Visibility = Visibility.Collapsed,
        };
    }

    /// <summary>
    /// One row per device. The active row takes ITS OWN device's accent, not
    /// the page's, so which machine a click switches to is legible before
    /// the click - the web sidebar's rule.
    /// </summary>
    private void UpdateSidebar()
    {
        var phones = _state.Phones;
        _sidebar.Visibility = phones.Count > 0 && _state.DataDir is not null ? Visibility.Visible : Visibility.Collapsed;
        var collapsed = SidebarFolded;
        _sidebar.Width = collapsed ? 62 : 232;
        ToolTipService.SetToolTip(_sidebarBurger, collapsed ? "Expand sidebar" : "Collapse sidebar");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_sidebarBurger, collapsed ? "Expand sidebar" : "Collapse sidebar");
        _sidebarBurger.HorizontalAlignment = collapsed ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        _devices.Children.Clear();
        _devices.Children.Add(DeviceRow(null, _state.Device.Label, "Windows", "\uE7F8", _state.Problem(null)));
        foreach (var p in phones) _devices.Children.Add(DeviceRow(p.Id, p.Label, "Android", "\uE8EA", _state.Problem(p)));
    }

    /// <param name="problem">Said in the tooltip beside a warning mark, red when it is failing and amber when only late; null, the normal state, shows nothing.</param>
    private Button DeviceRow(string? phoneId, string label, string platform, string glyph, DeviceProblem? problem)
    {
        var active = phoneId == _state.Phone?.Id;
        var (accent, bright) = AppTheme.AccentOf(phoneId is not null);
        var collapsed = SidebarFolded;
        Brush ink = active ? new SolidColorBrush(bright) : OnyxTheme.TextDimBrush;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 11 };
        row.Children.Add(new FontIcon { Glyph = glyph, FontSize = 19, Foreground = ink, VerticalAlignment = VerticalAlignment.Center });
        TextBlock? caption = null;
        if (!collapsed)
        {
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var name = Ui.Text(label, TextStyle.Small, 600, ink, -0.01, selectable: false);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            name.MaxWidth = 160;
            text.Children.Add(name);
            caption = Ui.Text(platform, TextStyle.Caption, 400, active ? new SolidColorBrush(bright) : OnyxTheme.TextFaintBrush, selectable: false);
            text.Children.Add(caption);
            row.Children.Add(text);
            // The name gives the mark its room.
            if (problem is not null) name.MaxWidth = 132;
        }
        UIElement content = row;
        if (problem is not null)
        {
            // At the row's end, or on the icon's corner in the folded rail.
            var mark = new FontIcon
            {
                Glyph = "\uE7BA",
                FontSize = collapsed ? 11 : 15,
                Foreground = problem.Failing ? OnyxTheme.DangerBrush : OnyxTheme.WarningBrush,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = collapsed ? VerticalAlignment.Top : VerticalAlignment.Center,
                Margin = collapsed ? new Thickness(0, -5, -9, 0) : new Thickness(0),
            };
            content = new Grid { Children = { row, mark } };
        }
        var button = new Button
        {
            Content = content,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = collapsed ? HorizontalAlignment.Center : problem is null ? HorizontalAlignment.Left : HorizontalAlignment.Stretch,
            Padding = collapsed ? new Thickness(0, 9, 0, 9) : new Thickness(10, 9, 10, 9),
            CornerRadius = new CornerRadius(Ui.RadiusSmall),
            BorderThickness = new Thickness(1),
            Background = active ? new SolidColorBrush(OnyxTheme.WithAlpha(accent, OnyxTheme.IsLight ? 0.10 : 0.16)) : OnyxTheme.TransparentBrush,
            BorderBrush = active ? new SolidColorBrush(OnyxTheme.WithAlpha(accent, OnyxTheme.IsLight ? 0.24 : 0.28)) : OnyxTheme.TransparentBrush,
        };
        if (!active)
        {
            button.Resources["ButtonBackgroundPointerOver"] = OnyxTheme.HoverFillBrush;
            // Faint text is too weak on the hover fill.
            button.PointerEntered += (_, _) => { if (caption is not null) caption.Foreground = OnyxTheme.TextDimBrush; };
            button.PointerExited += (_, _) => { if (caption is not null) caption.Foreground = OnyxTheme.TextFaintBrush; };
        }
        Ui.SetTip(button, $"{label} - {platform}{(problem is null ? "" : $" · {problem.Text}")}");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, $"{label}, {platform}{(problem is null ? "" : $", {problem.Text}")}");
        OnyxCursor.Hand(button);
        button.Click += async (_, _) => await ShowDeviceAsync(phoneId);
        return button;
    }

    /// <summary>Switch to a device: its accent, its overview, its colours and logos.</summary>
    private async Task ShowDeviceAsync(string? phoneId)
    {
        if (phoneId == _state.Phone?.Id)
        {
            Navigate(new Route(PageKind.Overview));
            return;
        }
        _switchingDevice = true;
        AppTheme.Apply(OnyxTheme.IsLight, phoneId is not null);
        _switchingDevice = false;
        _route = new Route(PageKind.Overview);
        _page = null;
        _scroller.ChangeView(null, 0, null, disableAnimation: true);
        // The reload that follows raises Changed, which rebuilds the page with
        // the new device's colours; until then its skeleton shows.
        var select = _state.SelectAsync(phoneId);
        _pageHost.Content = SkeletonFor(_route);
        _skeletonUp = true;
        UpdateChrome();
        await select;
    }

    /* ------------------------------------------------------------ Top bar */

    private Border BuildTopBar()
    {
        var grid = new Grid { ColumnSpacing = 24 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var nav = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (kind, label) in new[] { (PageKind.Overview, "Overview"), (PageKind.Apps, "By App"), (PageKind.Sync, "Sync Status") })
        {
            var tab = new Button
            {
                Content = Ui.Text(label, TextStyle.Small, 500, OnyxTheme.TextDimBrush, selectable: false),
                Padding = new Thickness(14.4, 7.2, 14.4, 7.2),
                CornerRadius = new CornerRadius(Ui.RadiusSmall),
                BorderThickness = new Thickness(0),
            };
            tab.Resources["ButtonBackgroundPointerOver"] = OnyxTheme.HoverFillBrush;
            tab.Resources["ButtonBackgroundPressed"] = OnyxTheme.HoverFillBrush;
            var target = kind;
            OnyxCursor.Hand(tab);
            tab.Click += (_, _) => Navigate(new Route(target));
            _tabs[kind] = tab;
            nav.Children.Add(tab);
        }
        grid.Children.Add(nav);

        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        // Right to left, as the rulebook orders a top bar (ui, "Top bar order"):
        // settings, the theme toggle, a thin divider, the primary action.
        right.Children.Add(_sync);
        right.Children.Add(new Border { Width = 1, Height = 22, Margin = new Thickness(4, 0, 4, 0), Background = OnyxTheme.BorderStrongBrush, VerticalAlignment = VerticalAlignment.Center });
        right.Children.Add(ThemeButton());
        right.Children.Add(SettingsButton());
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);

        // Two rows when one is too narrow, the right group still at the right:
        // decided by what the bar holds, not by a width (rulebook: ui,
        // "Navigation" 7). Without it Sync now was cut off in a narrow window.
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        void Fit()
        {
            if (grid.ActualWidth <= 0) return;
            static double Natural(StackPanel group) => group.Children.Sum(c => c.DesiredSize.Width);
            var needs = Natural(nav) + nav.Spacing * (nav.Children.Count - 1) + grid.ColumnSpacing + Natural(right) + right.Spacing * (right.Children.Count - 1);
            var two = needs > grid.ActualWidth;
            Grid.SetRow(right, two ? 1 : 0);
            Grid.SetColumn(right, two ? 0 : 1);
            Grid.SetColumnSpan(right, two ? 2 : 1);
            grid.RowSpacing = two ? 8 : 0;
        }
        grid.SizeChanged += (_, _) => Fit();
        _sync.SizeChanged += (_, _) => Fit();

        return new Border
        {
            Padding = new Thickness(40, 12, 40, 12),
            MinHeight = 61,
            BorderBrush = OnyxTheme.BorderBrush,
            BorderThickness = new Thickness(0, 1, 0, 1),
            Background = OnyxTheme.TopbarBrush,
            Child = grid,
        };
    }

    private Button BuildSyncButton()
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        content.Children.Add(new Viewbox { Width = 13, Height = 13, VerticalAlignment = VerticalAlignment.Center, Child = _syncIcon });
        content.Children.Add(_syncText);
        var button = new Button
        {
            Content = content,
            Padding = new Thickness(13.6, 5.4, 13.6, 6.4),
            CornerRadius = new CornerRadius(16),
            BorderThickness = new Thickness(1),
            Background = OnyxTheme.TransparentBrush,
            BorderBrush = OnyxTheme.BorderStrongBrush,
        };
        button.Resources["ButtonBackgroundPointerOver"] = OnyxTheme.TransparentBrush;
        button.Resources["ButtonBackgroundPressed"] = OnyxTheme.TransparentBrush;
        button.Resources["ButtonBorderBrushPointerOver"] = OnyxTheme.TextFaintBrush;
        button.Resources["ButtonBackgroundDisabled"] = OnyxTheme.TransparentBrush;
        button.Resources["ButtonBorderBrushDisabled"] = OnyxTheme.BorderStrongBrush;
        button.PointerEntered += (_, _) => { if (!_syncing) SyncInk(OnyxTheme.TextBrush); };
        button.PointerExited += (_, _) => { if (!_syncing) SyncInk(OnyxTheme.TextDimBrush); };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, "Sync now: collect from Windows' usage database immediately");
        ToolTipService.SetToolTip(button, Ui.TipContent("Collect now instead of waiting for the hourly task. Takes about half a minute: Windows' usage database is copied, recovered and read."));
        OnyxCursor.Hand(button);
        button.Click += async (_, _) => await SyncNowAsync();
        return button;
    }

    /// <summary>The Sync button, and the tray's Sync now: a collection straight away.</summary>
    public async Task SyncNowAsync()
    {
        if (_syncing || _state.DataDir is null) return;
        _syncing = true;
        _sync.IsEnabled = false;
        SpinSyncIcon(true);
        _syncText.Text = "Syncing…";
        SyncInk(OnyxTheme.AccentBrightBrush);
        string? last = null;
        var code = await _state.CollectNowAsync(message =>
        {
            last = message;
            _syncText.Text = Short(message);
        });
        _syncing = false;
        _sync.IsEnabled = true;
        SpinSyncIcon(false);
        _syncText.Text = code == 0 ? "Synced" : "Sync failed";
        SyncInk(code == 0 ? OnyxTheme.TextDimBrush : OnyxTheme.DangerBrush);
        if (code != 0) await Shell.ShowMessage(this, "Sync failed", last ?? "The collector reported a failure. See Sync Status.");
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(4);
        timer.IsRepeating = false;
        timer.Tick += (_, _) =>
        {
            if (_syncing) return;
            _syncText.Text = "Sync now";
            SyncInk(OnyxTheme.TextDimBrush);
        };
        timer.Start();
    }

    /// <summary>The icon is drawn in the label's colour, like the web's `currentColor`.</summary>
    private void SyncInk(Brush brush)
    {
        _syncText.Foreground = brush;
        _syncIcon.Stroke = brush;
    }

    /// <summary>Turns the arrows while a collection runs; still when Windows has animations off.</summary>
    private void SpinSyncIcon(bool on)
    {
        _syncSpin?.Stop();
        _syncSpin = null;
        _syncTurn.Angle = 0;
        if (!on || !OnyxMotion.Enabled) return;
        var turn = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation
        {
            From = 0,
            To = 360,
            Duration = new Duration(TimeSpan.FromMilliseconds(900)),
            RepeatBehavior = Microsoft.UI.Xaml.Media.Animation.RepeatBehavior.Forever,
        };
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(turn, _syncTurn);
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(turn, "Angle");
        _syncSpin = new Microsoft.UI.Xaml.Media.Animation.Storyboard();
        _syncSpin.Children.Add(turn);
        _syncSpin.Begin();
    }

    /// <summary>
    /// The web dashboard's sync arrows, in its 24-unit square, so the two
    /// buttons draw the same mark. SVG arc sweep 1 is clockwise here.
    /// </summary>
    private static Geometry SyncArrows()
    {
        static PathFigure Open(Windows.Foundation.Point start) => new() { StartPoint = start, IsClosed = false, IsFilled = false };
        static LineSegment To(double x, double y) => new() { Point = new Windows.Foundation.Point(x, y) };
        static ArcSegment Arc(double x, double y, SweepDirection sweep) =>
            new() { Point = new Windows.Foundation.Point(x, y), Size = new Windows.Foundation.Size(9, 9), SweepDirection = sweep };

        var right = Open(new(23, 4));
        right.Segments.Add(To(23, 10));
        right.Segments.Add(To(17, 10));
        var left = Open(new(1, 20));
        left.Segments.Add(To(1, 14));
        left.Segments.Add(To(7, 14));
        var top = Open(new(3.51, 9));
        top.Segments.Add(Arc(18.36, 5.64, SweepDirection.Clockwise));
        top.Segments.Add(To(23, 10));
        var bottom = Open(new(1, 14));
        bottom.Segments.Add(To(5.64, 18.36));
        bottom.Segments.Add(Arc(20.49, 15, SweepDirection.Counterclockwise));
        return new PathGeometry { Figures = { right, left, top, bottom } };
    }

    /// <summary>A collector log line, as a few words for the button.</summary>
    private static string Short(string message) =>
        message.StartsWith("requesting a snapshot", StringComparison.Ordinal) ? "Snapshot…"
        : message.StartsWith("snapshot ok", StringComparison.Ordinal) ? "Recovering…"
        : message.Contains("recovery", StringComparison.Ordinal) || message.Contains("replay", StringComparison.Ordinal) ? "Reading…"
        : message.StartsWith("read ", StringComparison.Ordinal) ? "Saving…"
        : message.StartsWith("inserted", StringComparison.Ordinal) ? "Backing up…"
        : "Syncing…";

    private readonly TextBlock _zoomText = Ui.Text("", TextStyle.Small, 600, OnyxTheme.TextBrush, numeric: true, selectable: false);
    private Border? _zoomPill;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _zoomTimer;

    /// <summary>The level, shown for a moment after it changes - as a browser's address bar does.</summary>
    private Border ZoomIndicator()
    {
        _zoomPill = new Border
        {
            Child = _zoomText,
            Padding = new Thickness(14, 7, 14, 7),
            CornerRadius = new CornerRadius(Ui.RadiusSmall),
            Background = OnyxTheme.PopoverBrush,
            BorderBrush = OnyxTheme.BorderStrongBrush,
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 14, 0, 0),
            IsHitTestVisible = false,
            Opacity = 0,
            OpacityTransition = new ScalarTransition { Duration = TimeSpan.FromMilliseconds(180) },
        };
        Grid.SetRow(_zoomPill, 1);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetLiveSetting(_zoomText, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
        return _zoomPill;
    }

    private void OnZoomChanged()
    {
        _zoomBox.Zoom = Zoom.Level;
        _settings.Zoom = Zoom.Level;
        _settings.Save();
        if (_zoomPill is null) return;
        _zoomText.Text = Zoom.Label;
        _zoomPill.Opacity = 1;
        if (_zoomTimer is null)
        {
            _zoomTimer = DispatcherQueue.CreateTimer();
            _zoomTimer.Interval = TimeSpan.FromMilliseconds(1300);
            _zoomTimer.IsRepeating = false;
            _zoomTimer.Tick += (_, _) => _zoomPill.Opacity = 0;
        }
        _zoomTimer.Stop();
        _zoomTimer.Start();
    }

    /// <summary>
    /// Dark or light in one click, no menu (rulebook: ui, "Top bar order");
    /// following Windows is in Settings, Theme.
    /// </summary>
    private Button ThemeButton()
    {
        var icon = new FontIcon { FontSize = 15, Foreground = OnyxTheme.TextDimBrush };
        var button = RoundButton(icon);
        void Show()
        {
            // The theme a click switches TO: a sun on dark, a moon on light.
            icon.Glyph = OnyxTheme.IsLight ? "\uE708" : "\uE706";
            var name = OnyxTheme.IsLight ? "Switch to dark theme" : "Switch to light theme";
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, name);
            ToolTipService.SetToolTip(button, name);
        }
        Show();
        _themeShown = Show;
        button.Click += (_, _) => SetTheme(OnyxTheme.IsLight ? "dark" : "light");
        return button;
    }

    /// <summary>The top bar's round icon button.</summary>
    private static Button RoundButton(FontIcon icon)
    {
        var button = new Button
        {
            Content = icon,
            Width = 34,
            Height = 34,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(17),
            BorderThickness = new Thickness(1),
            Background = OnyxTheme.TransparentBrush,
            BorderBrush = OnyxTheme.BorderStrongBrush,
        };
        button.Resources["ButtonBackgroundPointerOver"] = OnyxTheme.HoverFillBrush;
        button.Resources["ButtonBorderBrushPointerOver"] = OnyxTheme.TextFaintBrush;
        return OnyxCursor.Hand(button);
    }

    private Button SettingsButton()
    {
        var button = RoundButton(new FontIcon { Glyph = "", FontSize = 15, Foreground = OnyxTheme.TextDimBrush });
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, "Settings");
        ToolTipService.SetToolTip(button, "Settings");
        var flyout = new MenuFlyout { Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight };

        var device = new MenuFlyoutItem { Text = "This PC…", Icon = new FontIcon { Glyph = "" } };
        device.Click += async (_, _) => await Shell.EditDevice(_ctx);
        flyout.Items.Add(device);
        var phone = new MenuFlyoutItem { Text = "Add a phone…", Icon = new FontIcon { Glyph = "\uE8EA" } };
        phone.Click += async (_, _) => await AddPhone.ShowAsync(_ctx);
        flyout.Items.Add(phone);
        flyout.Items.Add(new MenuFlyoutSeparator());

        var login = new ToggleMenuFlyoutItem { Text = "Start at login", Icon = new FontIcon { Glyph = "\uE77B" } };
        login.Click += (_, _) =>
        {
            try { StartupRegistration.Set(login.IsChecked); }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException) { _ = Shell.ShowMessage(this, "Could not change start at login", ex.Message); }
            login.IsChecked = StartupRegistration.IsEnabled;
            SettingsChanged?.Invoke();
        };
        var auto = new ToggleMenuFlyoutItem { Text = "Refresh when new data lands", Icon = new FontIcon { Glyph = "\uE895" } };
        auto.Click += (_, _) =>
        {
            _settings.AutoRefresh = auto.IsChecked;
            _settings.Save();
            SettingsChanged?.Invoke();
        };
        var notify = new ToggleMenuFlyoutItem { Text = "Notify when collection fails", Icon = new FontIcon { Glyph = "\uEA8F" } };
        notify.Click += (_, _) =>
        {
            _settings.NotifyProblems = notify.IsChecked;
            _settings.Save();
            SettingsChanged?.Invoke();
        };
        var tray = new ToggleMenuFlyoutItem { Text = "Keep running in the tray when closed", Icon = new FontIcon { Glyph = "\uE8A7" } };
        tray.Click += (_, _) =>
        {
            _settings.CloseToTray = tray.IsChecked;
            _settings.Save();
            SettingsChanged?.Invoke();
        };
        flyout.Opening += (_, _) =>
        {
            login.IsChecked = StartupRegistration.IsEnabled;
            auto.IsChecked = _settings.AutoRefresh;
            notify.IsChecked = _settings.NotifyProblems;
            tray.IsChecked = _settings.CloseToTray;
        };
        // Theme: three choices, one checked. Dark by default; System follows
        // Windows' app mode.
        var theme = new MenuFlyoutSubItem { Text = "Theme", Icon = new FontIcon { Glyph = "\uE790" } };
        var themeItems = new List<(RadioMenuFlyoutItem Item, string Value)>();
        foreach (var (label, value) in new[] { ("Dark", "dark"), ("Light", "light"), ("Use Windows setting", "system") })
        {
            var item = new RadioMenuFlyoutItem { Text = label, GroupName = "theme" };
            item.Click += (_, _) => SetTheme(value);
            theme.Items.Add(item);
            themeItems.Add((item, value));
        }
        flyout.Opening += (_, _) =>
        {
            foreach (var (item, value) in themeItems) item.IsChecked = _settings.Theme == value;
        };
        flyout.Items.Add(theme);

        // Every shortcut, each doing what it says (rulebook: ui, "Keyboard").
        // Rebuilt on every opening: the devices are the sidebar's as it is then.
        var keys = new MenuFlyoutSubItem { Text = "Keyboard shortcuts", Icon = new FontIcon { Glyph = "\uE765" } };
        flyout.Opening += (_, _) =>
        {
            keys.Items.Clear();
            void Key(string text, string shortcut, Action run, bool enabled = true)
            {
                var item = new MenuFlyoutItem { Text = text, KeyboardAcceleratorTextOverride = shortcut, IsEnabled = enabled };
                item.Click += (_, _) => run();
                keys.Items.Add(item);
            }
            if (_state.Phones.Count > 0)
            {
                Key(_state.Device.Label, "Alt+1", () => OpenDevice(null));
                foreach (var (phone, n) in _state.Phones.Take(8).Select((p, i) => (p, i + 2))) Key(phone.Label, $"Alt+{n}", () => OpenDevice(phone.Id));
                keys.Items.Add(new MenuFlyoutSeparator());
            }
            Key("Search apps", "Ctrl+F", SearchApps);
            Key("Back", "Alt+Left", () => { if (_page?.Back is { } to) Navigate(to); }, _page?.Back is not null);
            Key("Refresh", "F5", () => _ = _state.ReloadAsync());
            Ui.Menu(flyout);
        };
        flyout.Items.Add(keys);
        flyout.Items.Add(new MenuFlyoutSeparator());

        flyout.Items.Add(login);
        flyout.Items.Add(auto);
        flyout.Items.Add(notify);
        flyout.Items.Add(tray);
        flyout.Items.Add(new MenuFlyoutSeparator());

        // The zoom keys, findable. The shortcut text is shown, not bound: the
        // real accelerators live on the window.
        var zoomIn = new MenuFlyoutItem { Text = "Zoom in", KeyboardAcceleratorTextOverride = "Ctrl+Plus", Icon = new FontIcon { Glyph = "" } };
        zoomIn.Click += (_, _) => Zoom.In();
        var zoomOut = new MenuFlyoutItem { Text = "Zoom out", KeyboardAcceleratorTextOverride = "Ctrl+Minus", Icon = new FontIcon { Glyph = "" } };
        zoomOut.Click += (_, _) => Zoom.Out();
        var zoomReset = new MenuFlyoutItem { KeyboardAcceleratorTextOverride = "Ctrl+0", Icon = new FontIcon { Glyph = "\uE9A6" } };
        zoomReset.Click += (_, _) => Zoom.Reset();
        flyout.Opening += (_, _) => zoomReset.Text = $"Reset zoom ({Zoom.Label})";
        flyout.Items.Add(zoomIn);
        flyout.Items.Add(zoomOut);
        flyout.Items.Add(zoomReset);
        flyout.Items.Add(new MenuFlyoutSeparator());

        var import = new MenuFlyoutItem { Text = "Import app logos…", Icon = new FontIcon { Glyph = "" } };
        import.Click += async (_, _) => await ImportLogos();
        flyout.Items.Add(import);
        var logos = new MenuFlyoutItem { Text = "Open logos folder", Icon = new FontIcon { Glyph = "" } };
        logos.Click += (_, _) => { if (_state.Logos.Folder is { } f) Shell.OpenFolder(f); };
        flyout.Items.Add(logos);
        var data = new MenuFlyoutItem { Text = "Open data folder", Icon = new FontIcon { Glyph = "" } };
        data.Click += (_, _) => { if (_state.DataDir is { } d) Shell.OpenFolder(d); };
        flyout.Items.Add(data);
        var logs = new MenuFlyoutItem { Text = "Open collector logs", Icon = new FontIcon { Glyph = "" } };
        logs.Click += (_, _) => Shell.OpenFolder(AppPaths.LogsDir);
        flyout.Items.Add(logs);
        flyout.Items.Add(new MenuFlyoutSeparator());
        var exit = new MenuFlyoutItem { Text = "Exit", Icon = new FontIcon { Glyph = "" } };
        exit.Click += (_, _) => _exit();
        flyout.Items.Add(exit);

        button.Flyout = Ui.Menu(flyout);
        return button;
    }

    /// <summary>Copies a folder of logos in, once - not a link to it.</summary>
    private async Task ImportLogos()
    {
        var picker = new Windows.Storage.Pickers.FolderPicker();
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        var folder = await picker.PickSingleFolderAsync();
        if (folder is null) return;
        try
        {
            var count = _state.Logos.Import(folder.Path);
            await Shell.ShowMessage(this, "Logos imported", $"Copied {count} image{(count == 1 ? "" : "s")} into the logos folder. A file named after an app becomes its logo.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await Shell.ShowMessage(this, "Could not import logos", ex.Message);
        }
    }

    /* --------------------------------------------------------- Navigation */

    private void Navigate(Route route)
    {
        var same = route == _route;
        _route = route;
        if (!same) _page = null;
        UpdateChrome();
        Rebuild(keepScroll: same);
    }

    private IPage Create(Route route) => route.Kind switch
    {
        PageKind.Apps => new AppsPage(_ctx),
        PageKind.App => new AppDetailPage(_ctx, route.AppKey ?? ""),
        PageKind.Activity => new ActivityPage(_ctx, route.AppKey),
        PageKind.Sync => _state.Phone is null ? new SyncPage(_ctx) : new PhoneSyncPage(_ctx),
        _ => new OverviewPage(_ctx),
    };

    /// <summary>
    /// Loads the page's data off the UI thread, then builds it. The previous
    /// page stays on screen meanwhile, so a refresh never flashes blank; a
    /// newer rebuild supersedes an older one still loading.
    /// </summary>
    private async void Rebuild(bool keepScroll)
    {
        var token = ++_buildToken;
        var skeletonUp = _skeletonUp;
        _skeletonUp = false;
        var offset = _scroller.VerticalOffset;
        _topBar.Visibility = _state.DataDir is null ? Visibility.Collapsed : Visibility.Visible;

        if (_state.DataDir is null)
        {
            _pageHost.Content = Shell.Setup(_ctx, () =>
            {
                _state.Open();
                _ = _state.ReloadAsync();
            });
            return;
        }
        if (!_state.HasData)
        {
            _pageHost.Content = Shell.NoData(_ctx);
            return;
        }

        // A new page (navigation, or the first load) shows its skeleton while
        // its data loads; a refresh of the page already up keeps it on screen,
        // so a collection landing never flashes anything.
        var fresh = _page is null;
        var page = _page ??= Create(_route);
        if (Environment.GetEnvironmentVariable("DATAUSAGE_DEBUG_SKELETON") == "1")
        {
            // Development only: the skeleton alone, never replaced, so it can be
            // captured and its height compared with the real page's.
            _pageHost.Content = SkeletonFor(_route);
            _scroller.UpdateLayout();
            ApplyDebugView();
            return;
        }
        if ((fresh && !skeletonUp) || _pageHost.Content is null) _pageHost.Content = SkeletonFor(_route);
        try
        {
            await Task.Run(page.Load);
            if (token != _buildToken) return;
            _pageHost.Content = page.Build();
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or IOException or InvalidOperationException)
        {
            if (token != _buildToken) return;
            _pageHost.Content = RenderError(ex);
        }

        _scroller.UpdateLayout();
        _scroller.ChangeView(null, keepScroll ? offset : 0, null, disableAnimation: true);
        if (_searchOnBuild)
        {
            _searchOnBuild = false;
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => _page?.FocusSearch());
        }
        ApplyDebugView();
    }

    /// <summary>The route's own page, built from stand-in data and turned into a skeleton.</summary>
    private UIElement SkeletonFor(Route route)
    {
        var page = Create(route);
        page.Placeholder();
        return page.Build() is FrameworkElement built ? Skeleton.Apply(built) : new Grid();
    }

    private static UIElement RenderError(Exception ex)
    {
        var detail = string.Join("\n", ex.ToString().Split('\n').Take(12));
        return Parts.Alert("This page could not be drawn", "Press F5 to try again.", detail);
    }

    private void UpdateChrome()
    {
        Title = $"{_state.DeviceLabel} · Data Usage";
        UpdateSidebar();
        foreach (var (kind, tab) in _tabs)
        {
            var active = kind == _route.Kind || (kind == PageKind.Apps && (_route.Kind == PageKind.App || _route is { Kind: PageKind.Activity, AppKey: not null })) || (kind == PageKind.Overview && _route is { Kind: PageKind.Activity, AppKey: null });
            tab.Background = active ? OnyxTheme.AccentDimBrush : OnyxTheme.TransparentBrush;
            if (tab.Content is TextBlock text) text.Foreground = active ? OnyxTheme.AccentBrightBrush : OnyxTheme.TextDimBrush;
        }
    }

    /* ------------------------------------------------ Development captures */

    private bool _debugApplied;

    /// <summary>
    /// Development only: <c>DATAUSAGE_DEBUG_VIEW=page[,appKey],scroll</c> opens a
    /// page at a scroll offset once its data is in, so scripts\Capture-Window.ps1
    /// can photograph any section. <c>DATAUSAGE_DEBUG_FULLPAGE=width</c> then
    /// grows the window to the page's whole height for a full-page capture.
    /// </summary>
    private void ApplyDebugView()
    {
        if (_debugApplied || Environment.GetEnvironmentVariable("DATAUSAGE_DEBUG_VIEW") is not { Length: > 0 } spec) return;
        // DATAUSAGE_DEBUG_PHONE=<slug> opens that phone first.
        if (Environment.GetEnvironmentVariable("DATAUSAGE_DEBUG_PHONE") is { Length: > 0 } slug && _state.Phone is null
            && _state.Phones.FirstOrDefault(p => p.Slug == slug) is { } wanted)
        {
            _ = ShowDeviceAsync(wanted.Id);
            return;
        }
        var parts = spec.Split(',');
        var kind = Enum.TryParse<PageKind>(parts[0], true, out var k) ? k : PageKind.Overview;
        var key = kind is PageKind.App or PageKind.Activity && parts.Length > 2 ? parts[1] : null;
        if (_route.Kind != kind || _route.AppKey != key)
        {
            Navigate(new Route(kind, key));
            return;
        }
        _debugApplied = true;
        // DATAUSAGE_DEBUG_SWITCH_THEME=light|dark switches after the first
        // build, through the menu's own path, to photograph a live switch.
        if (Environment.GetEnvironmentVariable("DATAUSAGE_DEBUG_SWITCH_THEME") is { Length: > 0 } theme)
        {
            SetTheme(theme);
            return;
        }
        var scroll = double.TryParse(parts[^1], out var s) ? s : 0;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            _scroller.UpdateLayout();
            _scroller.ChangeView(null, scroll, null, disableAnimation: true);
            // A launch whose last input was a key rings the first tab, which no capture wants.
            _focusSink.IsTabStop = true;
            _focusSink.Focus(FocusState.Programmatic);
            if (Environment.GetEnvironmentVariable("DATAUSAGE_DEBUG_FULLPAGE") is { Length: > 0 } width && double.TryParse(width, out var w)) FitWindowToPage(w);
        });
    }

    private delegate IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    [DllImport("user32.dll")]
    private static extern IntPtr CallWindowProcW(IntPtr previous, IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    private WndProc? _unboundedProc;
    private IntPtr _previousProc;
    private int _fitPasses;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _fitTimer;

    /// <summary>
    /// Sizes the window to a width and the page's whole height. Windows caps a
    /// window at about the screen's size through WM_GETMINMAXINFO, so the cap is
    /// lifted first; re-measured until the page stops growing.
    /// </summary>
    private void FitWindowToPage(double widthDip)
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        if (_unboundedProc is null)
        {
            _unboundedProc = (h, msg, w, l) =>
            {
                var result = CallWindowProcW(_previousProc, h, msg, w, l);
                if (msg == 0x0024) // WM_GETMINMAXINFO: ptMaxTrackSize is the fifth POINT.
                {
                    Marshal.WriteInt32(l, 32, 30000);
                    Marshal.WriteInt32(l, 36, 30000);
                }
                return result;
            };
            _previousProc = SetWindowLongPtr(hwnd, -4, Marshal.GetFunctionPointerForDelegate(_unboundedProc));
        }
        if (AppWindow.Presenter is OverlappedPresenter presenter && presenter.State != OverlappedPresenterState.Restored) presenter.Restore();

        var scale = GetDpiForWindow(hwnd) / 96.0;
        _scroller.UpdateLayout();
        var height = Root.ActualHeight - _scroller.ViewportHeight + _scroller.ExtentHeight;
        AppWindow.Move(new PointInt32(0, 0));
        AppWindow.ResizeClient(new SizeInt32((int)Math.Round(widthDip * scale), (int)Math.Ceiling(height * scale)));
        if (++_fitPasses >= 6) return;
        var timer = _fitTimer ??= DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(600);
        timer.IsRepeating = false;
        if (_fitPasses == 1)
        {
            timer.Tick += (_, _) =>
            {
                _scroller.UpdateLayout();
                if (_scroller.ExtentHeight > _scroller.ViewportHeight + 0.5 || Math.Abs(Root.ActualWidth - widthDip) > 0.5) FitWindowToPage(widthDip);
            };
        }
        timer.Start();
    }
}
