using System.Collections.Concurrent;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using PedalOverlay.Core;

namespace PedalOverlay.App;

/// <summary>
/// Finds each game's own icon on this PC: the icon in the game's executable when it's installed (sharp, up to
/// 256 px), otherwise the small icon Steam caches for games in your library. Nothing is downloaded.
/// </summary>
internal static partial class GameArt
{
    private static readonly ConcurrentDictionary<GameId, Task<ImageSource?>> Cache = new();
    private static readonly Lazy<string?> SteamRoot = new(FindSteamRoot);
    private static readonly Lazy<string[]> SteamLibraries = new(FindSteamLibraries);

    public static Task<ImageSource?> GetAsync(GameInfo game) =>
        Cache.GetOrAdd(game.Id, _ => Task.Run(() => Load(game)));

    private static ImageSource? Load(GameInfo game)
    {
        try
        {
            foreach (var dir in InstallDirs(game))
                if (FindExe(dir, game) is { } exe && ExeIcon(exe) is { } icon)
                    return icon;
            return SteamIcon(game.SteamAppId);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static IEnumerable<string> InstallDirs(GameInfo game)
    {
        if (game.SteamAppId > 0)
            foreach (var lib in SteamLibraries.Value)
            {
                var manifest = Path.Combine(lib, "steamapps", $"appmanifest_{game.SteamAppId}.acf");
                if (!File.Exists(manifest)) continue;
                var m = InstallDirRegex().Match(File.ReadAllText(manifest));
                if (!m.Success) continue;
                var dir = Path.Combine(lib, "steamapps", "common", m.Groups[1].Value);
                if (Directory.Exists(dir)) yield return dir;
            }
        foreach (var dir in game.OtherInstallDirs)
        {
            var expanded = Environment.ExpandEnvironmentVariables(dir);
            if (Directory.Exists(expanded)) yield return expanded;
        }
    }

    private static string? FindExe(string dir, GameInfo game)
    {
        if (game.IconExe is { } rel)
        {
            var path = Path.Combine(dir, rel);
            return File.Exists(path) ? path : null;
        }
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true };
        foreach (var name in game.ProcessNames)
        {
            var direct = Path.Combine(dir, name + ".exe");
            if (File.Exists(direct)) return direct;
            if (Directory.EnumerateFiles(dir, name + ".exe", options).FirstOrDefault() is { } found) return found;
        }
        return null;
    }

    private static ImageSource? ExeIcon(string exe)
    {
        var handles = new IntPtr[1];
        var ids = new uint[1];
        if (Native.PrivateExtractIcons(exe, 0, 256, 256, handles, ids, 1, 0) == 0 || handles[0] == IntPtr.Zero)
            return null;
        try
        {
            var source = Imaging.CreateBitmapSourceFromHIcon(handles[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        finally
        {
            Native.DestroyIcon(handles[0]);
        }
    }

    /// <summary>Steam's cached library icon: <c>librarycache\&lt;appid&gt;\&lt;sha1&gt;.jpg</c> (or the older <c>&lt;appid&gt;_icon.jpg</c>).</summary>
    private static ImageSource? SteamIcon(int appId)
    {
        if (appId <= 0 || SteamRoot.Value is not { } root) return null;
        var cache = Path.Combine(root, "appcache", "librarycache");
        string? file = null;
        var dir = Path.Combine(cache, appId.ToString());
        if (Directory.Exists(dir))
            file = Directory.EnumerateFiles(dir, "*.jpg", SearchOption.AllDirectories)
                .FirstOrDefault(f => Sha1NameRegex().IsMatch(Path.GetFileNameWithoutExtension(f)));
        var old = Path.Combine(cache, $"{appId}_icon.jpg");
        if (file is null && File.Exists(old)) file = old;
        if (file is null) return null;

        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.UriSource = new Uri(file);
        image.EndInit();
        image.Freeze();
        return image;
    }

    private static string? FindSteamRoot()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            if (key?.GetValue("SteamPath") is string path && Directory.Exists(path)) return Path.GetFullPath(path);
        }
        catch (Exception) { }
        var fallback = Environment.ExpandEnvironmentVariables(@"%ProgramFiles(x86)%\Steam");
        return Directory.Exists(fallback) ? fallback : null;
    }

    private static string[] FindSteamLibraries()
    {
        if (SteamRoot.Value is not { } root) return [];
        var libraries = new List<string> { root };
        try
        {
            var vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdf))
                foreach (Match m in LibraryPathRegex().Matches(File.ReadAllText(vdf)))
                {
                    var path = m.Groups[1].Value.Replace(@"\\", @"\");
                    if (Directory.Exists(path) && !libraries.Contains(path, StringComparer.OrdinalIgnoreCase))
                        libraries.Add(path);
                }
        }
        catch (Exception) { }
        return [.. libraries];
    }

    [GeneratedRegex("\"installdir\"\\s+\"([^\"]+)\"")]
    private static partial Regex InstallDirRegex();

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"")]
    private static partial Regex LibraryPathRegex();

    [GeneratedRegex("^[0-9a-f]{40}$")]
    private static partial Regex Sha1NameRegex();
}
