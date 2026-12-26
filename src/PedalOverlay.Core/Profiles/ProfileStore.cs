using System.Text.Json;
using System.Text.Json.Serialization;
using PedalOverlay.Core.Settings;

namespace PedalOverlay.Core.Profiles;

/// <summary>Reads and writes profiles and app settings as JSON under %APPDATA%\PedalOverlay.</summary>
public sealed class ProfileStore
{
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public string RootDirectory { get; }
    public string ProfilesDirectory => Path.Combine(RootDirectory, "profiles");
    public string SettingsPath => Path.Combine(RootDirectory, "settings.json");

    public ProfileStore(string? rootDirectory = null)
    {
        RootDirectory = rootDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PedalOverlay");
        Directory.CreateDirectory(ProfilesDirectory);
    }

    public List<Profile> LoadProfiles()
    {
        var result = new List<Profile>();
        foreach (var file in Directory.EnumerateFiles(ProfilesDirectory, "*.json").Order())
        {
            try
            {
                var p = JsonSerializer.Deserialize<Profile>(File.ReadAllText(file), Json);
                if (p is null) continue;
                p.FilePath = file;
                result.Add(p);
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                // A broken file shouldn't take the app down; keep a copy so the user can fix it.
                TryBackupBroken(file);
            }
        }

        if (!result.Any(p => p.IsDefault))
        {
            var def = result.FirstOrDefault();
            if (def is null)
            {
                def = new Profile { Name = "Default", IsDefault = true };
                Save(def);
                result.Add(def);
            }
            else
            {
                def.IsDefault = true;
            }
        }
        return result;
    }

    public void Save(Profile profile)
    {
        profile.FilePath ??= UniquePath(profile.Name);
        WriteAtomic(profile.FilePath, JsonSerializer.Serialize(profile, Json));
    }

    public void Delete(Profile profile)
    {
        if (profile.FilePath is not null && File.Exists(profile.FilePath))
            File.Delete(profile.FilePath);
        profile.FilePath = null;
    }

    public static Profile Clone(Profile source, string newName)
    {
        var copy = JsonSerializer.Deserialize<Profile>(JsonSerializer.Serialize(source, Json), Json)!;
        copy.Name = newName;
        copy.IsDefault = false;
        copy.FilePath = null;
        copy.Games.Clear();
        return copy;
    }

    public AppSettings LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsPath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath), Json) ?? new AppSettings();
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            TryBackupBroken(SettingsPath);
        }
        var settings = new AppSettings();
        SaveSettings(settings);
        return settings;
    }

    public void SaveSettings(AppSettings settings) =>
        WriteAtomic(SettingsPath, JsonSerializer.Serialize(settings, Json));

    private string UniquePath(string name)
    {
        var safe = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
        if (safe.Length == 0) safe = "profile";
        var path = Path.Combine(ProfilesDirectory, safe + ".json");
        for (int i = 2; File.Exists(path); i++)
            path = Path.Combine(ProfilesDirectory, $"{safe} ({i}).json");
        return path;
    }

    private static void WriteAtomic(string path, string content)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, content);
        File.Move(tmp, path, overwrite: true);
    }

    private static void TryBackupBroken(string file)
    {
        try { File.Copy(file, file + ".broken", overwrite: true); } catch (IOException) { }
    }
}
