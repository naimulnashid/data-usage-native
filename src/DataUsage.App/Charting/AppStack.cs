using DataUsage.App.Theme;
using DataUsage.Core.Query;
using DataUsage.Core.View;

namespace DataUsage.App.Charting;

/// <summary>
/// Daily by app as Onyx's <see cref="StackedChart"/> takes it. The query
/// already ranks each range's top apps and folds the rest into "Other", so
/// this maps its bands one for one rather than through
/// <see cref="Charts.StackDays"/>, and keeps its two kinds of empty day: a
/// quiet collected day is recorded at zero, a day never collected is not.
/// </summary>
public static class AppStack
{
    public static StackedChart Chart(TimelineRange range, IReadOnlyDictionary<string, string> colors, double height = 340)
    {
        var scale = ByteScale.For(range.Points.Count == 0 ? 0 : range.Points.Max(p => (double)p.Values.Sum(v => v ?? 0)));
        var series = range.Series.Select((name, i) =>
        {
            var other = name == "Other";
            var total = scale.Of(range.Points.Sum(p => (double)(p.Values[i] ?? 0)));
            return new StackSeries(other ? "others" : $"s{i}", other ? Charts.OthersId : name, name,
                other ? null : AppTheme.Hex(AppTheme.App(colors, name)), total, other, 1);
        }).ToList();
        var days = range.Points.Select(p =>
        {
            var values = series.Select((s, i) => (s.Key, Value: scale.Of(p.Values[i] ?? 0))).ToDictionary(x => x.Key, x => x.Value);
            return new StackDay(p.Date, p.Values.Any(v => v is not null), values.Values.Sum(), values);
        }).ToList();
        return new StackedChart(series, days, scale.Bytes, Format.DayLong,
            formatTick: scale.Tick, formatAxisDay: Format.DayShort, height: height);
    }
}
