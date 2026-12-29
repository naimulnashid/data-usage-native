namespace DataUsage.Core;

/// <summary>
/// How often Windows' usage database is read, and what counts as late for it.
/// Chosen in the settings menu, kept in the data folder's settings
/// (<see cref="DeviceSettings.ReadEveryHours"/>), and read afresh by every
/// collector run, so a change holds within 15 minutes.
/// </summary>
/// <remarks>
/// SRUM keeps a month or more, so any choice here is lossless; it trades how
/// fresh the figures are against writing, since each read shadow-copies the
/// Windows drive, copies 99 MB and writes a full backup.
/// </remarks>
public sealed record ReadSchedule(int Hours)
{
    public static readonly IReadOnlyList<int> Choices = [1, 3, 6, 12, 24];

    public static readonly ReadSchedule Default = new(6);

    /// <summary>The kept choice; anything the menu does not offer is the default.</summary>
    public static ReadSchedule From(int? hours) => hours is { } h && Choices.Contains(h) ? new(h) : Default;

    /// <summary>
    /// How long a successful read counts as current: a few minutes under, so
    /// that a run at the same minute past the hour finds the next one due.
    /// </summary>
    public TimeSpan Interval => TimeSpan.FromMinutes(Hours * 60 - 5);

    /// <summary>Past the schedule: a laptop that slept, and the task catches up on waking.</summary>
    public double LateHours => Hours + 2;

    /// <summary>Two reads missed: the tray says so once. Never sooner than six hours, which a closed lid explains.</summary>
    public double StalledHours => Math.Max(6, Hours * 2 + 2);

    /// <summary>The run catches up after sleep, so this long without one means the task itself has stopped.</summary>
    public double StaleHours => Math.Max(48, Hours * 3);

    /// <summary>"hour", "6 hours": what follows "every".</summary>
    public string Span => Hours == 1 ? "hour" : $"{Hours} hours";

    /// <summary>Whether a run reads SRUM, given how long ago the last good read was (null: never).</summary>
    public bool Due(TimeSpan? sinceSuccess, bool force) => force || sinceSuccess is not { } age || age >= Interval;
}
