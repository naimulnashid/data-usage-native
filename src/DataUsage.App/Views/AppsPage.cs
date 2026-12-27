using DataUsage.App.Charting;
using DataUsage.App.Controls;
using DataUsage.App.Theme;
using DataUsage.Core.Query;
using DataUsage.Core.View;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace DataUsage.App.Views;

/// <summary>
/// By App: the Top 10, then every app, as a table or a grid of cards. The list
/// opens on the apps that earn a detail page - they carry nearly all the
/// traffic - and says how many more it is leaving out rather than pretending
/// they do not exist.
/// </summary>
/// <remarks>
/// Apps the user hid (Naming/AppPrefs.cs) leave the list and the Top 10 and
/// nothing else; "Show N hidden" lists them again to bring one back. Neither
/// view shows a share: the table's Share column went in 0.3.0 and the grid's
/// size bar after it. The Top 10 shows the large shares, and the small ones
/// drew as nothing. Nor is an app badged with its kind (store, service).
/// </remarks>
public sealed class AppsPage(PageContext ctx) : IPage
{
    private ByAppData? _data;
    private string _sort = "total";
    private bool _asc;
    private bool _expanded;
    private bool _showHidden;
    // The search lives on the page, not in the tree: a sort, a save landing or
    // a toggle rebuilds the tree, and the query and its focus survive that.
    private string _query = "";
    private TextBox? _box;
    private bool _searchFocused;
    /// <summary>Redraws the Apps list alone (OnyxRedrawable).</summary>
    private Action? _refreshList;

    public void Load() => _data = ctx.State.Current!.ByApp(Scope.All);

    public void Placeholder() => _data = Views.Placeholder.ByApp();

    public UIElement Build()
    {
        var data = _data!;
        var page = new StackPanel();
        var pct = data.HeadlineTotal > 0 ? (double)data.Unattributed / data.HeadlineTotal * 100 : 0;
        // A phone has no unattributed remainder; what it keeps apart is tethering.
        var tetherPct = data.NamedTotal + data.Tethering > 0 ? (double)data.Tethering / (data.NamedTotal + data.Tethering) * 100 : 0;
        page.Children.Add(Parts.PageHead("By App",
            $"{data.Apps.Count} apps · {Format.Bytes(data.NamedTotal)} attributed"
            + (data.Unattributed > 0 ? $" · {Format.Bytes(data.Unattributed)} unattributed ({Format.Percent(pct)})" : "")
            + (data.Tethering > 0 ? $" · {Format.Bytes(data.Tethering)} of tethering excluded ({Format.Percent(tetherPct)})" : "")));

        if (data.Apps.Count == 0) return Shell.NoData(ctx);

        // Onyx's ranking, each bar its two halves: download, then upload in a
        // tint of the app's own colour. A bar whose app has a page opens it.
        var shown = data.Apps.Where(a => !a.Hidden).Take(10).ToList();
        var scale = ByteScale.For(shown.Count == 0 ? 0 : shown.Max(a => a.Total));
        var top = shown.Select(a => new RankBar(a.Key, a.Name, scale.Of(a.Total),
            AppTheme.Hex(AppTheme.App(ctx.State.Colors, a.Name)), a.Detailed, (scale.Of(a.Received), scale.Of(a.Sent)))).ToList();
        var ranking = new StackPanel();
        ranking.Children.Add(new RankChart(top, scale.Bytes, scale.Tick, splitLabels: ("↓", "↑"), whole: "all named traffic",
            open: b => ctx.Navigate(new Route(PageKind.App, b.Id))));
        // Each bar is its app's own colour, so the legend shows the pair in a neutral one.
        ranking.Children.Add(Parts.DownUpLegend(OnyxTheme.SeriesOtherColor, OnyxTheme.Tint(OnyxTheme.SeriesOtherColor)));
        page.Children.Add(Ui.Panel("Top 10", null, null, ranking));
        // Table | Grid redraws this card alone; a sort, a toggle under the list
        // or a letter typed redraws the list alone. Neither re-queries.
        page.Children.Add(OnyxRedrawable.Of((redraw, rise) =>
        {
            var apps = new StackPanel();
            apps.Children.Add(ctx.State.AppsView == "grid" ? WithSort(SearchBox()) : SearchBox());
            apps.Children.Add(OnyxRedrawable.Of((list, listRise) =>
            {
                _refreshList = list;
                return List(data, rise && listRise);
            }));
            return Ui.Panel("Apps", null, ViewToggle(redraw), apps, rise);
        }));
        return page;
    }

    public UIElement? Search => _box;

    public bool FocusSearch()
    {
        if (_box is not { IsLoaded: true } box) return false;
        box.Focus(FocusState.Keyboard);
        box.SelectAll();
        return true;
    }

    /// <summary>
    /// The full-width search row at the top of the list: a magnifier, the
    /// field, and a clear button once something is typed. Typing redraws the
    /// list only, never the page, so the Top 10 stays and the field keeps the
    /// keyboard.
    /// </summary>
    private Grid SearchBox()
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 16) };
        var box = new TextBox
        {
            Text = _query,
            PlaceholderText = "Search apps",
            MinHeight = 0,
            Padding = new Thickness(36, 8, 38, 8),
            FontFamily = OnyxFonts.Sans,
            FontSize = OnyxText.Size(TextStyle.Small),
            CornerRadius = new CornerRadius(OnyxMetrics.RadiusSm),
            BorderThickness = new Thickness(1),
            Background = OnyxTheme.SurfaceInsetBrush,
            BorderBrush = OnyxTheme.BorderInputBrush,
            Foreground = OnyxTheme.TextBrush,
            PlaceholderForeground = OnyxTheme.TextFaintBrush,
            SelectionHighlightColor = OnyxTheme.AccentBrush,
            IsSpellCheckEnabled = false,
            IsTextPredictionEnabled = false,
        };
        foreach (var state in new[] { "", "PointerOver", "Focused" })
        {
            box.Resources[$"TextControlBackground{state}"] = OnyxTheme.SurfaceInsetBrush;
            box.Resources[$"TextControlForeground{state}"] = OnyxTheme.TextBrush;
            box.Resources[$"TextControlPlaceholderForeground{state}"] = OnyxTheme.TextFaintBrush;
            box.Resources[$"TextControlBorderBrush{state}"] = state == "Focused" ? OnyxTheme.AccentBrush : OnyxTheme.BorderInputBrush;
        }
        // WinUI thickens the bottom edge of a focused field; here the whole edge turns accent instead.
        box.Resources["TextControlBorderThemeThicknessFocused"] = new Thickness(1);
        // Its own clear button stands in for WinUI's, which shows only while focused.
        box.Resources["TextControlButtonForeground"] = OnyxTheme.TransparentBrush;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, "Search apps");
        row.Children.Add(box);

        row.Children.Add(new FontIcon
        {
            Glyph = "",
            FontSize = 14,
            Foreground = OnyxTheme.TextFaintBrush,
            Margin = new Thickness(13, 0, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        });

        var clear = new Button
        {
            Content = new FontIcon { Glyph = "", FontSize = 12, Foreground = OnyxTheme.TextDimBrush },
            Width = 28,
            Height = 28,
            Padding = new Thickness(0),
            MinWidth = 0,
            MinHeight = 0,
            Margin = new Thickness(0, 0, 5, 0),
            CornerRadius = new CornerRadius(6),
            Background = OnyxTheme.TransparentBrush,
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = _query.Length > 0 ? Visibility.Visible : Visibility.Collapsed,
        };
        clear.Resources["ButtonBackgroundPointerOver"] = OnyxTheme.HoverFillBrush;
        clear.Resources["ButtonBackgroundPressed"] = OnyxTheme.HoverFillBrush;
        Ui.SetTip(clear, "Clear search");
        OnyxCursor.Hand(clear);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(clear, "Clear search");
        clear.Click += (_, _) =>
        {
            box.Text = "";
            box.Focus(FocusState.Programmatic);
        };
        row.Children.Add(clear);

        box.TextChanged += (_, _) =>
        {
            if (box.Text == _query) return;
            _query = box.Text;
            clear.Visibility = _query.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            _refreshList?.Invoke();
        };
        // Esc empties the field first, then leaves it.
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != global::Windows.System.VirtualKey.Escape) return;
            e.Handled = true;
            if (box.Text.Length > 0) box.Text = "";
            else Blur(box);
        };
        box.GotFocus += (s, _) => { if (ReferenceEquals(s, _box)) _searchFocused = true; };
        box.LostFocus += (s, _) => { if (ReferenceEquals(s, _box)) _searchFocused = false; };
        // A rebuild while typing (a save landing, Table | Grid) hands the keyboard to the new field.
        if (_searchFocused)
            box.Loaded += (_, _) =>
            {
                box.Focus(FocusState.Programmatic);
                box.SelectionStart = box.Text.Length;
            };
        _box = box;
        return row;
    }

    /// <summary>
    /// Takes the keyboard out of the field. Nothing on the page around it takes
    /// focus, so the page's scroller does, which leaves the arrow keys scrolling.
    /// </summary>
    private static void Blur(DependencyObject from)
    {
        for (var d = VisualTreeHelper.GetParent(from); d is not null; d = VisualTreeHelper.GetParent(d))
        {
            if (d is not ScrollViewer scroller) continue;
            scroller.IsTabStop = true;
            scroller.UseSystemFocusVisuals = false;
            scroller.Focus(FocusState.Programmatic);
            return;
        }
    }

    // The table's columns, in its order: what either view can be sorted by.
    private static readonly (string Key, string Label)[] Sorts = [("name", "App"), ("sent", "Sent"), ("received", "Received"), ("total", "Total"), ("rows", "Records")];

    /// <summary>
    /// The grid's stand-in for the table's headers, right of the search: what
    /// to sort by, and a button that turns the order round. Both views share
    /// the one order, so switching between them keeps it.
    /// </summary>
    private Grid WithSort(Grid search)
    {
        var row = new Grid { ColumnSpacing = 10, Margin = search.Margin };
        search.Margin = new Thickness(0);
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(search);

        var turn = Ui.Button("", padding: new Thickness(12, 0, 12, 0));
        turn.VerticalAlignment = VerticalAlignment.Stretch;
        void Mark()
        {
            turn.Content = Ui.Text(_asc ? "↑" : "↓", TextStyle.Small, 600, selectable: false);
            var says = (_sort == "name", _asc) switch
            {
                (true, true) => "A to Z",
                (true, false) => "Z to A",
                (false, true) => "Smallest first",
                _ => "Largest first",
            };
            Ui.SetTip(turn, says);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(turn, $"Order: {says}");
        }
        Mark();
        turn.Click += (_, _) =>
        {
            _asc = !_asc;
            Mark();
            _refreshList?.Invoke();
        };

        var box = new OnyxPicker("Sort by", [.. Sorts.Select(s => s.Label)], Array.FindIndex(Sorts, s => s.Key == _sort), i =>
        {
            _sort = Sorts[i].Key;
            _asc = _sort == "name";
            Mark();
            _refreshList?.Invoke();
        }) { VerticalAlignment = VerticalAlignment.Stretch };
        Ui.SetTip(box, "Sort by");
        Microsoft.UI.Xaml.Controls.Grid.SetColumn(box, 1);
        Microsoft.UI.Xaml.Controls.Grid.SetColumn(turn, 2);
        row.Children.Add(box);
        row.Children.Add(turn);
        return row;
    }

    /// <summary>Table or Grid, remembered with the app's preferences.</summary>
    private Border ViewToggle(Action redraw) =>
        OnyxSwitch.Of([("table", "Table", "", "Show apps as a table"), ("grid", "Grid", "", "Show apps as a grid")], ctx.State.AppsView, view =>
        {
            ctx.State.AppsView = view;
            redraw();
        });

    /// <summary>
    /// The list, then the buttons that open more of it. A button changes only
    /// what it opens or closes: the rows already there stay as they are, and
    /// the hidden apps open below the buttons.
    /// </summary>
    private StackPanel List(ByAppData data, bool rise)
    {
        // What an app may be merged into: every other app, as shown.
        var candidates = data.Apps.Select(a => (a.Key, a.Name, a.BaseName)).ToList();
        var body = new StackPanel();
        // A search looks through EVERY app, the folded tail and the hidden ones
        // included: the folding shortens a list read top to bottom, and someone
        // typing a name already knows which app they want. The buttons step
        // aside meanwhile, and come back as they were.
        var words = AppSearch.Words(_query);
        if (words.Length > 0)
        {
            var found = Ordered(data.Apps.Where(a => AppSearch.Matches(AppSearch.Text(a.Name, a.BaseName, a.Key), words)));
            if (found.Count == 0)
            {
                body.Children.Add(Ui.Text($"No app matches “{_query.Trim()}”", TextStyle.Small, 400, OnyxTheme.TextDimBrush));
                return body;
            }
            var (results, fill) = Rows(null, found.Count, candidates);
            fill(found.Where(a => !a.Hidden).ToList(), found.Where(a => a.Hidden).ToList(), Entry.None);
            body.Children.Add(results);
            return body;
        }

        // Hidden apps after all the others whatever the sort (rulebook: ui,
        // "Hide, do not delete").
        var shown = Ordered(data.Apps.Where(a => !a.Hidden));
        var hidden = Ordered(data.Apps.Where(a => a.Hidden));
        var small = shown.Where(a => !a.Detailed).ToList();
        var more = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        var all = small.Count > 0 ? new Disclosure(Ui.Chip("", false)) : null;
        var tuck = hidden.Count > 0 ? new Disclosure(Ui.Chip("", false)) : null;
        var note = Ui.Text("", TextStyle.Small, 400, OnyxTheme.TextDimBrush);
        note.VerticalAlignment = VerticalAlignment.Center;
        if (all is not null)
        {
            more.Children.Add(all.Button);
            more.Children.Add(note);
        }
        if (tuck is not null) more.Children.Add(tuck.Button);

        var (list, place) = Rows(all is null && tuck is null ? null : more, data.Apps.Count, candidates);
        void Draw(Entry entry)
        {
            all?.Set(_expanded ? $"Show only the {shown.Count - small.Count} with detail pages" : $"Show all {shown.Count} apps", _expanded);
            note.Text = _expanded ? $"{small.Count} of these have too little activity for a detail page." : $"{small.Count} more moved too little to be worth a page.";
            tuck?.Set(_showHidden ? $"Leave out the {hidden.Count} hidden" : $"Show {hidden.Count} hidden", _showHidden);
            more.Margin = new Thickness(0, 18, 0, _showHidden && hidden.Count > 0 ? 18 : 0);
            place(_expanded ? shown : shown.Where(a => a.Detailed).ToList(), _showHidden ? hidden : [], entry);
        }
        if (all is not null) all.Button.Click += (_, _) =>
        {
            _expanded = !_expanded;
            Draw(Entry.Reveal);
        };
        if (tuck is not null) tuck.Button.Click += (_, _) =>
        {
            _showHidden = !_showHidden;
            Draw(Entry.Reveal);
        };
        Draw(rise ? Entry.Rise : Entry.None);
        body.Children.Add(list);
        return body;
    }

    /// <summary>How rows new to the list come in: at once, with the page, or opened by a click.</summary>
    private enum Entry { None, Rise, Reveal }

    /// <summary>Draws the apps above the buttons and those below them, keeping every row that was already there.</summary>
    private delegate void Place(List<AppRow> apps, List<AppRow> hidden, Entry entry);

    private List<AppRow> Ordered(IEnumerable<AppRow> apps)
    {
        IEnumerable<AppRow> ordered = _sort switch
        {
            "name" => apps.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase),
            "sent" => apps.OrderBy(a => a.Sent),
            "received" => apps.OrderBy(a => a.Received),
            "rows" => apps.OrderBy(a => a.Rows),
            _ => apps.OrderBy(a => a.Total),
        };
        return (_asc ? ordered : ordered.Reverse()).ToList();
    }

    private (UIElement View, Place Place) Rows(FrameworkElement? buttons, int count, IReadOnlyList<(string Key, string Name, string Base)> candidates) =>
        ctx.State.AppsView == "grid" ? Grid(buttons, count, candidates) : Table(buttons, candidates);

    private (UIElement View, Place Place) Table(FrameworkElement? buttons, IReadOnlyList<(string Key, string Name, string Base)> candidates)
    {
        Controls.Column Sortable(string header, string key, bool left = false, double? width = null, bool optional = false) =>
            new(header, Width: width, Left: left, OnSort: () =>
            {
                if (_sort == key) _asc = !_asc;
                else
                {
                    _sort = key;
                    _asc = key == "name";
                }
                _refreshList?.Invoke();
            }, SortMark: _sort == key ? (_asc ? "↑" : "↓") : null, Optional: optional);

        var table = new DataTable([
            Sortable("App", "name", left: true),
            Sortable("Sent", "sent"),
            Sortable("Received", "received"),
            Sortable("Total", "total"),
            Sortable("Records", "rows", optional: true),
        ]) { RowPadding = 12 };

        var made = new Dictionary<string, DataTable.Row>();
        var present = new HashSet<string>();
        var band = buttons is null ? null : table.AddBand(buttons);
        return (table.Build(), (apps, hidden, entry) =>
        {
            DataTable.Row Of(AppRow a) => made.TryGetValue(a.Key, out var row) ? row : made[a.Key] = TableRow(table, a, candidates);
            List<DataTable.Row> rows = [.. apps.Select(Of)];
            if (band is not null) rows.Add(band);
            rows.AddRange(hidden.Select(Of));
            table.Place(rows);
            if (entry == Entry.Reveal)
                foreach (var a in apps.Concat(hidden).Where(a => !present.Contains(a.Key)))
                    foreach (var part in made[a.Key].Parts) Ui.Reveal(part);
            present = [.. apps.Concat(hidden).Select(a => a.Key)];
        });
    }

    private DataTable.Row TableRow(DataTable table, AppRow a, IReadOnlyList<(string Key, string Name, string Base)> candidates)
    {
        var (name, hover) = AppActions.NameCell(ctx, a.Key, a.Name, a.BaseName, a.Detailed, hidden: a.Hidden, candidates: candidates);
        if (a.Hidden) name.Opacity = 0.6;
        return table.AddRow([
            name,
            DataTable.Cell(Format.Bytes(a.Sent)),
            DataTable.Cell(Format.Bytes(a.Received)),
            DataTable.Cell(Format.Bytes(a.Total), weight: 600),
            DataTable.Cell(Format.Count(a.Rows), OnyxTheme.TextFaintBrush),
        ], onOpen: a.Detailed ? () => ctx.Navigate(new Route(PageKind.App, a.Key)) : null, onHover: hover);
    }

    /// <param name="count">Every app the list can show. Both parts take their column count from it, so opening the hidden ones resizes nothing.</param>
    private (UIElement View, Place Place) Grid(FrameworkElement? buttons, int count, IReadOnlyList<(string Key, string Name, string Base)> candidates)
    {
        var made = new Dictionary<string, Border>();
        var main = Parts.Grid(205);
        var below = Parts.Grid(205);
        main.MinTracks = below.MinTracks = count;
        var view = new StackPanel();
        view.Children.Add(main);
        if (buttons is not null) view.Children.Add(buttons);
        view.Children.Add(below);

        void Sync(FitGrid grid, List<AppRow> apps, Entry entry)
        {
            var cards = apps.Select(a => made.TryGetValue(a.Key, out var card) ? card : made[a.Key] = GridCard(a, candidates)).ToList();
            foreach (var gone in grid.Children.Except(cards).ToList()) grid.Children.Remove(gone);
            for (var i = 0; i < cards.Count; i++)
            {
                // Both are in the one order, so a card not yet here belongs at this place.
                if (i < grid.Children.Count && ReferenceEquals(grid.Children[i], cards[i])) continue;
                grid.Children.Insert(i, cards[i]);
                if (entry == Entry.Reveal) Ui.Reveal(cards[i]);
                // A rise ends at full opacity, which would undo a hidden card's dimming.
                else if (entry == Entry.Rise && !apps[i].Hidden) Ui.Rise(cards[i], Math.Min(i * 22, 360));
            }
            grid.Visibility = cards.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        return (view, (apps, hidden, entry) =>
        {
            Sync(main, apps, entry);
            Sync(below, hidden, entry);
            // The buttons keep their own distance; without them the parts keep the grid's.
            below.Margin = new Thickness(0, buttons is null && apps.Count > 0 ? 18.4 : 0, 0, 0);
        });
    }

    private Border GridCard(AppRow a, IReadOnlyList<(string Key, string Name, string Base)> candidates)
    {
        var state = ctx.State;
        var stack = new StackPanel();
        var top = new Grid { Margin = new Thickness(0, 0, 0, 13) };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var mark = AppIconView.Create(a.Name, state.Colors, state.Icons, 52);
        mark.HorizontalAlignment = HorizontalAlignment.Left;
        top.Children.Add(mark);
        var menu = AppActions.Menu(ctx, a.Key, a.Name, a.BaseName, a.Hidden, candidates);
        menu.VerticalAlignment = VerticalAlignment.Top;
        Microsoft.UI.Xaml.Controls.Grid.SetColumn(menu, 1);
        top.Children.Add(menu);
        stack.Children.Add(top);

        var title = Ui.Text(a.Name, TextStyle.Body, 600, selectable: false);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        Ui.SetTip(title, a.Detailed ? $"{a.Name} - open detail" : $"{a.Name} - too little activity for a detail page");
        stack.Children.Add(title);
        if (a.Hidden)
        {
            var badge = Ui.Badge("hidden", padding: new Thickness(7, 1.5, 7, 2));
            badge.HorizontalAlignment = HorizontalAlignment.Left;
            badge.Margin = new Thickness(0, 6, 0, 0);
            stack.Children.Add(badge);
        }
        var total = Ui.Text(Format.Bytes(a.Total), TextStyle.H2, 650, OnyxTheme.TextBrush, -0.02, numeric: true);
        total.Margin = new Thickness(0, 11, 0, 0);
        stack.Children.Add(total);
        var io = Parts.Io(a.Sent, a.Received);
        io.Margin = new Thickness(0, 2, 0, 0);
        stack.Children.Add(io);
        stack.Children.Add(Ui.Text($"{a.Days} active {(a.Days == 1 ? "day" : "days")}", TextStyle.Caption, 400, OnyxTheme.TextFaintBrush));

        var card = new Border
        {
            Background = OnyxTheme.SurfaceInsetBrush,
            BorderBrush = OnyxTheme.BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(Ui.RadiusSmall),
            Padding = new Thickness(18, 17, 18, 16),
            Child = stack,
            Opacity = a.Hidden ? 0.6 : 1,
        };
        // Its ground is the inset shade, which a skeleton would take for content.
        Skeleton.Card(card);
        Ui.HoverLift(card, 3);
        card.PointerEntered += (_, _) =>
        {
            card.Background = OnyxTheme.SurfaceBrush;
            if (a.Detailed) card.BorderBrush = OnyxTheme.AccentGlowBrush;
            menu.Opacity = 1;
            if (a.Hidden) card.Opacity = 1;
        };
        card.PointerExited += (_, _) =>
        {
            card.Background = OnyxTheme.SurfaceInsetBrush;
            if (menu.FocusState == FocusState.Unfocused) menu.Opacity = 0;
            if (a.Hidden) card.Opacity = 0.6;
        };
        if (a.Detailed)
        {
            OnyxCursor.Hand(card);
            card.Tapped += (_, e) =>
            {
                if (Ui.FromButton(e.OriginalSource as DependencyObject, card)) return;
                ctx.Navigate(new Route(PageKind.App, a.Key));
            };
        }
        AppActions.AcceptLogoDrop(ctx, card, a.Name);
        return card;
    }
}
