using DataUsage.App.Theme;
using DataUsage.Core.View;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace DataUsage.App.Charting;

/// <summary>One column: its label, and download/upload (null = never collected).</summary>
public sealed record DownUpBar(string Label, string Title, long? Received, long? Sent)
{
    public long Total => (Received ?? 0) + (Sent ?? 0);
}

/// <summary>
/// Columns stacked download then upload, upload a tint of download (Onyx
/// rulebook: components, "Charts", colour): the hour-of-day chart and an
/// app's daily chart. Drawn on Onyx's chart kit; Onyx's own
/// <see cref="ColumnChart"/> has one measure per column, and these have two.
/// </summary>
/// <remarks>
/// Download sits at the base: on this machine it is the larger half almost
/// everywhere, so the stronger colour carries the heavier quantity.
/// </remarks>
public sealed class DownUpBarChart : ChartSurface
{
    private const double Top = 8, Right = 8, Bottom = 4, Left = 4;

    private readonly IReadOnlyList<DownUpBar> _bars;
    private readonly bool _labelEvery;
    private readonly double _radius;
    private readonly List<(double X, double Width)> _bands = [];
    private Rectangle? _wash;
    private double _plotBottom;

    public DownUpBarChart(IReadOnlyList<DownUpBar> bars, bool labelEvery, double radius, double height, bool animate = true) : base(height, animate)
    {
        _bars = bars;
        _labelEvery = labelEvery;
        _radius = radius;
    }

    /// <summary>Hour of day: every hour labelled, as Onyx labels hour axes.</summary>
    public static DownUpBarChart Hourly(IReadOnlyList<HourPoint> hours, double height = 260) =>
        new(hours.Select(h => new DownUpBar(h.Hour.ToString("00"), $"{h.Hour:00}:00 to {(h.Hour + 1) % 24:00}:00", h.Received, h.Sent)).ToList(), true, 5, height);

    /// <summary>One app's days; a day never collected is an empty column.</summary>
    public static DownUpBarChart Daily(IReadOnlyList<DailyPoint> days, double height = 300) =>
        new(days.Select(d => new DownUpBar(Format.DayShort(d.Date), Format.DayLong(d.Date), d.Received, d.Sent)).ToList(), false, 4, height);

    protected override void Draw(bool animate)
    {
        _bands.Clear();
        var plotLeft = Left + ChartKit.YAxisWidth;
        var plotRight = W - Right;
        _plotBottom = H - Bottom - ChartKit.XAxisHeight;
        var plotW = Math.Max(1, plotRight - plotLeft);

        var peak = _bars.Count == 0 ? 0 : _bars.Max(b => b.Total);
        // Ticks in the peak's own unit, so they land on round figures.
        var scale = ByteScale.For(peak);
        var top = scale.Divisor * ChartKit.YGrid(Plot, scale.Of(peak), scale.Tick, plotLeft, plotRight, Top, _plotBottom);
        double Y(double v) => _plotBottom - (top > 0 ? v / top : 0) * (_plotBottom - Top);

        _wash = new Rectangle { Fill = OnyxTheme.ChartCursorBrush, Visibility = Visibility.Collapsed, Height = _plotBottom - Top };
        Canvas.SetTop(_wash, Top);
        Plot.Children.Add(_wash);

        var n = _bars.Count;
        var band = plotW / Math.Max(1, n);
        var gap = band * 0.1;
        var barW = Math.Max(1, band - 2 * gap);
        var layer = new Canvas();
        var centres = new List<double>();
        for (var i = 0; i < n; i++)
        {
            var x = plotLeft + i * band;
            _bands.Add((x, band));
            centres.Add(x + band / 2);
            var b = _bars[i];
            var down = b.Received ?? 0;
            var up = b.Sent ?? 0;
            if (down > 0)
            {
                var rect = new Rectangle { Width = barW, Height = Math.Max(0, Y(0) - Y(down)), Fill = AppTheme.DownBrush };
                Canvas.SetLeft(rect, x + gap);
                Canvas.SetTop(rect, Y(down));
                layer.Children.Add(rect);
            }
            if (up > 0)
            {
                // The radius goes on the segment that ends the column.
                var y0 = Y(down);
                var y1 = Y(down + up);
                layer.Children.Add(new Microsoft.UI.Xaml.Shapes.Path { Data = ChartKit.RoundedTop(new Rect(x + gap, y1, barW, Math.Max(0.5, y0 - y1)), _radius), Fill = AppTheme.UpBrush });
            }
        }
        Plot.Children.Add(layer);
        ChartKit.CategoryLabels(Plot, [.. _bars.Select(b => b.Label)], centres, _plotBottom + ChartKit.XAxisHeight / 2 + 2, 0, W, every: _labelEvery);
        if (animate) ChartKit.GrowUp(layer, _plotBottom);
    }

    protected override void OnHover(Point at)
    {
        if (_wash is null) return;
        var index = _bands.FindIndex(b => at.X >= b.X && at.X < b.X + b.Width);
        if (index < 0 || at.Y > _plotBottom)
        {
            ClearHover();
            return;
        }
        _wash.Width = _bands[index].Width;
        Canvas.SetLeft(_wash, _bands[index].X);
        _wash.Visibility = Visibility.Visible;

        var bar = _bars[index];
        if (bar.Received is null && bar.Sent is null)
        {
            Tooltip.Show(at, bar.Title, note: "Not recorded");
            return;
        }
        Tooltip.Show(at, bar.Title, Format.Bytes(bar.Total), rows:
        [
            new TooltipRow("↓", Format.Bytes(bar.Received ?? 0), Swatch: AppTheme.Down),
            new TooltipRow("↑", Format.Bytes(bar.Sent ?? 0), Swatch: AppTheme.Up),
        ]);
    }

    protected override void ClearHover()
    {
        base.ClearHover();
        if (_wash is not null) _wash.Visibility = Visibility.Collapsed;
    }
}
