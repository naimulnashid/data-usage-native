using DataUsage.Core.Data;
using Microsoft.Data.Sqlite;

namespace DataUsage.Core.Android;

/// <summary>
/// Folds one phone's history into another device id.
/// </summary>
/// <remarks>
/// The phone app's id is a random one in its own settings, so uninstalling the
/// app forgets it and the reinstalled app reports as a new phone. The merge
/// goes INTO the id the phone reports under now, so the app needs no change.
/// Collisions follow the ingest: a bucket both ids hold keeps the larger
/// reading (a reinstalled app re-sends ~90 days, so most of them collide), and
/// a rename, colour, hide or merge already on the new id wins over the old one's.
/// </remarks>
public static class PhoneMerge
{
    private static readonly string[] Prefs = ["app_renames", "app_colors", "app_hidden", "app_merges"];

    public static IReadOnlyList<(string Table, long Rows)> Counts(SqliteConnection db, string from) =>
    [
        .. new[] { "android_usage_records", "android_ssid_usage", "android_apps", "android_sync_log" }.Select(t => (t, Count(db, t, "device_id", from))),
        .. Prefs.Select(t => (t, Count(db, t, "device", from))),
    ];

    private static long Count(SqliteConnection db, string table, string column, string id)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = $"SELECT COUNT(*) FROM {table} WHERE {column} = $id";
        cmd.Parameters.AddWithValue("$id", id);
        return (long)cmd.ExecuteScalar()!;
    }

    public static void Merge(SqliteConnection db, string from, string into)
    {
        if (from == into) throw new InvalidOperationException("from and into are the same phone");
        foreach (var id in new[] { from, into })
            if (Count(db, "android_devices", "device_id", id) == 0) throw new InvalidOperationException($"no such phone: {id}");

        UsageDb.Exec(db, "BEGIN IMMEDIATE");
        try
        {
            void Run(string sql) => UsageDb.Exec(db, sql, [.. new[] { ("$from", (object?)from), ("$into", into) }.Where(p => sql.Contains(p.Item1))]);

            // WHERE is required before ON CONFLICT in an INSERT ... SELECT, or
            // SQLite reads the ON as a join constraint.
            Run("""
                INSERT INTO android_usage_records (device_id, uid, bucket_start_utc, local_date, local_hour, network, metered, roaming, rx_bytes, tx_bytes, ingested_at)
                SELECT $into, uid, bucket_start_utc, local_date, local_hour, network, metered, roaming, rx_bytes, tx_bytes, ingested_at
                  FROM android_usage_records WHERE device_id = $from
                ON CONFLICT(device_id, uid, bucket_start_utc, network, metered, roaming)
                DO UPDATE SET rx_bytes = MAX(rx_bytes, excluded.rx_bytes), tx_bytes = MAX(tx_bytes, excluded.tx_bytes)
                """);
            Run("DELETE FROM android_usage_records WHERE device_id = $from");
            Run("""
                INSERT INTO android_ssid_usage (device_id, uid, bucket_start_utc, local_date, local_hour, ssid, metered, rx_bytes, tx_bytes, ingested_at)
                SELECT $into, uid, bucket_start_utc, local_date, local_hour, ssid, metered, rx_bytes, tx_bytes, ingested_at
                  FROM android_ssid_usage WHERE device_id = $from
                ON CONFLICT(device_id, uid, bucket_start_utc, ssid, metered)
                DO UPDATE SET rx_bytes = MAX(rx_bytes, excluded.rx_bytes), tx_bytes = MAX(tx_bytes, excluded.tx_bytes)
                """);
            Run("DELETE FROM android_ssid_usage WHERE device_id = $from");
            // The new id's label wins: it is what the phone reports today.
            Run("""
                INSERT INTO android_apps (device_id, uid, package, label, is_system, user_profile, first_seen, last_seen)
                SELECT $into, uid, package, label, is_system, user_profile, first_seen, last_seen
                  FROM android_apps WHERE device_id = $from
                ON CONFLICT(device_id, uid, package)
                DO UPDATE SET first_seen = MIN(first_seen, excluded.first_seen), last_seen = MAX(last_seen, excluded.last_seen)
                """);
            Run("DELETE FROM android_apps WHERE device_id = $from");
            Run("UPDATE android_sync_log SET device_id = $into WHERE device_id = $from");
            foreach (var table in Prefs)
            {
                Run($"UPDATE OR IGNORE {table} SET device = $into WHERE device = $from");
                Run($"DELETE FROM {table} WHERE device = $from");
            }
            Run("UPDATE android_devices SET first_seen = MIN(first_seen, (SELECT first_seen FROM android_devices WHERE device_id = $from)) WHERE device_id = $into");
            Run("DELETE FROM android_devices WHERE device_id = $from");
            UsageDb.Exec(db, "COMMIT");
        }
        catch
        {
            UsageDb.Exec(db, "ROLLBACK");
            throw;
        }
    }
}
