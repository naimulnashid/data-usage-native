using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using DataUsage.Core;
using SkiaSharp;

namespace DataUsage.App.Imaging;

/// <summary>
/// Each logo at the size it is shown, made once and kept.
/// </summary>
/// <remarks>
/// <para><b>Why:</b> every page drew every logo from its file again: a 6000 px
/// PNG decoded for a 52 px box, an SVG parsed and rasterised. That was about a
/// quarter of the processor time of opening the window on a page of apps, most
/// of it starting the SVG library, which a kept copy never loads.</para>
/// <para><b>Nothing here can go stale:</b> the name holds the file's path, length and
/// write time and the size in pixels, so a replaced logo is another entry. The
/// folder is cheap to lose, and is remade as pages are opened.</para>
/// <para>What would not come out the same is left to the original file: a photo
/// turned by its EXIF tag, an animation, and anything Skia cannot read.</para>
/// </remarks>
public static class LogoCache
{
    /// <summary>Raise when the pixels a copy holds would differ, so older ones are not used.</summary>
    private const int Version = 1;

    private static readonly ConcurrentDictionary<string, Lazy<byte[]?>> Held = new();

    /// <summary>A 6000 px logo is 137 MB while it is shrunk: two at a time, not one per core.</summary>
    private static readonly SemaphoreSlim Making = new(2);

    private static string Folder => Path.Combine(AppPaths.LocalDir, "logo-cache");

    /// <summary>PNG bytes at most <paramref name="pixels"/> wide or high, or null to use the file itself. Call off the UI thread.</summary>
    public static byte[]? Get(string path, int pixels)
    {
        try
        {
            var file = new FileInfo(path);
            var logo = Hash(Path.GetFullPath(path).ToUpperInvariant());
            var name = $"{logo}-{pixels}-{Hash($"{Version}|{file.Length}|{file.LastWriteTimeUtc.Ticks}")}.png";
            return Held.GetOrAdd(name, n => new Lazy<byte[]?>(() => Read(path, pixels, n, $"{logo}-{pixels}-"))).Value;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static byte[]? Read(string path, int pixels, string name, string sameLogo)
    {
        var kept = Path.Combine(Folder, name);
        try
        {
            if (File.Exists(kept) && File.ReadAllBytes(kept) is { Length: > 0 } bytes) return bytes;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }

        byte[]? made;
        Making.Wait();
        try { made = path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase) ? ImageLoader.RenderSvg(path, pixels) : Shrink(path, pixels); }
        finally { Making.Release(); }
        if (made is not null) Keep(kept, made, sameLogo);
        return made;
    }

    /// <summary>Written beside and moved in, so a copy is whole or absent; then the logo's older copies at this size go.</summary>
    private static void Keep(string kept, byte[] png, string sameLogo)
    {
        var tmp = $"{kept}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllBytes(tmp, png);
            File.Move(tmp, kept, overwrite: true);
            foreach (var old in Directory.EnumerateFiles(Folder, sameLogo + "*.png"))
                if (!string.Equals(old, kept, StringComparison.OrdinalIgnoreCase)) File.Delete(old);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not kept: it is made again next time.
            try { File.Delete(tmp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>A raster logo made smaller, or null when it is small already or would not come out the same.</summary>
    private static byte[]? Shrink(string path, int pixels)
    {
        try
        {
            using var codec = SKCodec.Create(path);
            if (codec is null || codec.EncodedOrigin != SKEncodedOrigin.TopLeft || codec.FrameCount > 1) return null;
            var size = codec.Info;
            var longest = Math.Max(size.Width, size.Height);
            if (longest <= pixels) return null;
            using var full = SKBitmap.Decode(codec, new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
            if (full is null) return null;
            var scale = (double)pixels / longest;
            using var small = full.Resize(new SKImageInfo(Math.Max(1, (int)Math.Round(size.Width * scale)), Math.Max(1, (int)Math.Round(size.Height * scale)), SKColorType.Bgra8888, SKAlphaType.Premul),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            if (small is null) return null;
            using var image = SKImage.FromBitmap(small);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            return data?.ToArray();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)), 0, 8);
}
