using DataUsage.Core.Srum;
using DataUsage.Core.View;

namespace DataUsage.Core.Query;

public readonly record struct Totals(long Sent, long Received)
{
    public long Total => Sent + Received;
    public static readonly Totals Empty = new(0, 0);
}

/// <summary>The range the page shows, counted back from the newest day held.</summary>
public readonly record struct Scope(int Days)
{
    /// <summary>
    /// "All": a century rather than a sentinel, so every query keeps the same
    /// <c>local_date &gt;= ?</c> comparison and there is no special case to forget.
    /// </summary>
    public const int AllDays = 36500;

    public static readonly int[] Ranges = [7, 30, 90, AllDays];

    public static Scope All => new(AllDays);

    /// <summary>
    /// What a chart's range menu opens on. Pages are not scoped any more
    /// (0.3.0): every figure covers all history, and only Daily by app and an
    /// app's Daily usage carry a range of their own.
    /// </summary>
    public const int DefaultChartDays = 30;

    public bool IsAll => Days >= AllDays;

    public string Label => IsAll ? "All" : $"{Days}d";
}

public sealed record Coverage(string First, string Last, int Days);

public sealed record Peak(string Date, long Total);

public sealed record OverviewData(
    Totals Today,
    Totals Week,
    Totals Month,
    Totals All,
    Coverage? Coverage,
    Peak? Peak,
    IReadOnlyList<DailyPoint> Daily,
    string? SplitApp,
    long SplitFocus,
    long SplitOther,
    string? LatestDate,
    double MeanDaily);

public sealed class AppRow
{
    public required string Key { get; init; }
    public required string Name { get; init; }
    /// <summary>The name without the user's rename.</summary>
    public required string BaseName { get; init; }
    public required string Kind { get; init; }
    public long Sent { get; set; }
    public long Received { get; set; }
    public long Total => Sent + Received;
    public double Share { get; set; }
    public long Rows { get; set; }
    public int Days { get; set; }
    public bool Detailed { get; set; }
    /// <summary>Hidden from the By App page by the user; still counted everywhere.</summary>
    public bool Hidden { get; set; }
}

/// <param name="Tethering">A phone's traffic relayed for other devices: kept out of every figure, since a PC tethering off the phone counts it too. Always 0 for the PC.</param>
public sealed record ByAppData(IReadOnlyList<AppRow> Apps, long NamedTotal, long Unattributed, long HeadlineTotal, long Tethering = 0);

public sealed record AppNetwork(string Id, string Label, long Bytes);

public sealed record AppIdentity(string Identity, string Kind, long Bytes);

/// <param name="MergedFrom">The family the user merged this program in with (key, name), which the page can separate again; null when built in.</param>
public sealed record AppMember(string Key, string Name, long Bytes, int Days, (string Key, string Name)? MergedFrom = null);

public sealed record AppDetail(
    string Key,
    string Name,
    string BaseName,
    string Kind,
    Totals Totals,
    double Share,
    int Days,
    long Rows,
    string? First,
    string? Last,
    Peak? Peak,
    IReadOnlyList<DailyPoint> Daily,
    IReadOnlyList<HourPoint> Hourly,
    IReadOnlyList<AppNetwork> Networks,
    IReadOnlyList<AppIdentity> Identities,
    IReadOnlyList<AppMember> Members);

/// <summary>One range's stack: its own top apps, so the band that dominates is that period's.</summary>
public sealed record TimelineRange(
    /// <summary>Per day, bytes per series in <see cref="Series"/> order; null on a day never collected.</summary>
    IReadOnlyList<(string Date, long?[] Values)> Points,
    IReadOnlyList<string> Series);

/// <summary>
/// Daily by app for every range in the chart's menu (keyed by days), hour of
/// day over all history, and the shown name to key of each app with a detail
/// page, for the chart's legend to link to.
/// </summary>
public sealed record TimelineData(
    IReadOnlyDictionary<int, TimelineRange> Ranges,
    IReadOnlyList<HourPoint> Hourly,
    IReadOnlyDictionary<string, string> Pages)
{
    /// <summary>
    /// <see cref="Pages"/> from the chart's own per-day rows, so the page needs
    /// no second read. Two of a phone's uids can share a label: the larger wins.
    /// </summary>
    public static Dictionary<string, string> PagesOf(IEnumerable<(string Date, string Key, string Name, long Bytes)> rows, Func<long, int, bool> earns)
    {
        var pages = new Dictionary<string, string>();
        foreach (var app in rows.GroupBy(r => r.Key).Select(g => (g.Key, g.First().Name, Total: g.Sum(r => r.Bytes), Days: g.Select(r => r.Date).Distinct().Count())).OrderByDescending(a => a.Total))
            if (earns(app.Total, app.Days)) pages.TryAdd(app.Name, app.Key);
        return pages;
    }
}

public sealed record SyncRun(
    long Id,
    string StartedAt,
    string? FinishedAt,
    string Status,
    long RowsRead,
    long RowsInserted,
    long RowsSkipped,
    string? SrumOldestUtc,
    string? SrumNewestUtc,
    string? BackupStatus,
    long? DurationMs,
    string? Error);

/// <summary>How the collections are going, which is all the tray asks of the run log.</summary>
public sealed record RunHealth(SyncRun? Newest, SyncRun? LastSuccess, double? HoursSinceSuccess, long ConsecutiveFailures);

public sealed record SyncData(
    IReadOnlyList<SyncRun> Runs,
    long TotalRuns,
    SyncRun? LastSuccess,
    double? HoursSinceSuccess,
    long TotalRows,
    Coverage? Coverage,
    long ConsecutiveFailures)
{
    /// <summary>Past the six-hour schedule: a laptop that slept, and the task catches up on waking.</summary>
    public const double LateHours = 8;

    /// <summary>Two reads missed: the tray says so once.</summary>
    public const double StalledHours = 14;

    /// <summary>The run catches up after sleep, so two days without one means the task itself has stopped.</summary>
    public const double StaleHours = 48;

    /// <summary>One failed run is noise; two in a row is not.</summary>
    public const int BrokenRuns = 2;

    public RecentErrors Errors { get; init; } = RecentErrors.None;

    /// <summary>What the sidebar marks on this PC: Sync Status' own two alarms. Null when neither is up.</summary>
    public DeviceProblem? Problem(DateTime nowUtc) =>
        ConsecutiveFailures >= BrokenRuns ? new("collector is failing", true)
        : LastSuccess is { } ok && Format.TryInstant(ok.StartedAt, out var at) && (nowUtc - at).TotalHours is var h and > StaleHours ? new($"last collected {Format.Relative(h)}", true)
        : null;
}

/// <param name="Failing">Something is broken, rather than only late.</param>
public sealed record DeviceProblem(string Text, bool Failing);

/// <summary>
/// Runs or uploads that failed in the last <see cref="Days"/> days, newest
/// first, whichever page of the history is open. Bounded, because they sit
/// above that history: one from last spring would never leave.
/// </summary>
/// <param name="Shown">The newest few.</param>
/// <param name="Total">How many there were.</param>
public sealed record RecentErrors(IReadOnlyList<(string At, string Error)> Shown, long Total)
{
    public const int Days = 7;
    public const int Max = 5;
    public static readonly RecentErrors None = new([], 0);

    /// <summary>The oldest instant that counts, as the logs store one.</summary>
    public static string Since(DateTime nowUtc) => SrumFields.IsoUtc(nowUtc.AddDays(-Days));
}

public enum LinkKind
{
    Wifi,
    Wired,
    Mobile,
    Other,
}

public sealed record NetworkRow(string Id, string Label, bool Named, IReadOnlyList<string> Aliases, long Total, LinkKind Kind = LinkKind.Wifi);

public sealed record NetworkBreakdown(long Total, IReadOnlyList<(LinkKind Kind, long Total)> ByKind, IReadOnlyList<NetworkRow> Networks);

public sealed record ProfileOption(string Id, string Label, bool Named, IReadOnlyList<string> Aliases, long Bytes, string InterfaceType);
