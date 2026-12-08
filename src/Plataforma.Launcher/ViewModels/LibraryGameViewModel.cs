using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Plataforma.Launcher.Services;

namespace Plataforma.Launcher.ViewModels;

public partial class LibraryGameViewModel : ObservableObject
{
    [ObservableProperty]
    private string title = string.Empty;

    [ObservableProperty]
    private string slug = string.Empty;

    [ObservableProperty]
    private string description = string.Empty;

    [ObservableProperty]
    private string genre = string.Empty;

    [ObservableProperty]
    private string studioName = "ON FIRE Studio";

    [ObservableProperty]
    private string studioSlug = string.Empty;

    [ObservableProperty]
    private string coverInitial = "O";

    [ObservableProperty]
    private string coverAccentHex = "#F97316";

    [ObservableProperty]
    private string status = "Na biblioteca";

    [ObservableProperty]
    private string lastPlayed = "Nunca jogado";

    [ObservableProperty]
    private string playTime = "0 h";

    [ObservableProperty]
    private string installedVersion = "Web";

    [ObservableProperty]
    private string? lastLaunchedPlatform;

    [ObservableProperty]
    private bool isOwned;

    [ObservableProperty]
    private bool isInstalled;

    [ObservableProperty]
    private bool isWindowsBuildAvailable;

    [ObservableProperty]
    private bool isWebGlBuildAvailable;

    [ObservableProperty]
    private bool isFavorite;

    [ObservableProperty]
    private bool isDownloading;

    /// <summary>The installed copy is older than the published build; playing requires updating first.</summary>
    [ObservableProperty]
    private bool isUpdateAvailable;

    [ObservableProperty]
    private double downloadPercent;

    [ObservableProperty]
    private string downloadProgressText = string.Empty;

    [ObservableProperty]
    private bool isExecutableSelectionRequired;

    [ObservableProperty]
    private string? selectedExecutablePath;

    [ObservableProperty]
    private string minRequirementsSummary = "Windows 10/11 64-bit · 8 GB RAM · DirectX 11";

    [ObservableProperty]
    private string recRequirementsSummary = "Windows 11 64-bit · 16 GB RAM · SSD 10 GB";

    [ObservableProperty]
    private string? iconUrl;

    [ObservableProperty]
    private DateTimeOffset? lastPlayedAtUtc;

    [ObservableProperty]
    private long totalPlaytimeSeconds;

    public ObservableCollection<string> ExecutableCandidates { get; } = [];

    public bool HasPlayed => LastPlayedAtUtc is not null;

    public bool HasIcon => !string.IsNullOrWhiteSpace(IconUrl);

    /// <summary>"Jogado há 2 h · 3,5 h no total" or "Ainda não jogado".</summary>
    public string PlaySummary => LastPlayedAtUtc is { } last
        ? $"Jogado {DisplayFormat.RelativeTime(last)} · {DisplayFormat.Playtime(TotalPlaytimeSeconds)} no total"
        : "Ainda não jogado";

    partial void OnLastPlayedAtUtcChanged(DateTimeOffset? value)
    {
        OnPropertyChanged(nameof(HasPlayed));
        OnPropertyChanged(nameof(PlaySummary));
    }

    partial void OnTotalPlaytimeSecondsChanged(long value) => OnPropertyChanged(nameof(PlaySummary));

    partial void OnIconUrlChanged(string? value) => OnPropertyChanged(nameof(HasIcon));

    public bool HasStudioSlug => !string.IsNullOrWhiteSpace(StudioSlug);

    public string FavoriteGlyph => IsFavorite ? "★" : "☆";

    public string PlayActionLabel => !IsInstalled ? "Baixar e Instalar" : IsUpdateAvailable ? "Atualizar e Jogar" : "Jogar Instalado";

    public bool CanDownloadWindows => IsOwned && IsWindowsBuildAvailable && !IsDownloading;

    public bool CanPlayWebGl => IsOwned && IsWebGlBuildAvailable;

    partial void OnIsFavoriteChanged(bool value) => OnPropertyChanged(nameof(FavoriteGlyph));

    partial void OnIsUpdateAvailableChanged(bool value) => OnPropertyChanged(nameof(PlayActionLabel));

    partial void OnIsInstalledChanged(bool value)
    {
        OnPropertyChanged(nameof(PlayActionLabel));
        OnPropertyChanged(nameof(CanDownloadWindows));
    }

    partial void OnIsDownloadingChanged(bool value) => OnPropertyChanged(nameof(CanDownloadWindows));

    partial void OnIsOwnedChanged(bool value)
    {
        OnPropertyChanged(nameof(CanDownloadWindows));
        OnPropertyChanged(nameof(CanPlayWebGl));
    }

    partial void OnIsWindowsBuildAvailableChanged(bool value) => OnPropertyChanged(nameof(CanDownloadWindows));

    partial void OnIsWebGlBuildAvailableChanged(bool value) => OnPropertyChanged(nameof(CanPlayWebGl));

    partial void OnStudioSlugChanged(string value) => OnPropertyChanged(nameof(HasStudioSlug));

    public bool MatchesFilter(string filterTab, string searchQuery)
    {
        var matchesTab = filterTab switch
        {
            "Instalados" => IsInstalled,
            "Downloads" => IsDownloading || IsUpdateAvailable || (IsOwned && IsWindowsBuildAvailable && !IsInstalled),
            "Favoritos" => IsFavorite,
            _ => true
        };

        if (!matchesTab)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(searchQuery))
        {
            return true;
        }

        var needle = searchQuery.Trim();
        return Title.Contains(needle, StringComparison.OrdinalIgnoreCase)
               || Genre.Contains(needle, StringComparison.OrdinalIgnoreCase)
               || StudioName.Contains(needle, StringComparison.OrdinalIgnoreCase);
    }
}
