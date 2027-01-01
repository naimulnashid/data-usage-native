using DataUsage.Core.Android;
using DataUsage.Core.Srum;
using Microsoft.Data.Sqlite;

namespace DataUsage.Cli;

/// <summary>
/// The demo's phone: 90 days of an invented Pixel 8, sent in weekly uploads
/// through the real ingest. It shares the demo PC's days, so it is on the same
/// café Wi-Fi at the same hours, and relays the PC's hotspot traffic as tethering.
/// </summary>
internal static class DemoPhone
{
    private const string DeviceId = "demo-phone-7f3a9c21";
    private const double MB = 1024 * 1024, GB = 1024 * MB;
    private const int Days = 90;
    private static readonly TimeSpan Bucket = TimeSpan.FromHours(2);

    private sealed record App(long Uid, string Package, string Label, double PerDay, double Chance, int[] Peak, double Up,
        bool System = false, bool WifiOnly = false, bool MobileOnly = false);

    public const string Slug = "pixel-8";

    private static int[] Range(int a, int b) => [.. Enumerable.Range(a, b - a + 1)];

    private static readonly App[] Apps =
    [
        new(10151, "com.google.android.youtube", "YouTube", 420 * MB, 0.9, Range(19, 23), 0.03),
        new(10233, "com.netflix.mediaclient", "Netflix", 1.1 * GB, 0.18, Range(20, 23), 0.01, WifiOnly: true),
        new(10198, "com.spotify.music", "Spotify", 70 * MB, 0.8, [8, 9, 17, 18], 0.03),
        new(10205, "com.instagram.android", "Instagram", 260 * MB, 0.85, [12, 13, 21, 22], 0.08),
        new(10167, "com.android.chrome", "Chrome", 110 * MB, 0.9, Range(9, 22), 0.06),
        new(10212, "com.whatsapp", "WhatsApp", 60 * MB, 0.98, Range(9, 22), 0.35),
        new(10177, "com.google.android.apps.maps", "Maps", 25 * MB, 0.4, [8, 9, 17, 18], 0.1, MobileOnly: true),
        new(10120, "com.google.android.gms", "Google Play services", 45 * MB, 1, Range(0, 23), 0.2, System: true),
        new(10131, "com.android.vending", "Google Play Store", 380 * MB, 0.3, Range(1, 5), 0.01, System: true, WifiOnly: true),
        new(1000, "android", "Android System", 8 * MB, 1, Range(0, 23), 0.3, System: true),
    ];

    public static IReadOnlyList<string> Labels { get; } = [.. Apps.Select(a => a.Label), "Settings"];

    /// <param name="onWifi">Whether the phone is on Wi-Fi at a local time.</param>
    /// <param name="hotspot">The PC's hours on the phone's hotspot: when, received, sent.</param>
    public static void Write(SqliteConnection db, DateTime now, Func<DateTime, bool> onWifi, IEnumerable<(DateTime T, long Rx, long Tx)> hotspot, Func<double> rand)
    {
        double Between(double lo, double hi) => lo + rand() * (hi - lo);
        var buckets = new SortedDictionary<(DateTime Start, long Uid, string Network), (long Rx, long Tx)>();
        void Add(long uid, DateTime start, bool wifi, double rx, double tx)
        {
            var key = (start, uid, wifi ? "wifi" : "mobile");
            var b = buckets.GetValueOrDefault(key);
            buckets[key] = (b.Rx + (long)Math.Round(rx), b.Tx + (long)Math.Round(tx));
        }

        // Android's buckets are 2 hours, from midnight UTC.
        static DateTime Floor(DateTime local)
        {
            var utc = local.ToUniversalTime();
            return new DateTime(utc.Ticks - utc.Ticks % Bucket.Ticks, DateTimeKind.Utc).ToLocalTime();
        }
        var first = now.Date.AddDays(1 - Days);
        for (var day = first; day <= now.Date; day = day.AddDays(1))
        {
            var starts = Enumerable.Range(0, 13).Select(i => Floor(day.AddHours(i * 2 + 1.9))).Distinct()
                .Where(s => s.Date == day && s + Bucket <= now.AddHours(-1)).ToList();
            foreach (var app in Apps)
            {
                if (rand() >= app.Chance) continue;
                var bytes = app.PerDay * Math.Exp((rand() - 0.5) * 1.2);
                var weights = starts.Select(s =>
                {
                    var wifi = onWifi(s);
                    var w = (app.Peak.Contains(s.Hour) || app.Peak.Contains(s.Hour + 1) ? 3 : 0.3) * Between(0.6, 1.4);
                    if (s.Hour < 7 && !app.System) w *= 0.05;
                    if (app.WifiOnly && !wifi) w = 0;
                    if (app.MobileOnly && wifi) w *= 0.2;
                    return (Start: s, Wifi: wifi, Weight: w);
                }).ToList();
                var total = weights.Sum(w => w.Weight);
                if (total <= 0) continue;
                foreach (var (start, wifi, weight) in weights)
                {
                    var share = bytes * weight / total;
                    if (share < 8 * 1024) continue;
                    var up = Math.Min(0.9, app.Up * Between(0.7, 1.3));
                    Add(app.Uid, start, wifi, share * (1 - up), share * up);
                }
            }
        }
        // Tethering, uid -5: the same bytes are already the PC's, which is the
        // double count the app keeps apart.
        foreach (var (t, rx, tx) in hotspot)
            if (t >= first) Add(-5, Floor(t), wifi: false, rx * 1.02, tx * 1.02);

        List<PhoneApp> apps = [.. Apps.Select(a => new PhoneApp(a.Uid, a.Package, a.Label, a.System)), new PhoneApp(1000, "com.android.settings", "Settings", true)];
        var uploads = new List<DateTime>();
        for (var t = first.AddDays(1.25); t < now.AddDays(-1); t = t.AddDays(7)) uploads.Add(t);
        uploads.Add(now.AddMinutes(-40));
        var from = DateTime.MinValue;
        foreach (var at in uploads)
        {
            List<PhoneBucket> batch = [.. buckets.Where(b => b.Key.Start >= from && b.Key.Start + Bucket <= at && b.Value.Rx + b.Value.Tx > 0)
                .Select(b => new PhoneBucket(b.Key.Uid, new DateTimeOffset(b.Key.Start).ToUnixTimeMilliseconds(), b.Key.Network, b.Key.Network == "mobile", false, b.Value.Rx, b.Value.Tx, null))];
            if (batch.Count == 0) continue;
            var version = at < now.AddDays(-60) ? "1.4" : at < now.AddDays(-5) ? "1.5.2" : "1.6.0";
            var payload = new PhonePayload(DeviceId, "Pixel 8", "Google", "Pixel 8", "15", 35, version,
                (int)TimeZoneInfo.Local.GetUtcOffset(at).TotalMinutes, apps, batch);
            var outcome = PhoneIngest.Ingest(db, payload);
            PhoneIngest.LogSync(db, DeviceId, "success", outcome, batch.Count, version,
                receivedAt: SrumFields.IsoUtc(at.ToUniversalTime()), landedAt: SrumFields.IsoUtc(at.AddMinutes(Between(2, 14)).ToUniversalTime()));
            // The next read starts at the newest bucket sent, which may have been partial.
            from = DateTimeOffset.FromUnixTimeMilliseconds(batch.Max(b => b.Start)).LocalDateTime;
            // One that failed, a few hours after a good one; the next carried what it held.
            if (uploads.IndexOf(at) == uploads.Count - 4)
                PhoneIngest.LogSync(db, DeviceId, "failed", bucketsSent: 38, appVersion: version, error: "the upload was cut short: unexpected end of data",
                    receivedAt: SrumFields.IsoUtc(at.AddHours(5).ToUniversalTime()), landedAt: SrumFields.IsoUtc(at.AddHours(5.1).ToUniversalTime()));
        }
        Console.WriteLine($"  phone   {uploads.Count} uploads, {buckets.Count} buckets");
    }
}
