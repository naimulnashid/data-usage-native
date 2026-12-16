using DataUsage.App.Charting;
using DataUsage.App.Controls;
using DataUsage.App.Theme;
using DataUsage.Core.Query;
using DataUsage.Core.View;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace DataUsage.App.Views;

/// <summary>Pieces more than one page draws.</summary>
public static class Parts
{
    /// <summary>
    /// A segmented switch in a card's head: By App's Table | Grid. One pill
    /// outline holds the options, a thin rule between them; the active one is
    /// named in the accent, semibold, with no fill behind it (the owner,
    /// 2026-12-16: filled chips read as two independent buttons, not one toggle).
    /// </summary>
    public static Border Switch(IReadOnlyList<(string Key, string Label, string Glyph, string Name)> options, string current, Action<string> changed)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        for (var i = 0; i < options.Count; i++)
        {
            var (key, label, glyph, name) = options[i];
            if (i > 0)
                row.Children.Add(new Border { Width = 1, Height = 18, Background = OnyxTheme.BorderBrush, VerticalAlignment = VerticalAlignment.Center });
            var active = current == key;
            var ink = active ? OnyxTheme.AccentBrightBrush : OnyxTheme.TextDimBrush;
            var icon = new FontIcon { Glyph = glyph, FontSize = 13, Foreground = ink, VerticalAlignment = VerticalAlignment.Center };
            var text = Ui.Text(label, TextStyle.Small, active ? 600 : 500, ink, selectable: false);
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
            content.Children.Add(icon);
            content.Children.Add(text);
            var option = new Button
            {
                Content = content,
                Padding = new Thickness(12, 4, 12, 4),
                MinWidth = 0,
                MinHeight = 0,
                Background = OnyxTheme.TransparentBrush,
                BorderThickness = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            Pill(option);
            foreach (var state in new[] { "PointerOver", "Pressed" })
            {
                option.Resources[$"ButtonBackground{state}"] = OnyxTheme.TransparentBrush;
                option.Resources[$"ButtonBorderBrush{state}"] = OnyxTheme.TransparentBrush;
            }
            if (!active)
            {
                option.PointerEntered += (_, _) => icon.Foreground = text.Foreground = OnyxTheme.TextBrush;
                option.PointerExited += (_, _) => icon.Foreground = text.Foreground = OnyxTheme.TextDimBrush;
            }
            AutomationProperties.SetName(option, name);
            option.Click += (_, _) =>
            {
                if (key != current) changed(key);
            };
            row.Children.Add(option);
        }
        var outline = new Border
        {
            Child = row,
            BorderBrush = OnyxTheme.BorderStrongBrush,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Pill(outline);
        return outline;
    }

    /// <summary>
    /// Onyx's pill radius: CSS clamps 999px to half the height, WinUI draws an
    /// ellipse, so the radius follows the element's own height.
    /// </summary>
    private static void Pill(Control c) => c.SizeChanged += (_, e) => c.CornerRadius = new CornerRadius(e.NewSize.Height / 2);

    private static void Pill(Border b) => b.SizeChanged += (_, e) => b.CornerRadius = new CornerRadius(e.NewSize.Height / 2);

    /// <summary>
    /// A card that redraws on its own. <paramref name="build"/> makes the card
    /// from the page's loaded data, given the action that redraws it and
    /// whether to rise; a control inside it calls that action, and only this
    /// card is rebuilt, without its rise or a fresh query. The control that
    /// had the keyboard gets it back (matched by its name).
    /// </summary>
    /// <remarks><c>ctx.Redraw()</c> re-queries and rebuilds the whole page,
    /// every card rising again, which is too much for a switch or a letter
    /// typed into By App's search.</remarks>
    public static Border Redrawable(Func<Action, bool, UIElement> build)
    {
        var host = new Border();
        void Redraw()
        {
            var focused = host.XamlRoot is { } root ? FocusManager.GetFocusedElement(root) as DependencyObject : null;
            var name = focused is not null && Within(focused, host) ? AutomationProperties.GetName(focused) : null;
            // Back the same way it came, so a click leaves no keyboard focus ring.
            var how = focused is Control { FocusState: not FocusState.Unfocused } had ? had.FocusState : FocusState.Programmatic;
            var card = build(Redraw, false);
            host.Child = card;
            if (string.IsNullOrEmpty(name) || card is not FrameworkElement fe) return;
            fe.Loaded += (_, _) =>
            {
                if (Find(fe, name) is Control c) c.Focus(how);
            };
        }
        host.Child = build(Redraw, true);
        return host;
    }

    private static bool Within(DependencyObject d, DependencyObject ancestor)
    {
        for (var x = d; x is not null; x = VisualTreeHelper.GetParent(x))
            if (x == ancestor) return true;
        return false;
    }

    private static DependencyObject? Find(DependencyObject root, string name)
    {
        if (AutomationProperties.GetName(root) == name) return root;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (Find(VisualTreeHelper.GetChild(root, i), name) is { } hit) return hit;
        return null;
    }

    /// <summary>The page's h1 and the line under it.</summary>
    /// <param name="aside">The right end of the sub line: an overview's span of history held.</param>
    public static StackPanel PageHead(string title, string? sub, UIElement? before = null, UIElement? after = null, UIElement? titleExtra = null, string? aside = null)
    {
        var head = new StackPanel { Margin = new Thickness(0, 0, 0, 35) };
        if (before is not null) head.Children.Add(before);
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        if (titleExtra is not null) titleRow.Children.Add(titleExtra);
        var h1 = Ui.Text(title, TextStyle.H1, 600, spacing: -0.02);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(h1, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level1);
        titleRow.Children.Add(h1);
        head.Children.Add(titleRow);
        if (sub is not null)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 11, Margin = new Thickness(0, 6, 0, 0) };
            line.Children.Add(Ui.Text(sub, TextStyle.Small, 400, OnyxTheme.TextDimBrush, wrap: true));
            if (after is not null) line.Children.Add(after);
            if (aside is null)
            {
                head.Children.Add(line);
            }
            else
            {
                // Freshness on the left, the span of history on the right.
                var row = new Microsoft.UI.Xaml.Controls.Grid { ColumnSpacing = 24 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(line);
                var right = Ui.Text(aside, TextStyle.Small, 400, OnyxTheme.TextDimBrush);
                right.Margin = new Thickness(0, 6, 0, 0);
                right.VerticalAlignment = VerticalAlignment.Top;
                Microsoft.UI.Xaml.Controls.Grid.SetColumn(right, 1);
                row.Children.Add(right);
                head.Children.Add(row);
            }
        }
        return head;
    }

    /// <summary>The small uppercase label over a figure.</summary>
    public static TextBlock StatLabel(string text)
    {
        var label = Ui.Caps(text);
        label.IsTextSelectionEnabled = false;
        return label;
    }

    /// <summary>
    /// A byte figure with its unit set smaller - "685 GB" - counting up to
    /// its value, in the stat style; the unit is a fraction of the figure.
    /// </summary>
    public static StackPanel BytesValue(long bytes, Brush? brush = null)
    {
        var size = OnyxText.Size(TextStyle.Stat);
        var (_, unit) = Format.SplitBytes(bytes);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = size * 0.14 };
        var value = Ui.Text("", TextStyle.Stat, 650, brush ?? OnyxTheme.TextBrush, -0.035, numeric: true);
        // Count up in the final unit, so "685" never passes through "685 MB".
        var divisor = Math.Pow(1024, Array.IndexOf(new[] { "B", "KB", "MB", "GB", "TB", "PB" }, unit));
        var decimals = Format.SplitBytes(bytes).Value.Contains('.') ? Format.SplitBytes(bytes).Value.Split('.')[1].Length : 0;
        CountUp.Apply(value, bytes / divisor, v => v.ToString("F" + decimals, System.Globalization.CultureInfo.InvariantCulture));
        row.Children.Add(value);
        var unitText = Ui.Text(unit, TextStyle.Stat, 600, OnyxTheme.TextDimBrush);
        unitText.FontSize = size * 0.42;
        unitText.VerticalAlignment = VerticalAlignment.Bottom;
        unitText.Margin = new Thickness(0, 0, 0, size * 0.14);
        row.Children.Add(unitText);
        return row;
    }

    /// <summary>
    /// One score card. All carry sent and received: the split IS the shape of
    /// a machine that seeds or uploads.
    /// </summary>
    public static Border StatCard(string label, Totals totals, bool accent = false, int delay = 0)
    {
        var stack = new StackPanel();
        stack.Children.Add(StatLabel(label));
        var value = BytesValue(totals.Total, accent ? OnyxTheme.AccentBrightBrush : null);
        value.Margin = new Thickness(0, 8, 0, 0);
        stack.Children.Add(value);
        stack.Children.Add(Io(totals.Sent, totals.Received));
        var card = Ui.Card(stack, new Thickness(25.6), hover: true);
        Ui.Rise(card, delay);
        return card;
    }

    /// <summary>"↑ 120 GB  ↓ 565 GB".</summary>
    public static StackPanel Io(long sent, long received)
    {
        var io = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Margin = new Thickness(0, 7, 0, 0) };
        var up = Ui.Text($"↑ {Format.Bytes(sent)}", TextStyle.Small, 400, OnyxTheme.TextDimBrush, numeric: true);
        Ui.SetTip(up, "Uploaded");
        var down = Ui.Text($"↓ {Format.Bytes(received)}", TextStyle.Small, 400, OnyxTheme.TextDimBrush, numeric: true);
        Ui.SetTip(down, "Downloaded");
        io.Children.Add(up);
        io.Children.Add(down);
        return io;
    }

    /// <summary>A figure card: label, a value, a line under it (Sync Status, app detail).</summary>
    public static Border FigureCard(string label, UIElement value, string? sub, int delay = 0)
    {
        var stack = new StackPanel();
        stack.Children.Add(StatLabel(label));
        if (value is FrameworkElement fe) fe.Margin = new Thickness(0, 8, 0, 0);
        stack.Children.Add(value);
        if (sub is not null)
        {
            var s = Ui.Text(sub, TextStyle.Small, 400, OnyxTheme.TextDimBrush, wrap: true);
            s.Margin = new Thickness(0, 6, 0, 0);
            stack.Children.Add(s);
        }
        var card = Ui.Card(stack, new Thickness(25.6), hover: true);
        Ui.Rise(card, delay);
        return card;
    }

    /// <summary>
    /// The right-aligned callout in a card head: "HEAVIEST DAY  Jul 6" over the
    /// figure in the accent.
    /// </summary>
    public static StackPanel Callout(string label, string date, string value)
    {
        var box = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9, HorizontalAlignment = HorizontalAlignment.Right };
        var l = Ui.Caps(label);
        l.VerticalAlignment = VerticalAlignment.Bottom;
        head.Children.Add(l);
        head.Children.Add(Ui.Text(date, TextStyle.Small, 500, OnyxTheme.TextDimBrush));
        box.Children.Add(head);
        var v = Ui.Text(value, TextStyle.H2, 650, OnyxTheme.AccentBrightBrush, -0.02, numeric: true);
        v.HorizontalAlignment = HorizontalAlignment.Right;
        box.Children.Add(v);
        return box;
    }

    public static FitGrid Grid(double min, params UIElement[] children)
    {
        var grid = FitGrid.AutoFit(min, 18.4);
        foreach (var c in children) grid.Children.Add(c);
        return grid;
    }

    /// <summary>A red-bordered alert, for a genuinely failing collector.</summary>
    public static Border Alert(string title, string body, string? detail = null)
    {
        var stack = new StackPanel();
        stack.Children.Add(Ui.Text(title, TextStyle.H2, 600, OnyxTheme.DangerBrush));
        var b = Ui.Text(body, TextStyle.Small, 400, OnyxTheme.TextBrush, wrap: true);
        b.Margin = new Thickness(0, 6, 0, 0);
        stack.Children.Add(b);
        if (detail is not null)
        {
            var d = Ui.Paragraph(detail, OnyxTheme.TextDimBrush);
            d.Margin = new Thickness(0, 9, 0, 0);
            stack.Children.Add(d);
        }
        var alert = new Border
        {
            Padding = new Thickness(21, 18, 21, 18),
            CornerRadius = new CornerRadius(Ui.Radius),
            BorderBrush = OnyxTheme.DangerBrush,
            BorderThickness = new Thickness(1),
            Background = OnyxTheme.DangerDimBrush,
            Margin = new Thickness(0, 0, 0, 18.4),
            Child = stack,
        };
        Ui.Rise(alert);
        return alert;
    }

    /// <summary>The centred "nothing here" message, with an optional action.</summary>
    public static StackPanel Empty(string title, string body, UIElement? action = null, string? code = null)
    {
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Padding = new Thickness(16, 64, 16, 64), MaxWidth = 620 };
        var h = Ui.Text(title, TextStyle.H1, 600, spacing: -0.02);
        h.HorizontalAlignment = HorizontalAlignment.Center;
        stack.Children.Add(h);
        var p = Ui.Text(body, TextStyle.Body, 400, OnyxTheme.TextDimBrush, wrap: true);
        p.TextAlignment = TextAlignment.Center;
        p.Margin = new Thickness(0, 13, 0, 22);
        stack.Children.Add(p);
        if (code is not null)
        {
            var pre = new Border
            {
                Background = OnyxTheme.SurfaceBrush,
                BorderBrush = OnyxTheme.BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(Ui.RadiusSmall),
                Padding = new Thickness(18, 14, 18, 14),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 22),
                Child = Ui.Mono(code),
            };
            stack.Children.Add(pre);
        }
        if (action is FrameworkElement a)
        {
            a.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(a);
        }
        return stack;
    }

    /// <summary>A mono cell (dates in the run table, raw SRUM identities).</summary>
    public static TextBlock MonoCell(string text, Brush? brush = null) => Ui.Mono(text, brush ?? OnyxTheme.TextBrush);

    /// <summary>A tooltip's two halves of a figure: "↓ 1.2 GB" over "↑ 80 MB", each with its swatch.</summary>
    public static List<TooltipRow> DownUpRows(long received, long sent) =>
    [
        new("↓", Format.Bytes(received), Swatch: AppTheme.Down),
        new("↑", Format.Bytes(sent), Swatch: AppTheme.Up),
    ];

    /// <summary>
    /// "By day of week" beside "By month", half width each (Onyx rulebook:
    /// components, "Charts"): the pair for a page that already has "Hour of
    /// day", as on the web dashboard. Both are AVERAGES over collected days,
    /// never totals: a day never collected (null) is left out, a collected
    /// quiet day counts. The weekday card carries the usual range; the month
    /// card is always the last twelve months, with its busiest in the head.
    /// </summary>
    public static Microsoft.UI.Xaml.Controls.Grid Rhythm(IReadOnlyList<DailyPoint> daily, int range, Action<int> changed)
    {
        // Each chart's values in the unit of its own tallest column, so its ticks are round.
        static List<DayPoint> In(ByteScale s, IEnumerable<DayPoint> days) => [.. days.Select(d => d with { Value = d.Value is { } v ? s.Of(v) : null })];
        var all = daily.Select(d => new DayPoint(d.Date, d.Total)).ToList();
        var week = all.TakeLast(range == Scope.AllDays ? all.Count : Math.Min(range, all.Count)).ToList();
        var weekScale = ByteScale.For(Charts.WeekdayAverages(week).Columns.Max(c => c.Average ?? 0));
        var yearScale = ByteScale.For(Charts.MonthAverages(all).Columns.Max(c => c.Average ?? 0));

        var weekday = Ui.Panel("By day of week", "Average day", RangeBox(range, changed, "By day of week range"),
            WeekdayChart.Create(In(weekScale, week), weekScale.Bytes, weekScale.Tick), rise: false);
        var year = Charts.MonthAverages(all);
        var busiest = year.Enough && year.Busiest is { } b ? Callout("Busiest month", b.Title[..b.Title.IndexOf(' ')], Format.Bytes(b.Average!.Value)) : null;
        var month = Ui.Panel("By month", "Average day, last 12 months", busiest,
            MonthChart.Create(In(yearScale, all), yearScale.Bytes, yearScale.Tick), rise: false);
        Ui.Rise(weekday);
        Ui.Rise(month, 60);

        var grid = new Microsoft.UI.Xaml.Controls.Grid { ColumnSpacing = 18.4 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(weekday);
        Microsoft.UI.Xaml.Controls.Grid.SetColumn(month, 1);
        grid.Children.Add(month);
        return grid;
    }

    /// <summary>
    /// A chart's own range, 7d / 30d / 90d / All, in its panel's head: the web
    /// dashboard's RangeMenu. It replaced the top bar's chips (0.3.0), which
    /// scoped every page; only the daily charts carry one.
    /// </summary>
    public static StackPanel RangeBox(int days, Action<int> changed, string label)
    {
        var box = new ComboBox { FontFamily = OnyxFonts.Sans, FontSize = OnyxText.Size(TextStyle.Small), MinWidth = 86, VerticalAlignment = VerticalAlignment.Center };
        foreach (var d in Scope.Ranges) box.Items.Add(new Scope(d).Label);
        box.SelectedIndex = Math.Max(0, Array.IndexOf(Scope.Ranges, days));
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex >= 0 && Scope.Ranges[box.SelectedIndex] != days) changed(Scope.Ranges[box.SelectedIndex]);
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, label);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Top };
        var icon = new FontIcon { Glyph = "\uE787", FontSize = 14, Foreground = OnyxTheme.TextDimBrush, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(icon);
        row.Children.Add(box);
        return row;
    }

    /// <summary>The kind of link as a Segoe Fluent mark: what the colour squares used to stand in for.</summary>
    public static string LinkGlyph(LinkKind kind) => kind switch
    {
        LinkKind.Wifi => "\uE701",
        LinkKind.Wired => "\uE839",
        LinkKind.Mobile => "\uE86F",
        _ => "\uE774",
    };
}
