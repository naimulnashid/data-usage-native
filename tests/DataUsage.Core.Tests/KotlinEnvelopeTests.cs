using System.Security.Cryptography;
using DataUsage.Core.Android;

namespace DataUsage.Core.Tests;

/// <summary>
/// Envelopes sealed by the PHONE's code (<c>android/.../Sealer.kt</c>), opened
/// by the PC's. The Android unit tests write them, with a throwaway key made
/// each run, under <c>android/app/build/sealer-golden</c>; skipped until they
/// have run, except in CI, which hands them over from its phone job.
/// </summary>
public sealed class KotlinEnvelopeTests
{
    private static string? Golden()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "DataUsageNative.slnx")))
                return Path.Combine(d.FullName, "android", "app", "build", "sealer-golden");
        return null;
    }

    [Fact]
    public void WhatThePhoneSealsThePcOpens()
    {
        var dir = Golden();
        if (dir is null || !File.Exists(Path.Combine(dir, "key.pem")))
        {
            Assert.True(Environment.GetEnvironmentVariable("CI") is null, "CI must hand over the phone job's envelopes");
            Assert.Skip(@"no envelopes: run .\gradlew.bat testDebugUnitTest in android\ first");
        }
        string Read(string name) => File.ReadAllText(Path.Combine(dir, name)).Trim();

        using var key = Inbox.LoadKey(Path.Combine(dir, "key.pem"));
        var token = Read("token.txt");
        Assert.Equal(Read("public.txt"), Inbox.PublicKeyB64(key));
        Assert.Equal(Read("fingerprint.txt"), Inbox.Fingerprint(Read("public.txt")));
        Assert.Equal(Read("bearer.txt"), Inbox.UploadBearer(token));

        var envelopes = Directory.GetFiles(dir, "envelope-*.bin");
        Assert.Equal(3, envelopes.Length);
        foreach (var path in envelopes)
        {
            var plain = File.ReadAllBytes(path.Replace("envelope-", "plain-"));
            Assert.Equal(plain, Inbox.Open(File.ReadAllBytes(path), key, token));
            Assert.Throws<CryptographicException>(() => Inbox.Open(File.ReadAllBytes(path), key, token + "x"));
        }
    }
}
