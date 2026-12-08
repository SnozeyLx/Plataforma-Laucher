using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Plataforma.Launcher.Services;

/// <summary>
/// User-friendly download progress state without internal technical jargon.
/// </summary>
public sealed record GameDownloadProgress(
    double Percent,
    long BytesDownloaded,
    long? TotalBytes,
    TimeSpan? EstimatedRemaining,
    string PhaseText);

/// <summary>
/// Identifies a published build by what the CDN reports for its archive: size and upload date. A new upload
/// changes at least one of them, so comparing stamps tells whether an installed copy is outdated.
/// </summary>
public sealed record GameBuildStamp(long? Length, DateTimeOffset? LastModified)
{
    public bool IsKnown => Length is not null || LastModified is not null;

    public static GameBuildStamp From(HttpResponseMessage response) => new(
        response.Content.Headers.ContentRange?.Length ?? response.Content.Headers.ContentLength,
        response.Content.Headers.LastModified);

    /// <summary>True when both stamps describe a different upload (any known field differs).</summary>
    public bool DiffersFrom(GameBuildStamp other) =>
        (Length is { } length && other.Length is { } otherLength && length != otherLength)
        || (LastModified is { } date && other.LastModified is { } otherDate && date != otherDate);
}

/// <summary>
/// Downloads and safely installs Windows game archives for the current user.
/// </summary>
public sealed class GameInstallationService(HttpClient httpClient)
{
    private readonly HttpClient _httpClient = httpClient
        ?? throw new ArgumentNullException(nameof(httpClient));

    /// <summary>
    /// Downloads a ZIP archive, reports smooth user-facing progress, extracts it to the user's game directory,
    /// and returns launchable executables.
    /// </summary>
    public async Task<IReadOnlyList<string>> DownloadAndInstallAsync(
        Uri archiveUri,
        string gameSlug,
        string? installRootDirectory,
        IProgress<GameDownloadProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(archiveUri);
        if (archiveUri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(archiveUri.UserInfo))
        {
            throw new ArgumentException(
                "A URL de download do jogo precisa ser HTTPS segura.",
                nameof(archiveUri));
        }

        var gameRoot = GetGameRoot(gameSlug, installRootDirectory);
        Directory.CreateDirectory(gameRoot);

        var workingDirectory = Path.Combine(gameRoot, $".install-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workingDirectory);

        try
        {
            progress?.Report(new GameDownloadProgress(0, 0, null, null, "Preparando download..."));

            var archivePath = Path.Combine(workingDirectory, "build.zip");
            GameBuildStamp stamp;
            using (var response = await _httpClient.GetAsync(
                       archiveUri,
                       HttpCompletionOption.ResponseHeadersRead,
                       cancellationToken))
            {
                var finalUri = response.RequestMessage?.RequestUri;
                if (finalUri is null
                    || finalUri.Scheme != Uri.UriSchemeHttps
                    || !string.IsNullOrEmpty(finalUri.UserInfo))
                {
                    throw new HttpRequestException("O download do jogo foi redirecionado para um endereço inválido.");
                }

                response.EnsureSuccessStatusCode();
                stamp = GameBuildStamp.From(response);

                var totalBytes = response.Content.Headers.ContentLength;
                await using var archiveStream = new FileStream(
                    archivePath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    bufferSize: 81920,
                    useAsync: true);
                await using var contentStream = await response.Content.ReadAsStreamAsync(cancellationToken);

                var buffer = new byte[81920];
                long totalRead = 0;
                var stopwatch = Stopwatch.StartNew();
                var lastReportMs = -200L;

                while (true)
                {
                    var bytesRead = await contentStream.ReadAsync(buffer, cancellationToken);
                    if (bytesRead <= 0)
                    {
                        break;
                    }

                    await archiveStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
                    totalRead += bytesRead;

                    var elapsedMs = stopwatch.ElapsedMilliseconds;
                    if (elapsedMs - lastReportMs >= 150 || (totalBytes.HasValue && totalRead >= totalBytes.Value))
                    {
                        lastReportMs = elapsedMs;
                        var percent = totalBytes is > 0
                            ? Math.Clamp((double)totalRead / totalBytes.Value * 92.0, 1.0, 92.0)
                            : 45.0;

                        TimeSpan? eta = null;
                        if (totalBytes is > 0 && elapsedMs > 500 && totalRead > 0)
                        {
                            var bytesPerSecond = totalRead / (elapsedMs / 1000.0);
                            if (bytesPerSecond > 1024)
                            {
                                var remainingBytes = Math.Max(0, totalBytes.Value - totalRead);
                                eta = TimeSpan.FromSeconds(remainingBytes / bytesPerSecond);
                            }
                        }

                        progress?.Report(new GameDownloadProgress(
                            percent,
                            totalRead,
                            totalBytes,
                            eta,
                            "Baixando arquivos do jogo..."));
                    }
                }
            }

            progress?.Report(new GameDownloadProgress(94, 0, null, TimeSpan.FromSeconds(4), "Instalando na sua pasta..."));

            var extractedDirectory = Path.Combine(workingDirectory, "extracted");
            Directory.CreateDirectory(extractedDirectory);
            await Task.Run(() => ZipFile.ExtractToDirectory(archivePath, extractedDirectory), cancellationToken);

            var executablePaths = Directory
                .EnumerateFiles(extractedDirectory, "*.exe", SearchOption.AllDirectories)
                .Where(path => !IsHelperExecutable(Path.GetFileName(path)))
                .Select(path => Path.GetRelativePath(extractedDirectory, path))
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (executablePaths.Length == 0)
            {
                throw new InvalidDataException("O pacote baixado não possui um executável principal do jogo.");
            }

            var installDirectory = Path.Combine(gameRoot, "current");
            var backupDirectory = Path.Combine(gameRoot, $".previous-{Guid.NewGuid():N}");
            var hasPreviousInstall = Directory.Exists(installDirectory);
            if (hasPreviousInstall)
            {
                Directory.Move(installDirectory, backupDirectory);
            }

            try
            {
                Directory.Move(extractedDirectory, installDirectory);
            }
            catch
            {
                if (hasPreviousInstall && !Directory.Exists(installDirectory))
                {
                    Directory.Move(backupDirectory, installDirectory);
                }

                throw;
            }

            if (hasPreviousInstall)
            {
                Directory.Delete(backupDirectory, recursive: true);
            }

            WriteStamp(gameRoot, stamp);

            progress?.Report(new GameDownloadProgress(100, 0, null, TimeSpan.Zero, "Pronto para jogar"));

            return executablePaths
                .Select(relativePath => Path.Combine(installDirectory, relativePath))
                .ToArray();
        }
        finally
        {
            if (Directory.Exists(workingDirectory))
            {
                try
                {
                    Directory.Delete(workingDirectory, recursive: true);
                }
                catch (IOException)
                {
                }
            }
        }
    }

    /// <summary>
    /// Reads the stamp of the build behind a short-lived archive URL without downloading it (HEAD, or a one-byte
    /// range when the CDN refuses HEAD). Null when the CDN does not answer.
    /// </summary>
    public async Task<GameBuildStamp?> ProbeRemoteBuildAsync(Uri archiveUri, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(archiveUri);
        if (archiveUri.Scheme != Uri.UriSchemeHttps)
        {
            return null;
        }

        using (var head = new HttpRequestMessage(HttpMethod.Head, archiveUri))
        using (var response = await _httpClient.SendAsync(head, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
        {
            if (response.IsSuccessStatusCode)
            {
                var stamp = GameBuildStamp.From(response);
                if (stamp.IsKnown)
                {
                    return stamp;
                }
            }
        }

        using var ranged = new HttpRequestMessage(HttpMethod.Get, archiveUri);
        ranged.Headers.Range = new RangeHeaderValue(0, 0);
        using var rangedResponse = await _httpClient.SendAsync(ranged, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!rangedResponse.IsSuccessStatusCode)
        {
            return null;
        }

        var rangedStamp = GameBuildStamp.From(rangedResponse);
        return rangedStamp.IsKnown ? rangedStamp : null;
    }

    /// <summary>
    /// Whether the installed copy of a game is older than the published build. Installs made before the launcher
    /// kept stamps fall back to the install date; once found current, they adopt the published stamp.
    /// </summary>
    public bool IsOutdated(string gameSlug, string? installRootDirectory, GameBuildStamp published)
    {
        var installDirectory = FindInstallDirectory(gameSlug, installRootDirectory);
        if (installDirectory is null || !published.IsKnown)
        {
            return false;
        }

        var gameRoot = Path.GetDirectoryName(installDirectory)!;
        if (ReadStamp(gameRoot) is { IsKnown: true } installed)
        {
            return published.DiffersFrom(installed);
        }

        var installedAtUtc = Directory.GetCreationTimeUtc(installDirectory);
        var outdated = published.LastModified is { } uploadedAt && uploadedAt.UtcDateTime > installedAtUtc.AddMinutes(1);
        if (!outdated)
        {
            WriteStamp(gameRoot, published);
        }

        return outdated;
    }

    /// <summary>
    /// Finds installed game executables for the specified game across current and legacy folders.
    /// </summary>
    public IReadOnlyList<string> FindInstalledExecutables(string gameSlug, string? installRootDirectory = null)
    {
        var installDirectory = FindInstallDirectory(gameSlug, installRootDirectory);
        return installDirectory is null ? [] : ListExecutables(installDirectory);
    }

    /// <summary>The "current" folder holding a launchable install (configured location first, then legacy).</summary>
    private static string? FindInstallDirectory(string gameSlug, string? installRootDirectory)
    {
        var candidates = new List<string>
        {
            Path.Combine(GetGameRoot(gameSlug, installRootDirectory), "current"),
            Path.Combine(GetLegacyGameRoot(gameSlug), "current")
        };

        foreach (var installDirectory in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(installDirectory))
            {
                continue;
            }

            if (ListExecutables(installDirectory).Length > 0)
            {
                return installDirectory;
            }
        }

        return null;
    }

    private static string[] ListExecutables(string installDirectory) => Directory
        .EnumerateFiles(installDirectory, "*.exe", SearchOption.AllDirectories)
        .Where(path => !IsHelperExecutable(Path.GetFileName(path)))
        .Order(StringComparer.OrdinalIgnoreCase)
        .ToArray();

    private const string StampFileName = "build.json";

    private static GameBuildStamp? ReadStamp(string gameRoot)
    {
        try
        {
            var path = Path.Combine(gameRoot, StampFileName);
            return File.Exists(path) ? JsonSerializer.Deserialize<GameBuildStamp>(File.ReadAllText(path)) : null;
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void WriteStamp(string gameRoot, GameBuildStamp stamp)
    {
        if (!stamp.IsKnown)
        {
            return;
        }

        try
        {
            File.WriteAllText(Path.Combine(gameRoot, StampFileName), JsonSerializer.Serialize(stamp));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // without a stamp the next check falls back to the install date
        }
    }

    /// <summary>
    /// Removes installed files for the specified game from both configured and legacy locations.
    /// </summary>
    public bool UninstallGame(string gameSlug, string? installRootDirectory = null)
    {
        var roots = new[]
        {
            GetGameRoot(gameSlug, installRootDirectory),
            GetLegacyGameRoot(gameSlug)
        };

        var removedAny = false;
        foreach (var root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(root))
            {
                continue;
            }

            Directory.Delete(root, recursive: true);
            removedAny = true;
        }

        return removedAny;
    }

    /// <summary>
    /// Cleans up leftover temporary download directories left behind by terminated installations.
    /// </summary>
    public void CleanupOrphanWorkingDirectories(string? installRootDirectory = null)
    {
        var root = string.IsNullOrWhiteSpace(installRootDirectory)
            ? LauncherSettingsStore.DefaultInstallRootPath
            : installRootDirectory.Trim();

        if (!Directory.Exists(root))
        {
            return;
        }

        try
        {
            foreach (var gameDirectory in Directory.EnumerateDirectories(root))
            {
                foreach (var workingDirectory in Directory.EnumerateDirectories(gameDirectory, ".install-*"))
                {
                    try
                    {
                        Directory.Delete(workingDirectory, recursive: true);
                    }
                    catch
                    {
                    }
                }
            }
        }
        catch
        {
        }
    }

    private static string GetGameRoot(string gameSlug, string? installRootDirectory)
    {
        ValidateSlug(gameSlug);

        var root = string.IsNullOrWhiteSpace(installRootDirectory)
            ? LauncherSettingsStore.DefaultInstallRootPath
            : installRootDirectory.Trim();

        return Path.Combine(root, gameSlug);
    }

    private static string GetLegacyGameRoot(string gameSlug)
    {
        ValidateSlug(gameSlug);
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Playlab",
            "Games",
            gameSlug);
    }

    private static void ValidateSlug(string gameSlug)
    {
        if (string.IsNullOrWhiteSpace(gameSlug)
            || gameSlug.Split('-').Any(segment =>
                segment.Length == 0 || segment.Any(character =>
                    !char.IsAsciiLetterOrDigit(character))))
        {
            throw new ArgumentException(
                "O identificador do jogo não é um diretório de instalação válido.",
                nameof(gameSlug));
        }
    }

    private static bool IsHelperExecutable(string fileName) =>
        fileName.StartsWith("UnityCrashHandler", StringComparison.OrdinalIgnoreCase)
        || string.Equals(fileName, "crashpad_handler.exe", StringComparison.OrdinalIgnoreCase);
}
