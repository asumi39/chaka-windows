using System.Text.Json;

namespace Chaka.CoreClient;

/// <summary>
/// Persisted UI preferences stored in %LocalAppData%\Chaka\ui_preferences.json.
/// Works identically for unpackaged WinUI 3 apps and xUnit tests.
/// </summary>
public sealed class AppPreferencesData
{
    public string Language { get; set; } = "system";
    public bool? LaunchAtLogin { get; set; }
    public bool? SilentLaunch { get; set; }
    public bool AutoInstallUpdates { get; set; } = true;
    public string? DismissedUpdateVersion { get; set; }
    public List<string> DismissedAnnouncements { get; set; } = [];
}

public sealed class AppPreferences
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };

    private readonly string _path;
    public AppPreferencesData Data { get; private set; }

    public AppPreferences(string? path = null)
    {
        _path = path ?? Path.Combine(DefaultDataDir, "ui_preferences.json");
        Data = Load(_path);
    }

    public static string DefaultDataDir
    {
        get
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(local))
                local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "Local");
            return Path.Combine(local, "Chaka");
        }
    }

    public static string DefaultLogPath => Path.Combine(DefaultDataDir, "chaka-daemon.log");

    public static bool HasPersistedAccount(string? dataDir = null)
    {
        var dir = dataDir ?? DefaultDataDir;
        var accountPath = Path.Combine(dir, "account.json");
        if (!File.Exists(accountPath)) return false;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(accountPath));
            return doc.RootElement.TryGetProperty("token", out var tok) && !string.IsNullOrWhiteSpace(tok.GetString());
        }
        catch
        {
            return false;
        }
    }

    public bool HasExplicitLaunchAtLogin => Data.LaunchAtLogin.HasValue;
    public bool HasExplicitSilentLaunch => Data.SilentLaunch.HasValue;

    public bool IsLaunchAtLoginEnabled(bool hasBoundAccount = false) =>
        Data.LaunchAtLogin ?? hasBoundAccount;

    public bool IsSilentLaunchEnabled(bool hasBoundAccount = false) =>
        Data.SilentLaunch ?? hasBoundAccount;

    /// <summary>
    /// Enables Launch at Login and Silent Launch after a successful sign-in only when unset.
    /// Explicit user choices (true or false) are never overwritten.
    /// </summary>
    public bool EnablePostSignInDefaultsIfUnset(bool allowLaunchAtLogin = true)
    {
        bool changed = false;
        if (allowLaunchAtLogin && !Data.LaunchAtLogin.HasValue)
        {
            Data.LaunchAtLogin = true;
            changed = true;
        }
        if (!Data.SilentLaunch.HasValue)
        {
            Data.SilentLaunch = true;
            changed = true;
        }
        if (changed)
            Save();
        return changed;
    }

    /// <summary>
    /// Start silently into the system tray only when Silent Launch is enabled and a bound
    /// account already exists on disk. Ignores --silent/--background when unbound or disabled.
    /// </summary>
    public static bool ShouldStartSilently(
        IReadOnlyList<string> arguments,
        bool silentLaunchEnabled,
        bool hasBoundAccountOnDisk)
    {
        _ = arguments;
        return silentLaunchEnabled && hasBoundAccountOnDisk;
    }

    public AppLanguage GetLanguage() => AppLanguageExtensions.FromWire(Data.Language);

    public void SetLanguage(AppLanguage lang)
    {
        Data.Language = lang.ToWire();
        Save();
    }

    public void Save()
    {
        try
        {
            var dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Data, JsonOpts));
            File.Move(tmp, _path, overwrite: true);
        }
        catch
        {
            // Keep UI responsive on transient filesystem locks.
        }
    }

    private static AppPreferencesData Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var parsed = JsonSerializer.Deserialize<AppPreferencesData>(File.ReadAllText(path), JsonOpts);
                if (parsed is not null)
                    return parsed;
            }
        }
        catch
        {
            // Fallback to defaults on corrupt file.
        }
        return new AppPreferencesData();
    }
}
