using System.Diagnostics;
using System.Runtime.InteropServices;
using DataUsage.Core.Data;
using Microsoft.Data.Sqlite;

namespace DataUsage.Core.Naming;

/// <summary>How a program spells itself.</summary>
/// <param name="File">Its file name with its real capitals.</param>
/// <param name="Product">Its product name, when that is the file name written properly ("Data Usage" for <c>datausage.exe</c>); else null.</param>
public sealed record Spelling(string File, string? Product);

/// <summary>
/// The capitals SRUM loses. It records most paths in lowercase, so the
/// collector looks at each new program once, while the file is on the PC, and
/// keeps what it finds: the file is often gone by the next update.
/// </summary>
/// <remarks>
/// Only a product name with the SAME LETTERS as the file name is used. Others
/// name a suite or a sentence ("Microsoft Windows Operating System", "Remove
/// large amounts of unwanted applications quickly"), not the program.
/// </remarks>
public static partial class Spellings
{
    [LibraryImport("kernel32.dll", EntryPoint = "QueryDosDeviceW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial uint QueryDosDevice(string device, [Out] char[] target, int max);

    /// <summary>Lowercase file name to its spelling. Empty before the first collection that looked.</summary>
    public static Dictionary<string, Spelling> Read(SqliteConnection db)
    {
        var map = new Dictionary<string, Spelling>();
        try
        {
            using var cmd = db.CreateCommand();
            cmd.CommandText = "SELECT file, spelling, product FROM exe_spellings";
            using var r = cmd.ExecuteReader();
            while (r.Read()) map[r.GetString(0)] = new(r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2));
        }
        catch (SqliteException)
        {
            // "no such table" on a database no write path has touched yet.
        }
        return map;
    }

    /// <summary>Looks at every recorded program not looked at yet. Returns how many were found.</summary>
    public static int Learn(SqliteConnection db)
    {
        var known = Read(db);
        var paths = new List<string>();
        using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = "SELECT DISTINCT app_identity FROM usage_records WHERE app_kind = 'path' ORDER BY app_identity DESC";
            using var r = cmd.ExecuteReader();
            while (r.Read()) paths.Add(r.GetString(0));
        }
        var drives = Drives();
        var found = 0;
        foreach (var nt in paths)
        {
            var file = nt[(nt.LastIndexOf('\\') + 1)..].ToLowerInvariant();
            if (file.Length == 0 || known.ContainsKey(file) || ToDosPath(nt, drives) is not { } path || Look(path) is not { } s) continue;
            known[file] = s;
            UsageDb.Exec(db, "INSERT OR REPLACE INTO exe_spellings (file, spelling, product) VALUES ($f, $s, $p)", ("$f", file), ("$s", s.File), ("$p", s.Product));
            found++;
        }
        return found;
    }

    /// <summary><c>\device\harddiskvolume4\x</c> to <c>C:\x</c>, or null for a volume with no letter.</summary>
    internal static string? ToDosPath(string nt, IReadOnlyDictionary<string, string> drives)
    {
        var end = nt.StartsWith(@"\device\", StringComparison.OrdinalIgnoreCase) ? nt.IndexOf('\\', 8) : -1;
        return end > 0 && drives.TryGetValue(nt[..end], out var letter) ? letter + nt[end..] : null;
    }

    private static Dictionary<string, string> Drives()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var buffer = new char[1024];
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed))
        {
            var letter = drive.Name[..2];
            if (QueryDosDevice(letter, buffer, buffer.Length) == 0) continue;
            map[new string(buffer, 0, Array.IndexOf(buffer, '\0'))] = letter;
        }
        return map;
    }

    internal static Spelling? Look(string path)
    {
        try
        {
            // The directory listing has the real capitals; the path asked for does not.
            var file = new DirectoryInfo(Path.GetDirectoryName(path)!).EnumerateFiles(Path.GetFileName(path)).FirstOrDefault()?.Name;
            if (file is null) return null;
            var v = FileVersionInfo.GetVersionInfo(path);
            return new(file, ProductFor(file, v.ProductName, v.FileDescription));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>The name written with the same letters as the file, one with word breaks first.</summary>
    internal static string? ProductFor(string file, params string?[] names)
    {
        var letters = FileNames.Letters(FileNames.Stem(file));
        return names
            .Select(n => (n ?? "").Replace("\u00ae", "").Replace("\u2122", "").Trim())
            .Where(n => n.Length is > 0 and <= Renames.MaxLength && letters.Length > 0 && FileNames.Letters(n) == letters
                && !n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !n.Contains('.') && !n.Contains('_'))
            .OrderByDescending(n => n.Contains(' '))
            .FirstOrDefault();
    }
}
