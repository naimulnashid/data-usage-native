using DataUsage.Core.Collect;
using DataUsage.Core.Query;
using DataUsage.Core.View;

namespace DataUsage.App.Views;

/// <summary>
/// Stand-in data for the loading skeletons (<see cref="Skeleton"/>): a page is
/// built by its own <c>Build()</c> from these, then turned into a skeleton, so
/// every height in it comes from the real layout code.
/// </summary>
/// <remarks>
/// Shaped like a typical history - 100 days, the top eight apps and Other, a
/// handful of networks, a full page of runs - because what can differ from the
/// real page is only what depends on the data: how many rows a list has,
/// whether a legend wraps. What the app already holds (the number of runs, a
/// device's first day) is passed in instead of guessed. Nothing here is
/// anyone's usage.
/// </remarks>
public static class Placeholder
{
    private const long GB = 1L << 30, MB = 1L << 20;

    private static readonly string[] Apps =
        ["qBittorrent", "Microsoft Edge", "Google Drive", "Microsoft Teams", "Google Chrome", "Discord", "Node.js", "VS Code"];

    private static string Day(int daysAgo) => DateOnly.FromDateTime(DateTime.Now).AddDays(-daysAgo).ToString("yyyy-MM-dd");

    public static List<DailyPoint> Daily(int days = 100) =>
        Enumerable.Range(0, days).Reverse().Select(i =>
        {
            var received = (2 + (i * 7 % 11)) * GB;
            return new DailyPoint(Day(i), received / 6, received, received + received / 6);
        }).ToList();

    public static List<HourPoint> Hourly() =>
        Enumerable.Range(0, 24).Select(h => new HourPoint(h, (2 + h % 5) * GB, (20 + h % 7) * GB)).ToList();

    /// <param name="first">The device's first day, when known: it decides how many six-month blocks the full history has.</param>
    public static List<(string Date, long Total)> Heat(string? first) =>
        Heat(DateOnly.TryParseExact(first, "yyyy-MM-dd", out var d) ? Math.Max(1, DateOnly.FromDateTime(DateTime.Now).DayNumber - d.DayNumber + 1) : 100);

    public static List<(string Date, long Total)> Heat(int days = 100) =>
        Enumerable.Range(0, days).Select(i => (Day(i), (1 + i % 9) * GB)).ToList();

    public static OverviewData Overview(string? split)
    {
        var daily = Daily();
        return new OverviewData(
            Today: new Totals(140 * MB, 755 * MB),
            Week: new Totals(10 * GB, 44 * GB),
            Month: new Totals(32 * GB, 146 * GB),
            All: new Totals(120 * GB, 562 * GB),
            Coverage: new Coverage(daily[0].Date, daily[^1].Date, daily.Count),
            Peak: new Peak(daily[40].Date, 28 * GB),
            Daily: daily,
            SplitApp: split,
            SplitFocus: split is null ? 0 : 362 * GB,
            SplitOther: split is null ? 0 : 319 * GB,
            LatestDate: daily[^1].Date,
            MeanDaily: 6.0 * GB);
    }

    public static TimelineData Timeline()
    {
        var series = Apps.Append("Other").ToList();
        var points = Daily().Select(d => (d.Date, series.Select((_, i) => (long?)((i + 1) * 100 * MB)).ToArray())).ToList();
        return new TimelineData(Scope.Ranges.ToDictionary(d => d, d => new TimelineRange(points.TakeLast(Math.Min(d, points.Count)).ToList(), series)), Hourly(), new Dictionary<string, string>());
    }

    public static NetworkBreakdown Networks() => new(
        681 * GB,
        [(LinkKind.Wifi, 681 * GB), (LinkKind.Wired, 0)],
        [
            new NetworkRow("1", "HomeNet-5G", true, ["HomeNet"], 660 * GB),
            new NetworkRow("2", "Corner Café Guest", true, [], 12 * GB),
            new NetworkRow("3", "HomeNet", true, [], 4 * GB),
            new NetworkRow("4", "Library", true, [], 2 * GB),
            new NetworkRow("5", "Phone hotspot", true, [], 1 * GB),
            new NetworkRow("6", "Wi-Fi", false, [], 1 * GB),
            new NetworkRow("7", "Wi-Fi", false, [], 512 * MB),
            new NetworkRow("0", "No network profile", false, [], 512 * MB),
        ]);

    public static ByAppData ByApp()
    {
        var rows = Apps.Concat(["System and Windows Update", "Telegram", "Zoom", "Microsoft Store", "Git", "DNS Client", "Cryptographic Services", "Setup"])
            .Select((name, i) => new AppRow
            {
                Key = "placeholder-" + i,
                Name = name,
                BaseName = name,
                Kind = "path",
                Sent = (16 - i) * GB / 8,
                Received = (16 - i) * GB,
                Share = 100.0 / (i + 2),
                Rows = 1000 + i,
                Days = 90,
                // The last is too small for a page, as one usually is: that is
                // what puts the table's "Show remaining apps" button under it.
                Detailed = i < 15,
            }).ToList();
        return new ByAppData(rows, 681 * GB, 896 * MB, 682 * GB);
    }

    public static AppDetail App(string key) => new(
        key, "Microsoft Edge", "Microsoft Edge", "path", new Totals(8 * GB, 129 * GB), 20.2, 94, 2838,
        Day(99), Day(0), new Peak(Day(40), 2 * GB), Daily(), Hourly(),
        [new AppNetwork("1", "HomeNet-5G", 130 * GB), new AppNetwork("2", "Corner Café Guest", 6 * GB), new AppNetwork("3", "Wi-Fi, unnamed", 185 * MB)],
        [], []);

    /// <summary>More than one page of a log, so its pager is there: an hourly collector passes that in two days.</summary>
    private const int LongLog = 312;

    /// <param name="total">Every run logged, when known.</param>
    public static SyncData Sync(long? total)
    {
        var count = Math.Max(1, total ?? LongLog);
        var runs = Enumerable.Range(0, (int)Math.Min(count, Parts.RunsPageSize)).Select(i =>
        {
            var at = DateTime.UtcNow.AddDays(-7 * i).ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
            return new SyncRun(count - i, at, at, "success", 11000, 1200, 9800, at, at, "ok", 24000, null);
        }).ToList();
        return new SyncData(runs, count, runs[0], 1, 18315, new Coverage(Day(96), Day(0), 97), 0);
    }

    public static PhoneSyncData PhoneSync()
    {
        var uploads = Enumerable.Range(0, Parts.RunsPageSize).Select(i =>
        {
            var at = DateTime.UtcNow.AddHours(-6 * i).ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
            return new PhoneUpload(at, at, "success", 1500, 40, 120, null);
        }).ToList();
        return new PhoneSyncData(uploads, LongLog, uploads[0].ReceivedAt, 1, 0, uploads[0].ReceivedAt, 82000, 140, 180, 89);
    }

    public static TaskInfo Task() => new(true, false, DateTime.UtcNow, 0, DateTime.UtcNow.AddMinutes(15));
}
