using System.Text.Json;

namespace Plataforma.Launcher.Services;

/// <summary>
/// Stores non-sensitive launcher preferences in the current user's local application data folder.
/// </summary>
public sealed class LauncherSettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _settingsPath;
    private readonly string _legacySettingsPath;

    /// <summary>
    /// Initializes a settings store backed by the current user's local application data directory.
    /// </summary>
    public LauncherSettingsStore()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        _settingsPath = Path.Combine(localAppData, "OnFire", "launcher-settings.json");
        _legacySettingsPath = Path.Combine(localAppData, "Playlab", "launcher-settings.json");
    }

    /// <summary>
    /// Gets the default directory used when installing Windows builds for the current user.
    /// </summary>
    public static string DefaultInstallRootPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "OnFire",
            "Games");

    /// <summary>
    /// Reads the persisted launcher settings, falling back to defaults when missing or invalid.
    /// </summary>
    public LauncherSettings Load()
    {
        var pathToRead = File.Exists(_settingsPath)
            ? _settingsPath
            : File.Exists(_legacySettingsPath)
                ? _legacySettingsPath
                : null;

        if (pathToRead is null)
        {
            return LauncherSettings.CreateDefault();
        }

        try
        {
            var json = File.ReadAllText(pathToRead);
            var settings = JsonSerializer.Deserialize<LauncherSettings>(json, SerializerOptions);
            return Normalize(settings);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return LauncherSettings.CreateDefault();
        }
    }

    /// <summary>
    /// Persists the launcher settings cleanly for the current user.
    /// </summary>
    public void Save(LauncherSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var normalized = Normalize(settings);
        var directory = Path.GetDirectoryName(_settingsPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(normalized, SerializerOptions);
        File.WriteAllText(_settingsPath, json);
    }

    private static string LegacyDefaultInstallRootPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Playlab",
            "Games");

    private static LauncherSettings Normalize(LauncherSettings? settings)
    {
        var defaults = LauncherSettings.CreateDefault();
        if (settings is null)
        {
            return defaults;
        }

        var rawInstallRoot = settings.InstallRootPath?.Trim() ?? string.Empty;
        var legacyTrimmed = LegacyDefaultInstallRootPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var installRoot = string.IsNullOrWhiteSpace(rawInstallRoot)
            || string.Equals(
                rawInstallRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                legacyTrimmed,
                StringComparison.OrdinalIgnoreCase)
            ? defaults.InstallRootPath
            : rawInstallRoot;

        var language = string.IsNullOrWhiteSpace(settings.PreferredLanguage)
            ? defaults.PreferredLanguage
            : settings.PreferredLanguage.Trim();

        return new LauncherSettings(
            RememberedEmail: settings.RememberedEmail?.Trim() ?? string.Empty,
            InstallRootPath: installRoot,
            LaunchAtStartup: settings.LaunchAtStartup,
            BackgroundDownloadEnabled: settings.BackgroundDownloadEnabled,
            MinimizeToTrayOnGameLaunch: settings.MinimizeToTrayOnGameLaunch,
            PreferredLanguage: language);
    }
}

/// <summary>
/// Persisted non-sensitive ON FIRE launcher preferences.
/// </summary>
public sealed record LauncherSettings(
    string RememberedEmail,
    string InstallRootPath,
    bool LaunchAtStartup = false,
    bool BackgroundDownloadEnabled = true,
    bool MinimizeToTrayOnGameLaunch = true,
    string PreferredLanguage = "pt-BR")
{
    public static LauncherSettings CreateDefault() =>
        new(
            RememberedEmail: string.Empty,
            InstallRootPath: LauncherSettingsStore.DefaultInstallRootPath,
            LaunchAtStartup: false,
            BackgroundDownloadEnabled: true,
            MinimizeToTrayOnGameLaunch: true,
            PreferredLanguage: "pt-BR");
}
