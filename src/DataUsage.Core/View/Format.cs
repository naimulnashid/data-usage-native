using System.Globalization;

namespace DataUsage.Core.View;

/// <summary>
/// Formatting. Every number drawn from here is rendered with tabular figures,
/// so digits keep their width during count-ups.
/// </summary>
public static class Format
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly string[] Units = ["KB", "MB", "GB", "TB", "PB"];
    private static readonly string[] MonthNames = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

    /// <summary>Binary units, matching what Windows' Data usage page reports.</summary>
    public static string Bytes(double bytes, int? decimals = null)
    {
        var abs = Math.Abs(bytes);
        if (abs < 1024) return $"{Math.Round(bytes).ToString(Inv)} B";
        var value = bytes / 1024;
        var i = 0;
        while (Math.Abs(value) >= 1024 && i < Units.Length - 1)
        {
            value /= 1024;
            i++;
        }
        var d = decimals ?? (Math.Abs(value) >= 100 ? 0 : Math.Abs(value) >= 10 ? 1 : 2);
        return $"{value.ToString("F" + d, Inv)} {Units[i]}";
    }

    /// <summary>Number and unit apart, so the unit can be styled smaller.</summary>
    public static (string Value, string Unit) SplitBytes(double bytes)
    {
        var s = Bytes(bytes);
        var idx = s.LastIndexOf(' ');
        return (s[..idx], s[(idx + 1)..]);
    }

    public static string Percent(double n, int decimals = 1) => n.ToString("F" + decimals, Inv) + "%";

    public static string Count(long n) => n.ToString("N0", CultureInfo.GetCultureInfo("en-US"));

    /// <summary>"2026-08-21" to "21 Aug": the worded date of axes, heads and tooltips, day first.</summary>
    public static string DayShort(string iso)
    {
        if (!DateOnly.TryParseExact(iso, "yyyy-MM-dd", Inv, DateTimeStyles.None, out var d)) return iso;
        return $"{d.Day} {MonthNames[d.Month - 1]}";
    }

    /// <summary>"2026-08-21" to "Thursday, 21 August 2026".</summary>
    public static string DayLong(string iso)
    {
        if (!DateOnly.TryParseExact(iso, "yyyy-MM-dd", Inv, DateTimeStyles.None, out var d)) return iso;
        return d.ToString("dddd, d MMMM yyyy", CultureInfo.GetCultureInfo("en-GB"));
    }

    /// <summary>"2026-08-21 14:05" in local time: tables and logs take ISO dates.</summary>
    public static string DateTimeLocal(string iso) =>
        TryInstant(iso, out var t) ? t.ToLocalTime().ToString("yyyy-MM-dd HH:mm", Inv) : iso;

    public static bool TryInstant(string iso, out DateTime utc)
    {
        var ok = DateTime.TryParse(iso, Inv, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out utc);
        return ok;
    }

    public static string Relative(double hours)
    {
        // Rounded first, then compared, so 59.7 minutes is not "60 min ago"
        // and a fresh sync is not "0 min ago". Screen Time Native has the same.
        var minutes = Math.Round(hours * 60);
        if (minutes < 1) return "just now";
        if (minutes < 60) return $"{minutes.ToString(Inv)} min ago";
        if (hours < 24) return $"{Math.Round(hours).ToString(Inv)}h ago";
        var days = hours / 24;
        return days < 2 ? "yesterday" : $"{Math.Round(days).ToString(Inv)} days ago";
    }

    public static string Duration(long? ms) =>
        ms is null ? "—" : ms < 1000 ? $"{ms} ms" : $"{(ms.Value / 1000.0).ToString("F1", Inv)} s";

    /// <summary>"05:00".</summary>
    public static string Hour(int hour) => $"{hour:00}:00";
}

/// <summary>
/// A chart's values in one binary unit, the unit of its largest value, so the
/// value axis ticks on round figures ("5 GB", "10 GB"): Onyx's tick
/// arithmetic (<see cref="ChartScale.NiceTicks"/>) is decimal, and bytes
/// handed to it raw tick at 6.05 GB.
/// </summary>
public sealed record ByteScale(double Divisor, string Unit)
{
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB", "PB"];

    public static ByteScale For(double maxBytes)
    {
        var i = 0;
        var v = Math.Abs(maxBytes);
        while (v >= 1024 && i < Units.Length - 1)
        {
            v /= 1024;
            i++;
        }
        return new ByteScale(Math.Pow(1024, i), Units[i]);
    }

    /// <summary>Bytes in this unit, to hand a chart.</summary>
    public double Of(double bytes) => bytes / Divisor;

    /// <summary>A charted value back to its full figure: "13.4 GB".</summary>
    public string Bytes(double value) => Format.Bytes(value * Divisor);

    /// <summary>An axis tick: "10 GB", "2.5 GB".</summary>
    public string Tick(double value) =>
        $"{value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)} {Unit}";
}

