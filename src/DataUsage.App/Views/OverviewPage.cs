using DataUsage.App.Charting;
using DataUsage.App.Controls;
using DataUsage.App.Theme;
using DataUsage.Core.Naming;
using DataUsage.Core.Query;
using DataUsage.Core.View;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace DataUsage.App.Views;

/// <summary>
/// The device's overview, section for section the web dashboard's: the four
/// score cards, Trend, Activity, Hour of day, By day of week and By month,
/// Daily by app, the split app, and Where it went.
/// </summary>
public sealed class OverviewPage(PageContext ctx) : IPage
{
    private OverviewData? _data;
    private TimelineData? _timeline;
    private NetworkBreakdown? _networks;
    private PhoneExtras? _phone;
    private List<DailyPoint> _heat = [];
    private Dictionary<string, (string Name, long Total)> _top = [];
    // Daily by app's own range; every other figure covers all history.
    private int _range = Scope.DefaultChartDays;
    private int _rhythmRange = Scope.DefaultChartDays;

    public void Load()
    {
        var q = ctx.State.Current!;
        var scope = Scope.All;
        _data = q.Overview(scope);
        _timeline = q.Timeline();
        _heat = q.HeatmapDays();
        _top = q.TopApps();
        if (q is PhoneQueries phone)
        {
            _phone = phone.Extras(scope);
            _networks = null;
        }
        else
        {
            _phone = null;
            _networks = ((UsageQueries)q).Networks(scope);
        }
    }

    public void Placeholder()
    {
        // The split is the PC's setting: a phone has no such card.
        _data = Views.Placeholder.Overview(ctx.State.Phone is null ? ctx.State.Device.Split : null);
        _timeline = Views.Placeholder.Timeline();
        _networks = Views.Placeholder.Networks();
        _phone = ctx.State.Phone is null ? null : new PhoneExtras(_networks.Total * 9 / 10, _networks.Total / 10, 0, []);
        _heat = Views.Placeholder.Heat();
    }

    public UIElement Build()
    {
        var data = _data!;
        var state = ctx.State;
        var page = new StackPanel();

        // All history: no newest day means nothing was ever collected.
        if (data.LatestDate is null) return Shell.NoData(ctx);

        // ---- Head ----
        var phone = _phone;
        var sub = $"Latest data {Format.DayLong(data.LatestDate)}";
        var hours = phone is null ? state.Sync?.HoursSinceSuccess : state.PhoneHoursSinceSuccess;
        if (hours is { } h) sub += $" · collected {Format.Relative(h)}";
        // A late phone has lost nothing (Android keeps ~90 days): Sync Status
        // says how much runway is left, and the overview raises no alarm.
        var stale = phone is null && hours > state.Device.Schedule.StaleHours;
        var coverage = data.Coverage is { } c ? $"{Format.DayShort(c.First)} – {Format.DayShort(c.Last)} · {c.Days} days" : null;
        page.Children.Add(Parts.PageHead(state.DeviceLabel, sub, after: stale ? Ui.Badge("collector may be stalled", Ui.BadgeKind.Bad) : null, aside: coverage));

        // ---- Score cards: widest window first. "All" ignores the range, and
        // leads with the accent: it is the figure this app exists to preserve.
        var today = DateOnly.FromDateTime(DateTime.Now).ToString("yyyy-MM-dd");
        var latestLabel = data.LatestDate == today ? "Today" : $"Latest day · {Format.DayShort(data.LatestDate)}";
        var cards = Parts.Grid(215,
            Parts.StatCard(LineIcon.Infinity, "All", data.All, accent: true),
            Parts.StatCard(LineIcon.CalendarDays, "Last 30 days", data.Month, delay: 60),
            Parts.StatCard(LineIcon.CalendarRange, "Last 7 days", data.Week, delay: 120),
            Parts.StatCard(LineIcon.Clock, latestLabel, data.Today, delay: 180));
        cards.Margin = new Thickness(0, 0, 0, 18.4);
        page.Children.Add(cards);

        // ---- Trend ----
        page.Children.Add(TrendPanel(data.Daily, data.Peak));

        // ---- Activity ----
        page.Children.Add(Ui.Panel("Activity", ActivityNote(phone is not null), null, ActivityBody()));

        // ---- Hour of day: straight after the heat map, the "when" charts together ----
        page.Children.Add(HourPanel(_timeline!.Hourly, phone is null ? "Local time, summed over all history" : "Local time on the phone, in Android's two-hour buckets"));

        // ---- By day of week, by month ----
        page.Children.Add(Parts.Rhythm(data.Daily, _rhythmRange, d => _rhythmRange = d));

        // ---- Daily by app ----
        // Every range arrives ready-made (each ranks its own top apps), so the
        // menu only picks one, and only this card redraws.
        var timeline = _timeline!;
        page.Children.Add(OnyxRedrawable.Of((redraw, rise) =>
        {
            var stack = timeline.Ranges.GetValueOrDefault(_range) ?? timeline.Ranges.Values.First();
            var body = new StackPanel();
            body.Children.Add(AppStack.Chart(stack, state.Colors));
            body.Children.Add(AppIconView.Legend(stack.Series, state.Colors, state.Icons,
                name => timeline.Pages.TryGetValue(name, out var key) ? () => ctx.Navigate(new Route(PageKind.App, key)) : null));
            var range = Parts.RangeBox(_range, d =>
            {
                _range = d;
                redraw();
            }, "Daily by app range");
            return Ui.Panel("Daily by app", $"Top {stack.Series.Count(s => s != "Other")} apps stacked; everything else grouped as Other", range, body, rise);
        }));

        // ---- The split app ----
        var splitTotal = data.SplitFocus + data.SplitOther;
        if (data.SplitApp is { } app && data.SplitFocus > 0)
        {
            var pct = splitTotal > 0 ? (double)data.SplitFocus / splitTotal * 100 : 0;
            page.Children.Add(Ui.Panel($"{app} vs everything else",
                $"{app} is {Format.Percent(pct)} of named traffic here, so everything else is shown separately at a readable scale",
                null, SplitBody(app, data.SplitFocus, data.SplitOther, pct)));
        }

        // ---- Where it went ----
        page.Children.Add(Ui.Panel("Where it went", null, null, phone is null ? NetworkBody(_networks!) : PhoneNetworkBody(phone)));

        // ---- Tethering, last: a caveat about figures already read, kept a
        // full card because it is the one thing that would make someone add
        // two totals that must not be added.
        if (phone is { Tethering: > 0 })
            page.Children.Add(Ui.Panel("Tethering is counted twice", "Excluded from every figure on this page, including the app list.", null,
                Ui.Paragraph($"{Format.Bytes(phone.Tethering)} of traffic was relayed by the phone for other devices. If this PC tethers off the phone, those same bytes are also recorded on the PC, under Windows app names. Adding the two devices' totals together would count them twice, so this figure is kept out of the totals rather than folded in.", OnyxTheme.TextDimBrush)));
        return page;
    }

    /// <summary>The Activity card's note: what an outlined day means on this device.</summary>
    public static string ActivityNote(bool phone) => phone
        ? "Daily totals. Outlined days are before this phone started reporting - no data was recorded, which is not the same as a quiet day."
        : "Daily totals. Outlined days were never collected - before collection started, or lost before a run read them - which is not the same as a quiet day.";

    /// <summary>A phone's "Where it went": Wi-Fi against mobile data, as the web dashboard's phone page has it.</summary>
    private static StackPanel PhoneNetworkBody(PhoneExtras phone)
    {
        var total = phone.Wifi + phone.Mobile;
        double Pct(long b) => total > 0 ? (double)b / total * 100 : 0;
        var body = new StackPanel();
        body.Children.Add(TwoPartBar([(Pct(phone.Wifi) / 100, OnyxTheme.AccentBrush), (Pct(phone.Mobile) / 100, AppTheme.WiredBrush)]));
        UIElement Cell(LinkKind kind, string label, long bytes, Brush value)
        {
            var cell = new StackPanel();
            var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            head.Children.Add(new FontIcon { Glyph = Parts.LinkGlyph(kind), FontSize = 16, Foreground = bytes == 0 ? OnyxTheme.TextFaintBrush : kind == LinkKind.Mobile ? AppTheme.WiredBrush : value, VerticalAlignment = VerticalAlignment.Center });
            head.Children.Add(Ui.Text(label, TextStyle.Small, 400, OnyxTheme.TextDimBrush));
            cell.Children.Add(head);
            var figure = Ui.Text(Format.Bytes(bytes), TextStyle.Stat, 650, bytes == 0 ? OnyxTheme.TextFaintBrush : value, -0.035, numeric: true);
            figure.Margin = new Thickness(0, 5, 0, 0);
            cell.Children.Add(figure);
            cell.Children.Add(Ui.Text($"{Format.Percent(Pct(bytes))} of all traffic", TextStyle.Small, 400, OnyxTheme.TextDimBrush));
            return cell;
        }
        var grid = Parts.Grid(340,
            Cell(LinkKind.Wifi, "Wi-Fi", phone.Wifi, OnyxTheme.AccentBrightBrush),
            Cell(LinkKind.Mobile, "Mobile data", phone.Mobile, OnyxTheme.TextBrush));
        grid.Margin = new Thickness(0, 25.6, 0, 0);
        body.Children.Add(grid);
        return body;
    }

    /// <summary>
    /// Trend: the daily total, one continuous line (Onyx's TrendChart), a dot
    /// on each day above 2.5 times the mean of recorded days. Bytes have no
    /// ceiling, so the factor is Data Usage's (rulebook: components, "Charts").
    /// </summary>
    public const double TrendFactor = 2.5;

    private static Border TrendPanel(IReadOnlyList<DailyPoint> daily, Peak? peak)
    {
        var scale = ByteScale.For(daily.Count == 0 ? 0 : daily.Max(d => d.Total ?? 0));
        var days = daily.Select(d => new DayPoint(d.Date, d.Total is { } t ? scale.Of(t) : null)).ToList();
        var threshold = Charts.AboveTrendThreshold(days, TrendFactor);
        var spikes = days.Count(d => Charts.IsAboveTrend(d.Value, threshold));
        var byDate = daily.ToDictionary(d => d.Date);
        var sub = $"Daily total across {Days.SpanLabel(daily)}" + (spikes > 0 ? $" · {spikes} {(spikes == 1 ? "day" : "days")} well above trend" : "");
        var heaviest = peak is { } p ? Parts.Callout("Heaviest day", Format.DayShort(p.Date), Format.Bytes(p.Total)) : null;
        var chart = new TrendChart(days, scale.Bytes, Format.DayLong, scale.Tick, Format.DayShort, TrendFactor,
            details: d => byDate.TryGetValue(d.Date, out var point) ? new TooltipDetail(Parts.DownUpRows(point.Received ?? 0, point.Sent ?? 0)) : null);
        return Ui.Panel("Trend", sub, heaviest, chart);
    }

    /// <summary>The heat map's summary: "38.6 GB across 142 active days in the last 6 months".</summary>
    public static string HeatSummary(long total, int activeDays, string span) =>
        $"{Format.Bytes(total)} across {Format.Count(activeDays)} active {(activeDays == 1 ? "day" : "days")}{span}";

    private StackPanel ActivityBody() => HeatBody(ctx, _heat, new Route(PageKind.Activity), _top);

    /// <summary>The days as the heat map takes them; one never collected is left out, which draws it as no data.</summary>
    public static IEnumerable<(string Date, long Total)> HeatValues(IEnumerable<DailyPoint> days) =>
        days.Where(d => d.Total is not null).Select(d => (d.Date, d.Total!.Value));

    /// <summary>By square root: bytes have no ceiling, and one day of a big download left five days in six on the palest step.</summary>
    public static HeatmapKey HeatKey(IReadOnlyList<HeatmapBlock> blocks) =>
        new(blocks, blocks.Count == 0 ? 0 : blocks.Max(b => b.Peak), b => Format.Bytes(b), HeatmapScale.Root);

    /// <summary>A day's tooltip under its total: down, up and, on a whole device's map, the app that used the most.</summary>
    public static Func<string, TooltipDetail?> HeatDetails(IEnumerable<DailyPoint> days, IReadOnlyDictionary<string, (string Name, long Total)>? top)
    {
        var byDate = days.ToDictionary(d => d.Date);
        return iso =>
        {
            if (!byDate.TryGetValue(iso, out var day) || day.Total is not > 0) return null;
            List<TooltipRow> rows =
            [
                new("↓", Format.Bytes(day.Received ?? 0), Swatch: AppTheme.Down),
                new("↑", Format.Bytes(day.Sent ?? 0), Swatch: AppTheme.Up),
            ];
            return new TooltipDetail(rows, top is not null && top.TryGetValue(iso, out var app) ? $"Most by {app.Name}, {Format.Bytes(app.Total)}" : null);
        };
    }

    /// <summary>The last six months, with Expand to <paramref name="all"/>. Shared with the app page.</summary>
    public static StackPanel HeatBody(PageContext ctx, IReadOnlyList<DailyPoint> days, Route all, IReadOnlyDictionary<string, (string Name, long Total)>? top = null)
    {
        var block = Heatmap.Recent(HeatValues(days));
        var key = HeatKey([block]);
        var body = new StackPanel();
        body.Children.Add(new HeatmapView(block, key, Format.DayLong, details: HeatDetails(days, top)));
        // Always offered (the user's choice, 2026-09-30): a control that
        // appears only once the history is long enough is one nobody finds.
        var expand = Ui.Chip("Expand", false, small: true);
        expand.Click += (_, _) => ctx.Navigate(all);
        body.Children.Add(HeatmapView.Legend(key, HeatSummary(block.Total, block.ActiveDays, " in the last 6 months"), expand));
        return body;
    }

    /// <summary>Hour of day, with the busiest hour as the head's callout. Shared with the app page.</summary>
    public static Border HourPanel(IReadOnlyList<HourPoint> hours, string sub)
    {
        var busiest = hours.Where(x => x.Total > 0).OrderByDescending(x => x.Total).FirstOrDefault();
        var callout = busiest is null ? null : Parts.Callout("Busiest hour", Format.Hour(busiest.Hour), Format.Bytes(busiest.Total));
        var body = new StackPanel();
        body.Children.Add(DownUpBarChart.Hourly(hours));
        body.Children.Add(Parts.DownUpLegend(AppTheme.Down, AppTheme.Up));
        return Ui.Panel("Hour of day", sub, callout, body);
    }

    private StackPanel SplitBody(string app, long focus, long other, double pct)
    {
        var state = ctx.State;
        var focusColor = AppTheme.App(state.Colors, app);
        var otherColor = AppTheme.Ink(AppColors.EverythingElse);
        var body = new StackPanel();
        body.Children.Add(TwoPartBar([(pct / 100, new SolidColorBrush(focusColor)), (1 - pct / 100, new SolidColorBrush(otherColor))]));

        FrameworkElement Half(string label, long bytes, double share, Windows.UI.Color color, Windows.UI.Color ink, bool icon)
        {
            var half = new StackPanel();
            half.Children.Add(Ui.NameRow(icon ? AppIconView.Create(label, state.Colors, state.Icons, 15) : Ui.Swatch(color),
                Ui.Text(label, TextStyle.Small, 400, OnyxTheme.TextDimBrush), 7));
            // The figure in the text band, which on white is darker than the fill.
            var value = Parts.BytesValue(bytes, new SolidColorBrush(ink));
            value.Margin = new Thickness(0, 5, 0, 0);
            half.Children.Add(value);
            half.Children.Add(Ui.Text($"{Format.Percent(share)} of named traffic", TextStyle.Small, 400, OnyxTheme.TextDimBrush));
            return half;
        }
        var grid = Parts.Grid(340,
            Half(app, focus, pct, focusColor, AppTheme.AppText(state.Colors, app), true),
            Half("Everything else", other, 100 - pct, otherColor, AppTheme.InkText(AppColors.EverythingElse), false));
        grid.Margin = new Thickness(0, 25.6, 0, 0);
        body.Children.Add(grid);
        return body;
    }

    /// <summary>A 16px rounded bar split into parts, each growing in from the left.</summary>
    public static Grid TwoPartBar(IReadOnlyList<(double Fraction, Brush Fill)> parts)
    {
        var track = new Grid { Height = 16, CornerRadius = new CornerRadius(8), Background = OnyxTheme.SurfaceInsetBrush };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        track.Children.Add(row);
        var fills = parts.Select(p => new Border { Background = p.Fill }).ToList();
        foreach (var f in fills) row.Children.Add(f);
        track.SizeChanged += (_, e) =>
        {
            for (var i = 0; i < parts.Count; i++) fills[i].Width = Math.Max(0, parts[i].Fraction) * e.NewSize.Width;
        };
        for (var i = 0; i < fills.Count; i++) Ui.GrowX(fills[i], 800, i * 120);
        return track;
    }

    private static readonly Dictionary<LinkKind, string> LinkLabel = new()
    {
        [LinkKind.Wifi] = "Wi-Fi",
        [LinkKind.Wired] = "Wired",
        [LinkKind.Mobile] = "Mobile broadband",
        [LinkKind.Other] = "Other",
    };

    private static (Brush Fill, Brush Value) LinkBrushes(LinkKind k) => k switch
    {
        LinkKind.Wifi => (OnyxTheme.AccentBrush, OnyxTheme.AccentBrightBrush),
        LinkKind.Other => (OnyxTheme.TextFaintBrush, OnyxTheme.TextDimBrush),
        _ => (AppTheme.WiredBrush, OnyxTheme.TextBrush),
    };

    // Slice shades: Wi-Fi networks step down the accent and wired ones the
    // wired colour, largest first, mixed toward the card so each step works on
    // both themes; an unnamed profile is the faint grey its row is dimmed to.
    private static readonly double[] WifiSteps = [1, 0.74, 0.56, 0.42, 0.32, 0.24];
    private static readonly double[] WiredSteps = [1, 0.7, 0.48];

    private static List<Brush> SliceBrushes(IReadOnlyList<NetworkRow> networks)
    {
        int wifi = 0, wired = 0;
        return networks.Select(n =>
        {
            if (!n.Named && n.Id != "0") return (Brush)OnyxTheme.TextFaintBrush;
            if (n.Kind == LinkKind.Wifi) return new SolidColorBrush(OnyxTheme.Mix(OnyxTheme.SurfaceColor, OnyxTheme.AccentColor, WifiSteps[Math.Min(wifi++, WifiSteps.Length - 1)]));
            if (n.Kind == LinkKind.Wired) return new SolidColorBrush(OnyxTheme.Mix(OnyxTheme.SurfaceColor, AppTheme.Wired, WiredSteps[Math.Min(wired++, WiredSteps.Length - 1)]));
            return OnyxTheme.TextFaintBrush;
        }).ToList();
    }

    /// <summary>
    /// "Where it went": by kind of link, each with its icon, then the networks
    /// as a ring beside their list - all from the aggregate rows, so the parts
    /// add up to the score cards. Wi-Fi and wired always; mobile and other only
    /// when present.
    /// </summary>
    private static StackPanel NetworkBody(NetworkBreakdown networks)
    {
        var kinds = networks.ByKind.Where(k => k.Kind is LinkKind.Wifi or LinkKind.Wired || k.Total > 0).ToList();
        double Pct(long b) => networks.Total > 0 ? (double)b / networks.Total * 100 : 0;

        var body = new StackPanel();
        // A kind that carried nothing keeps its place, faint, so the figures that did stand out.
        (Brush Fill, Brush Value) Ink((LinkKind Kind, long Total) k) => k.Total == 0 ? (OnyxTheme.TextFaintBrush, OnyxTheme.TextFaintBrush) : LinkBrushes(k.Kind);
        var grid = Parts.Grid(Math.Min(4, kinds.Count) switch { 4 => 215, 3 => 260, _ => 340 }, kinds.Select(k =>
        {
            var cell = new StackPanel();
            var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            head.Children.Add(new FontIcon { Glyph = Parts.LinkGlyph(k.Kind), FontSize = 16, Foreground = Ink(k).Fill, VerticalAlignment = VerticalAlignment.Center });
            head.Children.Add(Ui.Text(LinkLabel[k.Kind], TextStyle.Small, 400, OnyxTheme.TextDimBrush));
            cell.Children.Add(head);
            var value = Ui.Text(Format.Bytes(k.Total), TextStyle.Stat, 650, Ink(k).Value, -0.035, numeric: true);
            value.Margin = new Thickness(0, 5, 0, 0);
            cell.Children.Add(value);
            cell.Children.Add(Ui.Text($"{Format.Percent(Pct(k.Total))} of all traffic", TextStyle.Small, 400, OnyxTheme.TextDimBrush));
            return (UIElement)cell;
        }).ToArray());
        body.Children.Add(grid);

        if (networks.Networks.Count == 0) return body;

        var block = new StackPanel { Margin = new Thickness(0, 25.6, 0, 0), Padding = new Thickness(0, 22, 0, 0), BorderBrush = OnyxTheme.BorderBrush, BorderThickness = new Thickness(0, 1, 0, 0) };
        var brushes = SliceBrushes(networks.Networks);
        string NameOf(NetworkRow n) => n.Named || n.Id == "0" ? n.Label : $"{n.Label}, unnamed";

        var split = new Grid { ColumnSpacing = 35 };
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var count = networks.Networks.Count;
        var items = networks.Networks.Select((n, i) => new DonutItem(n.Id, NameOf(n), n.Total,
            AppTheme.Hex(((SolidColorBrush)brushes[i]).Color), HasPage: false)).ToList();
        var (slices, _, _) = Donut.Slices(items, AppTheme.Hex(OnyxTheme.SeriesOtherColor), max: items.Count);
        var donut = new DonutChart(slices, Format.Bytes(networks.Total), $"{count} {(count == 1 ? "network" : "networks")}", v => Format.Bytes(v))
        { VerticalAlignment = VerticalAlignment.Center };
        split.Children.Add(donut);

        var table = new Grid { ColumnSpacing = 19, VerticalAlignment = VerticalAlignment.Center };
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
        var r = 0;
        foreach (var n in networks.Networks)
        {
            table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var mark = new FontIcon { Glyph = Parts.LinkGlyph(n.Kind), FontSize = 15, Foreground = brushes[r], VerticalAlignment = VerticalAlignment.Center };
            var label = Ui.Text(NameOf(n), TextStyle.Small, 400, n.Named ? OnyxTheme.TextBrush : OnyxTheme.TextFaintBrush);
            if (!n.Named) label.FontStyle = Windows.UI.Text.FontStyle.Italic;
            TextBlock? more = null;
            if (n.Aliases.Count > 0)
            {
                more = Ui.Text($"+{n.Aliases.Count}", TextStyle.Caption, 400, OnyxTheme.TextFaintBrush);
                more.VerticalAlignment = VerticalAlignment.Center;
                // On the label itself too: its own tip would otherwise be only the cut name.
                Ui.SetTip(label, $"{n.Label} - also seen as {string.Join(", ", n.Aliases)}");
                Ui.SetTip(more, $"{n.Label} - also seen as {string.Join(", ", n.Aliases)}");
            }
            var name = Ui.NameRow(mark, label, 9, more);
            name.Margin = new Thickness(0, 7, 0, 7);
            Grid.SetRow(name, r);
            table.Children.Add(name);
            var total = Ui.Text(Format.Bytes(n.Total), TextStyle.Small, 400, numeric: true);
            total.HorizontalAlignment = HorizontalAlignment.Right;
            total.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetRow(total, r);
            Grid.SetColumn(total, 1);
            table.Children.Add(total);
            var pct = Ui.Text(Format.Percent(Pct(n.Total)), TextStyle.Body, 400, OnyxTheme.TextDimBrush, numeric: true);
            pct.HorizontalAlignment = HorizontalAlignment.Right;
            pct.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetRow(pct, r);
            Grid.SetColumn(pct, 2);
            table.Children.Add(pct);
            r++;
        }
        Grid.SetColumn(table, 1);
        split.Children.Add(table);
        block.Children.Add(Ui.StackWhenNarrow(split, donut, table, 620, 20));

        // Windows' own page is scoped to one network profile, so an
        // all-networks total legitimately reads higher. Said here, beside the
        // row that WILL match, or the gap reads as a bug.
        var note = Ui.Text("Windows' own Data usage page shows one network at a time, so its figure matches one row here rather than the total. Names are learned by watching which network the laptop is on; an unnamed one fills in the next time it is seen.", TextStyle.Caption, 400, OnyxTheme.TextFaintBrush, wrap: true);
        note.LineHeight = 21;
        note.Margin = new Thickness(0, 18, 0, 0);
        block.Children.Add(note);
        body.Children.Add(block);
        return body;
    }
}
