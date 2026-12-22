using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DataUsage.Core.Android;

/// <summary>What a request to <see cref="PairingServer"/> came to.</summary>
public enum PairingResult { Paired, WrongToken, Locked }

/// <summary>
/// Answers a phone's "Set up from the PC", over the home network, while the
/// Add a phone window is open: where the inbox is, and this PC's public key.
/// </summary>
/// <remarks>
/// <para><b>The key reaches the phone from this PC, never from the inbox.</b>
/// The inbox is the one party that must not be able to put its own key in the
/// way, so the phone has to ask here, once.</para>
/// <para>One GET on one path is all it serves, to private addresses, behind the
/// ingest token; it takes no uploads and reads no usage. The path is the one
/// the phone app has always asked, so an app from before this server existed
/// works too. It stops answering after <see cref="MaxWrong"/> wrong tokens, and
/// for good when the window closes.</para>
/// </remarks>
public sealed class PairingServer : IDisposable
{
    public const int DefaultPort = 7843;
    public const string PathOnServer = "/api/android/ingest";
    private const int MaxWrong = 20;
    private const int MaxHeaderBytes = 8 * 1024;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _slots = new(8);
    private readonly byte[] _tokenHash;
    private readonly string _answer;
    private int _wrong;

    public int Port { get; }
    public string Fingerprint { get; }

    /// <summary>Raised on a worker thread for each answered phone or refused token.</summary>
    public event Action<PairingResult>? Answered;

    private PairingServer(TcpListener listener, string url, string publicKey, string ingestToken)
    {
        _listener = listener;
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        Fingerprint = Inbox.Fingerprint(publicKey);
        _tokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(ingestToken));
        _answer = JsonSerializer.Serialize(new { ok = true, database = true, inbox = new { url, publicKey, fingerprint = Fingerprint } });
        _ = AcceptAsync();
    }

    /// <summary>Starts on <paramref name="port"/>, or on a free one when something else holds it.</summary>
    public static PairingServer Start(InboxSettings cfg, int port = DefaultPort, IPAddress? address = null)
    {
        var (_, ingest) = Inbox.LoadTokens(cfg);
        using var key = Inbox.LoadKey(cfg.KeyPath!);
        var publicKey = Inbox.PublicKeyB64(key);
        TcpListener Listen(int p)
        {
            // Exclusive: Windows would otherwise let two programs share the port, and the phone reach either.
            var l = new TcpListener(address ?? IPAddress.Any, p) { ExclusiveAddressUse = true };
            l.Start();
            return l;
        }
        TcpListener listener;
        try { listener = Listen(port); }
        catch (SocketException) { listener = Listen(0); }
        return new PairingServer(listener, cfg.Url!.TrimEnd('/'), publicKey, ingest);
    }

    /// <summary>This PC's addresses on a home network: private IPv4, on an adapter that has a gateway.</summary>
    public static IReadOnlyList<string> LanAddresses() =>
    [
        .. NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
            .Select(n => n.GetIPProperties())
            .Where(p => p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
            .SelectMany(p => p.UnicastAddresses)
            .Select(a => a.Address)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork && IsPrivate(a) && !IPAddress.IsLoopback(a))
            .Select(a => a.ToString())
            .Distinct(),
    ];

    /// <summary>10/8, 172.16/12, 192.168/16, link-local and loopback.</summary>
    public static bool IsPrivate(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address)) return true;
        if (address.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = address.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254);
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_stop.Token); }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException) { return; }
            catch (SocketException) { continue; }
            if (!_slots.Wait(0))
            {
                client.Dispose();
                continue;
            }
            _ = Task.Run(async () =>
            {
                try { using (client) await ServeAsync(client); }
                catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException) { }
                finally { _slots.Release(); }
            });
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        if (client.Client.RemoteEndPoint is not IPEndPoint remote || !IsPrivate(remote.Address)) return;
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        patience.CancelAfter(Patience);
        var stream = client.GetStream();
        if (await ReadHeadAsync(stream, patience.Token) is not { } head) return;

        var lines = head.Split("\r\n");
        var request = lines[0].Split(' ');
        var (status, body) = request.Length < 2 ? ("400 Bad Request", Error("bad request"))
            : request[1].Split('?')[0] != PathOnServer ? ("404 Not Found", Error("not found"))
            : Answer(request[0], lines);
        var bytes = Encoding.UTF8.GetBytes(body);
        await stream.WriteAsync(Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {status}\r\nContent-Type: application/json\r\nContent-Length: {bytes.Length}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n"), patience.Token);
        await stream.WriteAsync(bytes, patience.Token);
        // Let the phone read the answer before the socket goes: closing over an
        // unread upload body would reset the connection and lose it.
        client.Client.Shutdown(SocketShutdown.Send);
        var rest = new byte[4096];
        while (await stream.ReadAsync(rest, patience.Token) > 0) { }
    }

    private (string Status, string Body) Answer(string method, string[] lines)
    {
        if (Volatile.Read(ref _wrong) >= MaxWrong)
        {
            Answered?.Invoke(PairingResult.Locked);
            return ("429 Too Many Requests", Error("Too many wrong tokens. Close and reopen Add a phone on the PC."));
        }
        var auth = lines.Skip(1).FirstOrDefault(l => l.StartsWith("authorization:", StringComparison.OrdinalIgnoreCase))?["authorization:".Length..].Trim() ?? "";
        var token = auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? auth["Bearer ".Length..].Trim() : "";
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(token)), _tokenHash))
        {
            Interlocked.Increment(ref _wrong);
            Answered?.Invoke(PairingResult.WrongToken);
            return ("401 Unauthorized", Error("The token does not match the one shown on the PC."));
        }
        if (method != "GET") return ("405 Method Not Allowed", Error("This PC takes uploads through the cloud inbox. Press Set up under Cloud inbox first."));
        Answered?.Invoke(PairingResult.Paired);
        return ("200 OK", _answer);
    }

    private static string Error(string message) => JsonSerializer.Serialize(new { ok = false, error = message });

    /// <summary>The request line and headers, or null for one that never ends or is too long.</summary>
    private static async Task<string?> ReadHeadAsync(NetworkStream stream, CancellationToken cancel)
    {
        var buffer = new byte[MaxHeaderBytes];
        var n = 0;
        while (n < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(n), cancel);
            if (read == 0) return null;
            n += read;
            var end = buffer.AsSpan(0, n).IndexOf("\r\n\r\n"u8);
            if (end >= 0) return Encoding.ASCII.GetString(buffer, 0, end);
        }
        return null;
    }

    public void Dispose()
    {
        if (_stop.IsCancellationRequested) return;
        _stop.Cancel();
        _listener.Stop();
    }
}
