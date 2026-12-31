using DataUsage.App.Charting;
using DataUsage.App.Controls;
using DataUsage.App.Theme;
using DataUsage.Core.Query;
using DataUsage.Core.View;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace DataUsage.App.Views;

/// <summary>Pieces more than one page draws.</summary>
public static class Parts
{
    /// <summary>The page's h1 and the line under it.</summary>
    /// <param name="aside">The right end of the sub line: an overview's span of history held.</param>
    public static StackPanel PageHead(string title, string? sub, UIElement? after = null, string? aside = null)
    {
        var head = new StackPanel { Margin = new Thickness(0, 0, 0, 35) };
        var h1 = Ui.Text(title, TextStyle.H1, 600, spacing: -0.02);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(h1, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level1);
        head.Children.Add(Ui.NameRow(null, h1, 0));
        if (sub is not null)
        {
            // The line wraps when it runs out of room, so nothing in it is lost.
            var line = Ui.NameRow(null, Ui.Text(sub, TextStyle.Small, 400, OnyxTheme.TextDimBrush, wrap: true), 11, after);
            line.Margin = new Thickness(0, 6, 0, 0);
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

    /// <summary>
    /// A page under another one, headed in one row so its figures start high:
    /// back, mark, name, the line about it, and the menu at the right end.
    /// </summary>
    /// <remarks>
    /// Out of room, the line gives way first, then the name; each ends in an
    /// ellipsis and shows itself whole on hover. The name's column is Auto,
    /// which measures it at infinite width, so its limit is set from the row.
    /// </remarks>
    public static Microsoft.UI.Xaml.Controls.Grid SubpageHead(string backTo, Action goBack, string title, string? sub = null, UIElement? mark = null, UIElement? menu = null)
    {
        // A ground, so a logo can be dropped anywhere along the row.
        var row = new Microsoft.UI.Xaml.Controls.Grid { ColumnSpacing = 12, Margin = new Thickness(0, 0, 0, 24), Background = OnyxTheme.TransparentBrush };
        void Add(UIElement? part, GridLength width)
        {
            if (part is null) return;
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            Microsoft.UI.Xaml.Controls.Grid.SetColumn((FrameworkElement)part, row.ColumnDefinitions.Count - 1);
            row.Children.Add(part);
        }
        var h1 = Ui.Text(title, TextStyle.H1, 600, spacing: -0.02);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(h1, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level1);
        var name = Ui.NameRow(null, h1, 0);
        name.VerticalAlignment = VerticalAlignment.Center;
        var line = Ui.NameRow(null, Ui.Text(sub ?? "", TextStyle.Small, 400, OnyxTheme.TextDimBrush), 0);
        line.VerticalAlignment = VerticalAlignment.Center;
        // On the name's baseline rather than its middle.
        line.Margin = new Thickness(4, 13, 0, 0);
        Add(BackButton(backTo, goBack), GridLength.Auto);
        Add(mark, GridLength.Auto);
        Add(name, GridLength.Auto);
        Add(line, new GridLength(1, GridUnitType.Star));
        // Its dots, like the arrow, line up with the cards and not its unseen edge.
        if (menu is FrameworkElement dots) dots.Margin = new Thickness(0, 0, -5, 0);
        Add(menu, GridLength.Auto);
        row.SizeChanged += (_, e) =>
        {
            var others = row.Children.Where(c => c != name && c != line).Sum(c => c.DesiredSize.Width);
            var gaps = row.ColumnSpacing * (row.ColumnDefinitions.Count - 1);
            h1.MaxWidth = Math.Max(80, e.NewSize.Width - others - gaps - (sub is null ? 0 : 120));
        };
        return row;
    }

    /// <summary>The arrow back to the page above; where it goes is its tooltip.</summary>
    public static Button BackButton(string to, Action go)
    {
        var button = new Button
        {
            Content = new FontIcon { Glyph = "\uE72B", FontSize = 16, Foreground = OnyxTheme.TextDimBrush },
            Padding = new Thickness(8),
            // The arrow, not the button's unseen edge, lines up with the cards.
            Margin = new Thickness(-8, 0, 0, 0),
            MinWidth = 0,
            MinHeight = 0,
            Background = OnyxTheme.TransparentBrush,
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };
        button.Resources["ButtonBackgroundPointerOver"] = OnyxTheme.HoverFillBrush;
        button.Resources["ButtonBackgroundPressed"] = OnyxTheme.HoverFillBrush;
        ToolTipService.SetToolTip(button, Ui.TipContent(to));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, $"Back to {to}");
        button.Click += (_, _) => go();
        OnyxCursor.Hand(button);
        return button;
    }

    /// <summary>
    /// The small uppercase label over a figure, behind its icon: one of
    /// <see cref="LineIcon"/>'s, the same one for the same meaning everywhere.
    /// </summary>
    public static Microsoft.UI.Xaml.Controls.Grid StatLabel(string icon, string text)
    {
        var label = Ui.Caps(text);
        label.IsTextSelectionEnabled = false;
        var head = new Microsoft.UI.Xaml.Controls.Grid { ColumnSpacing = 8 };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.Children.Add(LineIcon.Of(icon, OnyxTheme.TextFaintBrush));
        Microsoft.UI.Xaml.Controls.Grid.SetColumn(label, 1);
        head.Children.Add(label);
        return head;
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
    public static Border StatCard(string icon, string label, Totals totals, bool accent = false, int delay = 0)
    {
        var stack = new StackPanel();
        stack.Children.Add(StatLabel(icon, label));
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
    public static Border FigureCard(string icon, string label, UIElement value, string? sub, int delay = 0)
    {
        var stack = new StackPanel();
        stack.Children.Add(StatLabel(icon, label));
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
    public static Border Alert(string title, string body, string? detail = null, FrameworkElement? action = null)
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
        if (action is not null)
        {
            action.HorizontalAlignment = HorizontalAlignment.Left;
            action.Margin = new Thickness(0, 14, 0, 0);
            stack.Children.Add(action);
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

    /// <summary>A run history is a log, so it takes Onyx's shorter page (rulebook: components, "Pager").</summary>
    public const int RunsPageSize = 25;

    /// <summary>
    /// What failed in the last week, over the history rather than under it,
    /// where a page of successes hid it. Null when nothing did.
    /// </summary>
    public static Border? RecentErrors(RecentErrors errors)
    {
        if (errors.Shown.Count == 0) return null;
        var box = new StackPanel { Spacing = 6 };
        foreach (var (at, error) in errors.Shown)
        {
            var line = Ui.Text("", TextStyle.Small, 400, OnyxTheme.DangerBrush, wrap: true);
            line.FontFamily = OnyxFonts.Mono;
            line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = Format.DateTimeLocal(at), Foreground = OnyxTheme.TextDimBrush });
            line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = " — " + error });
            box.Children.Add(new Border { Background = OnyxTheme.DangerDimBrush, CornerRadius = new CornerRadius(Ui.RadiusSmall), Padding = new Thickness(13, 10, 13, 10), Child = line });
        }
        var days = $"Last {Core.Query.RecentErrors.Days} days";
        return Ui.Panel("Recent errors", errors.Total > errors.Shown.Count ? $"{days}, the newest {errors.Shown.Count} of {Format.Count(errors.Total)}" : days, null, box);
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
    /// A new range redraws the weekday card alone; <paramref name="changed"/>
    /// only remembers it.
    /// </summary>
    public static Microsoft.UI.Xaml.Controls.Grid Rhythm(IReadOnlyList<DailyPoint> daily, int range, Action<int> changed)
    {
        // Each chart's values in the unit of its own tallest column, so its ticks are round.
        static List<DayPoint> In(ByteScale s, IEnumerable<DayPoint> days) => [.. days.Select(d => d with { Value = d.Value is { } v ? s.Of(v) : null })];
        var all = daily.Select(d => new DayPoint(d.Date, d.Total)).ToList();
        var yearScale = ByteScale.For(Charts.MonthAverages(all).Columns.Max(c => c.Average ?? 0));

        var weekday = OnyxRedrawable.Of((redraw, rise) =>
        {
            var week = all.TakeLast(range == Scope.AllDays ? all.Count : Math.Min(range, all.Count)).ToList();
            var weekScale = ByteScale.For(Charts.WeekdayAverages(week).Columns.Max(c => c.Average ?? 0));
            return Ui.Panel("By day of week", "Average day", RangeBox(range, d =>
            {
                range = d;
                changed(d);
                redraw();
            }, "By day of week range"), WeekdayChart.Create(In(weekScale, week), weekScale.Bytes, weekScale.Tick), rise);
        });
        var year = Charts.MonthAverages(all);
        var busiest = year.Enough && year.Busiest is { } b ? Callout("Busiest month", b.Title[..b.Title.IndexOf(' ')], Format.Bytes(b.Average!.Value)) : null;
        var month = Ui.Panel("By month", "Average day, last 12 months", busiest,
            MonthChart.Create(In(yearScale, all), yearScale.Bytes, yearScale.Tick), rise: false);
        Ui.Rise(month, 60);

        var grid = new Microsoft.UI.Xaml.Controls.Grid { ColumnSpacing = 18.4 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(weekday);
        Microsoft.UI.Xaml.Controls.Grid.SetColumn(month, 1);
        grid.Children.Add(month);
        // The panels carry their own bottom margin, so stacked they need no gap.
        return Ui.StackWhenNarrow(grid, weekday, month, 680, 0);
    }

    /// <summary>
    /// A chart's own range, 7d / 30d / 90d / All, in its panel's head: the web
    /// dashboard's RangeMenu. It replaced the top bar's chips (0.3.0), which
    /// scoped every page; only the daily charts carry one.
    /// </summary>
    public static StackPanel RangeBox(int days, Action<int> changed, string label)
    {
        var box = new OnyxPicker(label, [.. Scope.Ranges.Select(d => new Scope(d).Label)], Array.IndexOf(Scope.Ranges, days), i => changed(Scope.Ranges[i]));
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Top };
        var icon = new FontIcon { Glyph = "\uE787", FontSize = 14, Foreground = OnyxTheme.TextDimBrush, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(icon);
        row.Children.Add(box);
        return row;
    }

    /// <summary>The Download / Upload legend, centred under its plot.</summary>
    public static FrameworkElement DownUpLegend(Windows.UI.Color down, Windows.UI.Color up)
    {
        var legend = new WrapPanel { HorizontalSpacing = 18, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) };
        foreach (var (color, label) in new[] { (down, "Download"), (up, "Upload") })
            legend.Children.Add(Ui.NameRow(Ui.Swatch(color), Ui.Text(label, TextStyle.Small, 400, OnyxTheme.TextDimBrush), 7));
        return legend;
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
