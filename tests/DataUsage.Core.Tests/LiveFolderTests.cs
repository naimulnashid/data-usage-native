using DataUsage.Core.Data;
using Microsoft.Data.Sqlite;

namespace DataUsage.Core.Tests;

/// <summary>Where the working database is, and that losing it never costs the history.</summary>
public sealed class LiveFolderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "DataUsageNative-test-" + Guid.NewGuid().ToString("N"));
    private string Data => Path.Combine(_root, "data");
    private string Away => Path.Combine(_root, "away", "live");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private static long Rows(SqliteConnection db)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM usage_records";
        return (long)cmd.ExecuteScalar()!;
    }

    private void Seed(int rows = 20)
    {
        using var db = LiveFolder.Open(Data, allowSystemDrive: true);
        UsageDb.InsertRows(db, [.. Enumerable.Range(0, rows).Select(i => TestDb.Row($"2026-09-01T{i % 24:00}:01:00Z", 5, "DoSvc", i, i))]);
        Assert.Equal("ok", UsageDb.Backup(db, AppPaths.BackupPath(Data)));
    }

    [Fact]
    public void AnUnreadableSettingsFileIsNeverSavedOverWithDefaults()
    {
        new DeviceSettings { DeviceLabel = "My PC", ReadEveryHours = 1 }.Save(Data);
        Assert.Equal((1, "My PC"), (DeviceSettings.ForChange(Data).Schedule.Hours, DeviceSettings.ForChange(Data).DeviceLabel));
        File.WriteAllText(AppPaths.SettingsPath(Data), "{ half a file");
        Assert.Equal(6, DeviceSettings.Load(Data).Schedule.Hours);
        Assert.Throws<IOException>(() => DeviceSettings.ForChange(Data));
    }

    [Fact]
    public void AMissingDatabaseIsRestoredNotStartedEmpty()
    {
        Seed();
        Directory.Delete(AppPaths.DefaultLiveDir(Data), true);
        var said = "";
        using var db = LiveFolder.Open(Data, true, s => said = s);
        Assert.Equal(20, Rows(db));
        Assert.Contains("restored", said);
    }

    [Fact]
    public void AnOldWalIsNotReplayedIntoTheRestoredDatabase()
    {
        Seed();
        var path = AppPaths.DatabasePath(Data);
        File.Delete(path);
        File.WriteAllBytes(path + "-wal", new byte[4096]);
        using var db = LiveFolder.Open(Data, true);
        Assert.Equal(20, Rows(db));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.orphan-*"));
    }

    [Fact]
    public void ADamagedBackupIsNotReplacedByAnEmptyDatabase()
    {
        Seed();
        var path = AppPaths.DatabasePath(Data);
        File.Delete(path);
        File.WriteAllText(AppPaths.BackupPath(Data), new string('x', 9000));
        Assert.ThrowsAny<Exception>(() => LiveFolder.Open(Data, true));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void AShorterHistoryNeverReplacesTheBackup()
    {
        Seed();
        var fresh = Path.Combine(_root, "fresh.db");
        using (var db = UsageDb.Open(fresh, true))
        {
            UsageDb.InsertRows(db, [TestDb.Row("2026-09-02T10:01:00Z", 5, "DoSvc", 1, 1)]);
            Assert.StartsWith("failed: kept the existing backup", UsageDb.Backup(db, AppPaths.BackupPath(Data)));
        }
        using var kept = UsageDb.OpenRead(AppPaths.BackupPath(Data));
        Assert.Equal(20, Rows(kept));
    }

    [Fact]
    public void AMoveIsFollowedAndSurvivesAReset()
    {
        Seed();
        new DeviceSettings { DeviceLabel = "My PC" }.Save(Data);
        var (from, to) = LiveFolder.Move(Data, Away, true);
        Assert.Equal(to, AppPaths.DatabasePath(Data));
        Assert.True(File.Exists(from));
        Assert.Equal("My PC", DeviceSettings.Load(Data).DeviceLabel);
        using (var db = LiveFolder.Open(Data, true)) Assert.Equal(20, Rows(db));

        // The live folder's drive wiped too: the setting and backup are enough.
        Directory.Delete(Path.Combine(_root, "away"), true);
        using (var db = LiveFolder.Open(Data, true)) Assert.Equal(20, Rows(db));
        Assert.True(File.Exists(to));
        var acl = new DirectoryInfo(Away).GetAccessControl();
        Assert.True(acl.AreAccessRulesProtected);
    }

    [Fact]
    public void AMoveRefusesToOverwriteAndCanBeUndone()
    {
        Seed();
        var (from, _) = LiveFolder.Move(Data, Away, true);
        Assert.Throws<InvalidOperationException>(() => LiveFolder.Move(Data, Away, true));
        Assert.Throws<InvalidOperationException>(() => LiveFolder.Move(Data, null, true)); // the old copy is there
        File.Delete(from);
        Assert.Equal(from, LiveFolder.Move(Data, null, true).To);
        Assert.Null(DeviceSettings.Load(Data).LiveDir);
    }

    [Fact]
    public void AnUnreadableSettingsFileIsNotReadAsNoSetting()
    {
        Seed();
        File.WriteAllText(AppPaths.SettingsPath(Data), "{ half a fi");
        Assert.Throws<IOException>(() => AppPaths.DatabasePath(Data));
        Assert.Throws<IOException>(() => LiveFolder.Open(Data, true));
    }
}
