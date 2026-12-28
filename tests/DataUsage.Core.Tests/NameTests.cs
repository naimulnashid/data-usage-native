using DataUsage.Core.Data;
using DataUsage.Core.Naming;

namespace DataUsage.Core.Tests;

public class NameTests
{
    [Theory]
    [InlineData(@"\device\harddiskvolume4\program files\qbittorrent\qbittorrent.exe", "path", "qbittorrent.exe", "qBittorrent")]
    [InlineData("OpenAI.Codex_26.814.5517.0_x64__2p2nqsd0c76g0", "appx", "chatgpt", "ChatGPT")]
    [InlineData("OpenAI.Codex_26.810.4967.0_x64__2p2nqsd0c76g0", "appx", "chatgpt", "ChatGPT")]
    [InlineData("DoSvc", "service", "windows-update", "System and Windows Update")]
    [InlineData("BITS", "service", "windows-update", "System and Windows Update")]
    [InlineData(@"\device\harddiskvolume4\users\x\appdata\local\anthropic\claude.exe", "path", "claude", "Claude")]
    [InlineData("Claude_1.0.0.0_x64__abc123", "appx", "claude", "Claude")]
    [InlineData("powershell.exe", "service", "svc:powershell.exe", "powershell.exe")]
    public void ResolvesToTheFamilyWindowsShows(string identity, string kind, string group, string name)
    {
        var r = AppNames.Resolve(identity, kind);
        Assert.Equal(group, r.GroupKey);
        Assert.Equal(name, r.DisplayName);
    }

    [Fact]
    public void MembersStayDistinctInsideAFamily()
    {
        var cli = AppNames.Resolve(@"\device\harddiskvolume4\x\claude.exe", "path");
        var desktop = AppNames.Resolve("Claude_1.0.0.0_x64__abc123", "appx");
        Assert.Equal(cli.GroupKey, desktop.GroupKey);
        Assert.Equal("Claude Code", cli.MemberName);
        Assert.Equal("Claude Desktop", desktop.MemberName);
    }

    [Fact]
    public void GenericBasenamesAreKeyedByDirectory()
    {
        var vs = AppNames.Resolve(@"\device\harddiskvolume4\program files (x86)\microsoft visual studio\installer\setup.exe", "path");
        var nv = AppNames.Resolve(@"\device\harddiskvolume4\program files\nvidia corporation\installer2\setup.exe", "path");
        var other = AppNames.Resolve(@"\device\harddiskvolume4\users\x\downloads\thing\setup.exe", "path");
        Assert.Equal("visual-studio", vs.GroupKey);
        Assert.Equal("nvidia", nv.GroupKey);
        Assert.Equal(@"thing\setup.exe", other.GroupKey);
        Assert.Equal("Thing Setup", other.DisplayName);
        Assert.Equal("Transcend Elite Updater", AppNames.Resolve(@"\device\harddiskvolume4\program files (x86)\transcend\transcendelite\update.exe", "path").DisplayName);
        // A folder made up for one run names nothing, and must not be a new app each time.
        var random = AppNames.Resolve(@"\device\harddiskvolume4\users\x\appdata\local\temp\7zs888c3c0a\setup.exe", "path");
        Assert.Equal(("setup.exe", "Setup"), (random.GroupKey, random.DisplayName));
    }

    [Theory]
    [InlineData("anydesk.exe", "AnyDesk")]
    [InlineData("ssh.exe", "SSH")]
    [InlineData("deepseek harness.exe", "DeepSeek Harness")]
    [InlineData("some-new_tool.exe", "Some New Tool")]
    [InlineData("rufus-4.5.exe", "Rufus")]
    [InlineData("SomeThingNew.exe", "Some Thing New")]
    [InlineData("datausage.core.tests.exe", "Data Usage Tests")]
    [InlineData("bcuninstaller_6.3.0_setup.tmp", "BCUninstaller Setup")]
    [InlineData("officesetup.exe", "Microsoft Office Setup")]
    [InlineData("whatsapp installer.exe", "WhatsApp Setup")]
    [InlineData("codex installer.exe", "Codex Setup")]
    [InlineData("vlc-3.0.24-win64.exe", "VLC Setup")]
    [InlineData("windowsdesktop-runtime-8.0.30-win-x64.exe", ".NET Desktop Runtime Setup")]
    public void AFileNameReadsLikeAName(string file, string name) =>
        Assert.Equal(name, AppNames.Resolve(@"\device\harddiskvolume4\users\x\downloads\" + file, "path").DisplayName);

    [Fact]
    public void AFilesOwnSpellingGivesBackItsCapitals()
    {
        const string path = @"\device\harddiskvolume4\tools\somecoolapp.exe";
        static Dictionary<string, Spelling> Map(string file, string? product) => new() { [file.ToLowerInvariant()] = new(file, product) };
        Assert.Equal("Somecoolapp", AppNames.Resolve(path, "path").DisplayName);
        Assert.Equal("Some Cool App", AppNames.Resolve(path, "path", Map("SomeCoolApp.exe", null)).DisplayName);
        // A product name is left as its maker wrote it.
        Assert.Equal("SomeCool App", AppNames.Resolve(path, "path", Map("SomeCoolApp.exe", "SomeCool App")).DisplayName);
        Assert.Equal("Somecoolapp", AppNames.Resolve(path, "path", Map("somecoolapp.exe", "somecoolapp")).DisplayName);
        // Spelling changes names, never keys: the installer's too.
        foreach (var file in new[] { "SomeCoolApp.exe", "CoolThingSetup.exe", "Cool-Tool-1.2.exe" })
        {
            var nt = @"\device\harddiskvolume4\tools\" + file.ToLowerInvariant();
            Assert.Equal(AppNames.Resolve(nt, "path").GroupKey, AppNames.Resolve(nt, "path", Map(file, null)).GroupKey);
        }
        Assert.Equal("Cool Thing Setup", AppNames.Resolve(@"\x\coolthingsetup.exe", "path", Map("CoolThingSetup.exe", null)).DisplayName);
    }

    [Fact]
    public void OnlyAProductNameWithTheFilesLettersIsUsed()
    {
        Assert.Equal("Data Usage", Spellings.ProductFor("DataUsage.exe", "Data Usage", "DataUsage"));
        Assert.Equal("Quick Assist", Spellings.ProductFor("quickassist.exe", "Microsoft\u00ae Windows\u00ae Operating System", "Quick Assist"));
        Assert.Null(Spellings.ProductFor("tool.exe", "A Suite Of Tools", null));
        Assert.Null(Spellings.ProductFor("Notes.App.exe", "Notes.App", "Notes.App"));
        var drives = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [@"\Device\HarddiskVolume4"] = "C:" };
        Assert.Equal(@"C:\x\a.exe", Spellings.ToDosPath(@"\device\harddiskvolume4\x\a.exe", drives));
        Assert.Null(Spellings.ToDosPath(@"\device\harddiskvolume9\x\a.exe", drives));
        Assert.Null(Spellings.ToDosPath("System", drives));
    }

    [Fact]
    public void APackageReadsLikeANameToo()
    {
        Assert.Equal("Intel Arc Software", AppNames.Resolve("AppUp.IntelArcSoftware_26.18.2353.0_x64__8j3eq9eme6ctt", "appx").DisplayName);
        Assert.Equal("Notepad", AppNames.Resolve("Microsoft.WindowsNotepad_11.2607.14.0_x64__8wekyb3d8bbwe", "appx").DisplayName);
    }

    [Fact]
    public void AHelperWearsItsAppsLogoUnlessItHasItsOwn()
    {
        var dir = Path.Combine(Path.GetTempPath(), "DataUsageNative-owner-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            foreach (var f in new[] { "VLC.svg", "Zen.svg", "Zen Setup.svg", "Windows.svg" }) File.WriteAllText(Path.Combine(dir, f), "");
            var m = AppIcons.Map(dir, [("VLC Setup", "VLC Setup"), ("Zen Setup", "Zen Setup"), ("Mine", "VLC Updater"), ("Nothing Setup", "Nothing Setup")]);
            Assert.EndsWith("VLC.svg", m["VLC Setup"].Path);
            Assert.EndsWith("Zen Setup.svg", m["Zen Setup"].Path);
            Assert.EndsWith("VLC.svg", m["Mine"].Path);
            Assert.EndsWith("Windows.svg", m["COM Surrogate"].Path);
            Assert.False(m.ContainsKey("nothingsetup"));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void AnInstallerIsOneAppAcrossVersionsAndNeverTheProgram()
    {
        static string Key(string file) => AppNames.Resolve(@"\device\harddiskvolume4\users\x\downloads\" + file, "path").GroupKey;
        Assert.Equal(Key("bcuninstaller_6.2.0_setup.tmp"), Key("bcuninstaller_6.3.0_setup.tmp"));
        Assert.NotEqual(Key("bcuninstaller.exe"), Key("bcuninstaller_6.3.0_setup.tmp"));
        Assert.Equal("bitwarden", Key(@"bitwarden-installer-2026.6.0.exe"));
    }

    [Fact]
    public void ChoicesStoredUnderAnOlderKeyMoveOnce()
    {
        foreach (var same in new[] { "chrome.exe", "android.exe", "claude", "svc:dosvc", @"thing\setup.exe", "appx:microsoft.paint", "setup:hermes", "update.exe" })
            Assert.Equal(same, AppNames.CurrentKey(same));

        using var db = new TestDb();
        UsageDb.Exec(db.Conn, """
            INSERT INTO app_merges (device, app_key, into_key, updated_at) VALUES
              ('windows', 'bcuninstaller_6.2.0_setup.tmp', 'bcuninstaller.exe', 'x'),
              ('windows', 'bcuninstaller_6.3.0_setup.tmp', 'bcuninstaller.exe', 'x'),
              ('windows', 'adb.exe', 'android-studio', 'x'),
              ('phone', 'hermes-setup.exe', 'other', 'x')
            """);
        AppPrefs.MoveKeys(db.Conn);
        Assert.Equal(new Dictionary<string, string> { ["setup:bcuninstaller"] = "bcuninstaller.exe", ["adb.exe"] = "android-studio" }, AppPrefs.ReadMerges(db.Conn));
        Assert.Single(AppPrefs.ReadMerges(db.Conn, "phone"));
    }

    [Fact]
    public void ALogoNamedForTheRawFileIsStillFound()
    {
        var dir = Path.Combine(Path.GetTempPath(), "DataUsageNative-logos-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var file = Path.Combine(dir, "ssh.exe.png");
            File.WriteAllText(file, "");
            Assert.True(AppIcons.Map(dir).ContainsKey("SSH"));
            // An app's own file wins over the mark it would share.
            File.WriteAllText(Path.Combine(dir, "Windows.svg"), "");
            File.WriteAllText(Path.Combine(dir, "Windows Search.svg"), "");
            Assert.EndsWith("Windows Search.svg", AppIcons.Map(dir)["Windows Search"].Path);
            Assert.EndsWith("Windows.svg", AppIcons.Map(dir)["Start Menu"].Path);
            Assert.True(AppIcons.IsNamedFor(file, "SSH"));
            Assert.False(AppIcons.IsNamedFor(file, "WSL"));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void AVendorRuleAppliesEvenToAKnownBasename()
    {
        // Else the app and its installer were two groups called "Bitwarden".
        var installer = AppNames.Resolve(@"\device\harddiskvolume4\users\x\appdata\local\temp\bitwarden-installer-1\bitwarden.exe", "path");
        Assert.Equal("bitwarden", installer.GroupKey);
    }

    [Theory]
    [InlineData("GoogleUpdaterService151.0.7910.0", "GoogleUpdaterService")]
    [InlineData("WpnUserService_ca529", "wpnuserservice")]
    [InlineData("windows.immersivecontrolpanel_10.0.8.1000_neutral_neutral_cw5n1h2txyewy", "windows.immersivecontrolpanel")]
    [InlineData("Tcpip6", "Tcpip6")]
    public void ServiceNoiseIsStripped(string raw, string expected) => Assert.Equal(expected, AppNames.NormaliseService(raw));

    [Fact]
    public void EveryFamilyNameIsUniqueAcrossTheKnownTables()
    {
        // The colour and logo maps key on display name: two families sharing
        // one would silently share both.
        var samples = new[]
        {
            ("powershell.exe", "path"), ("Microsoft.PowerShell_7.6.6.0_x64__8wekyb3d8bbwe", "appx"),
            (@"\x\bitwarden.exe", "path"), (@"\x\bitwarden-installer\setup.exe", "path"),
            (@"\x\wispr flow.exe", "path"), (@"\x\wisprflow\update.exe", "path"),
        };
        var byName = samples.Select(s => AppNames.Resolve(s.Item1, s.Item2)).GroupBy(r => r.DisplayName);
        Assert.All(byName, g => Assert.Single(g.Select(r => r.GroupKey).Distinct()));
    }
}
