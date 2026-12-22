using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using DataUsage.Core.Android;
using DataUsage.Core.Data;

namespace DataUsage.Core.Tests;

public sealed class PhoneSetupTests : IDisposable
{
    private const string Url = "https://example.supabase.co/functions/v1/inbox";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "DataUsageNative-setup-" + Guid.NewGuid().ToString("N"));
    private string Data => Path.Combine(_dir, "data");
    private string Keys => Path.Combine(_dir, "keys");

    private InboxSettings Create() => InboxSetup.Create(Url + "/", Keys, Data, allowSystemDrive: true);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static HttpClient Client(string? token)
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        if (token is not null) http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return http;
    }

    private static string At(PairingServer s, string path = PairingServer.PathOnServer) => $"http://127.0.0.1:{s.Port}{path}";

    [Fact]
    public void ANewKeyAndItsTokensOpenWhatAPhoneSeals()
    {
        var cfg = Create();
        Assert.Equal(Url, cfg.Url);
        var (drain, ingest) = Inbox.LoadTokens(cfg);
        Assert.Equal((64, 64), (drain.Length, ingest.Length));
        Assert.NotEqual(drain, ingest);
        using var key = Inbox.LoadKey(cfg.KeyPath!);
        var sealed_ = Inbox.Seal("hello"u8.ToArray(), Inbox.PublicKeyB64(key), ingest);
        Assert.Equal("hello", Encoding.UTF8.GetString(Inbox.Open(sealed_, key, ingest)));
    }

    [Fact]
    public void AnExistingKeyIsNeverReplaced()
    {
        var before = File.ReadAllText(Create().KeyPath!);
        Assert.Throws<InvalidOperationException>(() => Create());
        Assert.Equal(before, File.ReadAllText(Path.Combine(Keys, InboxSetup.KeyFile)));
    }

    [Fact]
    public void TheKeyIsRefusedInTheSyncedFolderAndOnTheWindowsDrive()
    {
        Assert.Throws<InvalidOperationException>(() => InboxSetup.Create(Url, Path.Combine(Data, "keys"), Data, allowSystemDrive: true));
        Assert.Throws<InvalidOperationException>(() => InboxSetup.Create(Url, Data, Data, allowSystemDrive: true));
        var system = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory)!, "nowhere-" + Guid.NewGuid().ToString("N"));
        Assert.Throws<InvalidOperationException>(() => InboxSetup.Create(Url, system, Data));
        Assert.False(Directory.Exists(system));
    }

    [Theory]
    [InlineData("http://example.supabase.co/functions/v1/inbox")]
    [InlineData("https://example.supabase.co")]
    [InlineData("https://example.supabase.co/inbox?x=1")]
    [InlineData("not an address")]
    public void AnAddressThatCannotBeAnInboxIsRefused(string url) => Assert.NotNull(InboxSetup.UrlProblem(url));

    [Fact]
    public void TheSqlCarriesDigestsAndNeitherToken()
    {
        // Digests as the inbox function compares them: SHA-256 of the bearer.
        var sql = InboxSetup.Sql("drain", "ingest");
        static string Sha(string s) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();
        Assert.Contains($"('data-usage', 'drain',  '{Sha("drain")}')", sql);
        Assert.Contains($"('data-usage', 'upload', '{Sha(Inbox.UploadBearer("ingest"))}')", sql);
        Assert.DoesNotContain("'ingest'", sql);
    }

    [Fact]
    public async Task APhoneWithTheTokenIsGivenTheInboxAndThisPcsKey()
    {
        var cfg = Create();
        using var server = PairingServer.Start(cfg, 0, IPAddress.Loopback);
        var seen = new TaskCompletionSource<PairingResult>();
        server.Answered += r => seen.TrySetResult(r);
        using var http = Client(Inbox.LoadTokens(cfg).Ingest);
        using var doc = JsonDocument.Parse(await http.GetStringAsync(At(server), TestContext.Current.CancellationToken));
        var inbox = doc.RootElement.GetProperty("inbox");
        Assert.True(doc.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal(Url, inbox.GetProperty("url").GetString());
        Assert.Equal(server.Fingerprint, inbox.GetProperty("fingerprint").GetString());
        Assert.Equal(server.Fingerprint, Inbox.Fingerprint(inbox.GetProperty("publicKey").GetString()!));
        Assert.Equal(PairingResult.Paired, await seen.Task);
    }

    [Fact]
    public async Task NothingIsGivenWithoutTheTokenAndGuessingLocksIt()
    {
        var cfg = Create();
        var cancel = TestContext.Current.CancellationToken;
        using var server = PairingServer.Start(cfg, 0, IPAddress.Loopback);
        using (var none = Client(null)) Assert.Equal(HttpStatusCode.Unauthorized, (await none.GetAsync(At(server), cancel)).StatusCode);
        using var wrong = Client("guess");
        for (var i = 0; i < 19; i++)
        {
            var res = await wrong.GetAsync(At(server), cancel);
            Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
            Assert.DoesNotContain("publicKey", await res.Content.ReadAsStringAsync(cancel));
        }
        // Locked, for the right token too: checking it would let a correct guess through.
        using var right = Client(Inbox.LoadTokens(cfg).Ingest);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await right.GetAsync(At(server), cancel)).StatusCode);
    }

    [Fact]
    public async Task ItServesOnePathAndTakesNoUploads()
    {
        var cfg = Create();
        var cancel = TestContext.Current.CancellationToken;
        using var server = PairingServer.Start(cfg, 0, IPAddress.Loopback);
        using var http = Client(Inbox.LoadTokens(cfg).Ingest);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync(At(server, "/"), cancel)).StatusCode);
        var post = await http.PostAsync(At(server), new ByteArrayContent(new byte[200_000]), cancel);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, post.StatusCode);
    }

    [Fact]
    public async Task ItStopsWithTheWindowAndMovesOffATakenPort()
    {
        var cfg = Create();
        var first = PairingServer.Start(cfg, 0, IPAddress.Loopback);
        using var second = PairingServer.Start(cfg, first.Port, IPAddress.Loopback);
        Assert.NotEqual(first.Port, second.Port);
        var url = At(first);
        first.Dispose();
        using var http = Client(Inbox.LoadTokens(cfg).Ingest);
        await Assert.ThrowsAsync<HttpRequestException>(() => http.GetAsync(url, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("192.168.1.20", true)]
    [InlineData("10.0.0.2", true)]
    [InlineData("172.31.0.1", true)]
    [InlineData("::ffff:192.168.1.20", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("8.8.8.8", false)]
    [InlineData("2001:db8::1", false)]
    public void OnlyPrivateAddressesAreAnswered(string address, bool expected) =>
        Assert.Equal(expected, PairingServer.IsPrivate(IPAddress.Parse(address)));

    [Fact]
    public void AReinstalledPhoneKeepsItsHistory()
    {
        using var t = new TestDb();
        static PhonePayload Upload(string id, long start, long rx) => new(id, "Phone", null, null, null, null, "1.6.0", 0,
            [new PhoneApp(10123, "com.example.app", "Example", false)], [new PhoneBucket(10123, start, "wifi", false, false, rx, 1, null)]);
        const long a = 1_790_000_000_000, b = a + 7_200_000;
        PhoneIngest.Ingest(t.Conn, Upload("old-device", a, 100));
        PhoneIngest.Ingest(t.Conn, Upload("old-device", b, 500));
        PhoneIngest.Ingest(t.Conn, Upload("new-device", b, 900));
        foreach (var (device, name) in new[] { ("old-device", "Old"), ("new-device", "New") })
            UsageDb.Exec(t.Conn, "INSERT INTO app_renames (device, app_key, name, updated_at) VALUES ($d, '10123', $n, '')", ("$d", device), ("$n", name));

        PhoneMerge.Merge(t.Conn, "old-device", "new-device");

        long Scalar(string sql)
        {
            using var cmd = t.Conn.CreateCommand();
            cmd.CommandText = sql;
            return Convert.ToInt64(cmd.ExecuteScalar());
        }
        Assert.Equal(1000, Scalar("SELECT SUM(rx_bytes) FROM android_usage_records WHERE device_id = 'new-device'"));
        Assert.Equal(1, Scalar("SELECT COUNT(*) FROM android_devices"));
        Assert.Equal(1, Scalar("SELECT COUNT(*) FROM app_renames WHERE device = 'new-device' AND name = 'New'"));
        Assert.All(PhoneMerge.Counts(t.Conn, "old-device"), c => Assert.Equal(0, c.Rows));
        Assert.Throws<InvalidOperationException>(() => PhoneMerge.Merge(t.Conn, "old-device", "new-device"));
    }
}
