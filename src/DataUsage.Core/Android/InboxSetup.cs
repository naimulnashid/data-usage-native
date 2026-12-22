using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace DataUsage.Core.Android;

/// <summary>
/// Making this PC the one the phones report to: its key, its two tokens, and
/// the SQL that tells the inbox about them.
/// </summary>
/// <remarks>
/// The key and tokens never go in the data folder: that folder is meant to be
/// synced to a cloud, and together they are what keeps an envelope private and
/// authentic. They must still survive a Windows reset, so they get a folder of
/// their own at the root of the data folder's drive, readable by this user only.
/// </remarks>
public static class InboxSetup
{
    public const string KeyFile = "inbox-key.pem";
    public const string TokensFile = "inbox-tokens.json";

    /// <summary><c>DataUsageNative-keys</c> beside, never inside, the data folder.</summary>
    public static string SuggestedDir(string dataDir) =>
        Path.Combine(Path.GetPathRoot(Path.GetFullPath(dataDir))!, "DataUsageNative-keys");

    /// <summary>Why this address cannot be an inbox, or null when it can.</summary>
    public static string? UrlProblem(string url) =>
        !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps
            ? "The inbox address starts with https://"
            : u.AbsolutePath.Trim('/').Length == 0 ? "The address ends with the function's path, like /functions/v1/inbox"
            : u.Query.Length > 0 || u.Fragment.Length > 0 || u.UserInfo.Length > 0 ? "The address is just https://, the host and the path"
            : null;

    /// <summary>
    /// Creates the key and the tokens in <paramref name="dir"/> and returns the
    /// settings that name them. Refuses to replace either: a new key strands
    /// whatever is still in the inbox and every phone must be set up again.
    /// </summary>
    public static InboxSettings Create(string url, string dir, string dataDir, bool allowSystemDrive = false)
    {
        if (UrlProblem(url) is { } problem) throw new InvalidOperationException(problem);
        dir = Path.GetFullPath(dir);
        if (IsInside(dir, dataDir)) throw new InvalidOperationException("Keep the key out of the data folder: that folder is synced to the cloud.");
        if (!allowSystemDrive && AppPaths.IsOnSystemDrive(dir))
            throw new InvalidOperationException("Keep the key off the Windows drive: a reset would erase it, and with it whatever is still in the inbox.");
        var keyPath = Path.Combine(dir, KeyFile);
        var tokensPath = Path.Combine(dir, TokensFile);
        foreach (var path in new[] { keyPath, tokensPath })
            if (File.Exists(path)) throw new InvalidOperationException($"{path} already exists. Use it, or move it away first; replacing it means setting every phone up again.");

        CreatePrivateDir(dir);
        using var key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        WriteNew(keyPath, key.ExportPkcs8PrivateKeyPem() + "\n");
        WriteNew(tokensPath, JsonSerializer.Serialize(new { drainToken = NewToken(), ingestToken = NewToken() }, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        return new InboxSettings { Url = url.Trim().TrimEnd('/'), KeyPath = keyPath };
    }

    /// <summary>
    /// What registers this PC's tokens, for the Supabase project's SQL editor.
    /// SHA-256 digests only: neither token can be read back from it.
    /// </summary>
    public static string Sql(string drainToken, string ingestToken) => $"""
        insert into public.inbox_keys (app, role, token_sha256) values
          ('data-usage', 'upload', '{Sha256(Inbox.UploadBearer(ingestToken))}'),
          ('data-usage', 'drain',  '{Sha256(drainToken)}')
        on conflict (app, role) do update set token_sha256 = excluded.token_sha256;
        """;

    private static string Sha256(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    private static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();

    private static void WriteNew(string path, string text)
    {
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        file.Write(Encoding.UTF8.GetBytes(text));
    }

    private static bool IsInside(string dir, string parent)
    {
        var rel = Path.GetRelativePath(Path.GetFullPath(parent), dir);
        return rel == "." || (!rel.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(rel));
    }

    /// <summary>
    /// A new folder is created with its access rules in one call: a drive
    /// root's inherited ones let any local account read and change what is in
    /// it. An existing folder is the user's own and is left as it is.
    /// </summary>
    private static void CreatePrivateDir(string dir)
    {
        if (Directory.Exists(dir)) return;
        if (Path.GetDirectoryName(dir) is { } parent) Directory.CreateDirectory(parent);
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (var sid in new[]
                 {
                     WindowsIdentity.GetCurrent().User!,
                     new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                     new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
                 })
            security.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(dir).Create(security);
    }
}
