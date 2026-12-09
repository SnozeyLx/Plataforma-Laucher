using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Plataforma.Launcher.Models;
using Plataforma.Launcher.Services;

namespace Plataforma.Launcher.ViewModels;

/// <summary>
/// Community feed: what is happening in the ON FIRE games (update notes, releases, upcoming launches, promotions,
/// new market items), filtered by game and by kind, with the upcoming launches on the side.
/// </summary>
public sealed partial class CommunityViewModel(PlatformApiClient api) : ObservableObject
{
    private const string All = "";

    private List<CommunityPostViewModel> _allPosts = [];
    private DateTime _lastRefreshUtc = DateTime.MinValue;

    [ObservableProperty]
    private bool isLoading;

    [ObservableProperty]
    private string errorMessage = string.Empty;

    [ObservableProperty]
    private string gameFilter = All;

    [ObservableProperty]
    private string kindFilter = All;

    public ObservableCollection<FilterChipViewModel> GameChips { get; } = [];

    public ObservableCollection<FilterChipViewModel> KindChips { get; } =
    [
        new(All, "Tudo"),
        new("Update", "Atualizações"),
        new("Launch", "Lançamentos"),
        new("Upcoming", "Em breve"),
        new("Sale", "Promoções"),
        new("Items", "Itens novos")
    ];

    public ObservableCollection<CommunityPostViewModel> Posts { get; } = [];

    public ObservableCollection<CommunityPostViewModel> Upcoming { get; } = [];

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public bool HasNoPosts => !IsLoading && !HasError && Posts.Count == 0;
    public bool HasUpcoming => Upcoming.Count > 0;

    [RelayCommand]
    public async Task RefreshAsync()
    {
        IsLoading = true;
        ErrorMessage = string.Empty;
        _lastRefreshUtc = DateTime.UtcNow;
        try
        {
            var feed = await api.GetCommunityFeedAsync(null, CancellationToken.None);
            _allPosts = feed.Select(post => new CommunityPostViewModel(post)).ToList();
            RebuildGameChips();
            Rebuild();
        }
        catch (Exception exception)
        {
            ErrorMessage = exception.Message;
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(HasNoPosts));
        }
    }

    public Task RefreshIfStaleAsync() =>
        DateTime.UtcNow - _lastRefreshUtc < TimeSpan.FromMinutes(2) ? Task.CompletedTask : RefreshAsync();

    [RelayCommand]
    private void SelectGame(FilterChipViewModel? chip) => GameFilter = chip?.Key ?? All;

    [RelayCommand]
    private void SelectKind(FilterChipViewModel? chip) => KindFilter = chip?.Key ?? All;

    private void RebuildGameChips()
    {
        var games = _allPosts
            .GroupBy(post => post.GameSlug)
            .Select(group => (Slug: group.Key, Title: group.First().GameTitle))
            .OrderBy(game => game.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        if (GameFilter != All && games.All(game => game.Slug != GameFilter))
        {
            GameFilter = All;
        }

        GameChips.Clear();
        GameChips.Add(new FilterChipViewModel(All, "Todos os jogos"));
        foreach (var game in games)
        {
            GameChips.Add(new FilterChipViewModel(game.Slug, game.Title));
        }
    }

    private void Rebuild()
    {
        var byGame = _allPosts.Where(post => GameFilter == All || post.GameSlug == GameFilter).ToList();

        Posts.Clear();
        foreach (var post in byGame.Where(post => KindFilter == All || post.Kind == KindFilter))
        {
            Posts.Add(post);
        }

        Upcoming.Clear();
        foreach (var post in byGame.Where(post => post.Kind == "Upcoming"))
        {
            Upcoming.Add(post);
        }

        foreach (var chip in GameChips)
        {
            chip.IsActive = chip.Key == GameFilter;
        }

        foreach (var chip in KindChips)
        {
            chip.IsActive = chip.Key == KindFilter;
            chip.Count = chip.Key == All ? byGame.Count : byGame.Count(post => post.Kind == chip.Key);
        }

        OnPropertyChanged(nameof(HasNoPosts));
        OnPropertyChanged(nameof(HasUpcoming));
    }

    partial void OnGameFilterChanged(string value) => Rebuild();

    partial void OnKindFilterChanged(string value) => Rebuild();

    partial void OnErrorMessageChanged(string value)
    {
        OnPropertyChanged(nameof(HasError));
        OnPropertyChanged(nameof(HasNoPosts));
    }

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(HasNoPosts));
}

/// <summary>A selectable filter chip with an optional count.</summary>
public sealed partial class FilterChipViewModel(string key, string title) : ObservableObject
{
    [ObservableProperty]
    private bool isActive;

    [ObservableProperty]
    private int count = -1;

    public string Key { get; } = key;
    public string Title { get; } = title;
    public string Label => Count >= 0 ? $"{Title}  {Count}" : Title;

    partial void OnCountChanged(int value) => OnPropertyChanged(nameof(Label));
}

/// <summary>One feed post card.</summary>
public sealed class CommunityPostViewModel
{
    public CommunityPostViewModel(CommunityPostResponse post)
    {
        Kind = post.Kind;
        Title = post.Title;
        Body = post.Body;
        GameSlug = post.GameSlug;
        GameTitle = post.GameTitle;
        GameInitial = string.IsNullOrWhiteSpace(post.GameTitle) ? "?" : post.GameTitle[..1].ToUpperInvariant();
        GameIconUrl = PlatformLinks.ResolveAsset(post.GameIconUrl)?.AbsoluteUri;
        ImageUrl = PlatformLinks.ResolveAsset(post.ImageUrl)?.AbsoluteUri;
        Byline = string.IsNullOrWhiteSpace(post.StudioName)
            ? DisplayFormat.RelativeTime(post.PublishedAtUtc)
            : $"{post.StudioName} · {DisplayFormat.RelativeTime(post.PublishedAtUtc)}";
        // The first highlight is already the body of update posts.
        Highlights = post.Kind == "Update" ? post.Highlights.Skip(1).ToList() : post.Highlights;

        (KindLabel, KindColor, KindGlyph) = post.Kind switch
        {
            "Update" => ("ATUALIZAÇÃO", "#38BDF8", "🛠"),
            "Launch" => ("LANÇAMENTO", "#34D399", "🚀"),
            "Upcoming" => ("EM BREVE", "#C084FC", "📅"),
            "Sale" => ("PROMOÇÃO", "#F97316", "🏷"),
            "Items" => ("NOVO NO MERCADO", "#FBBF24", "💎"),
            _ => ("NOVIDADE", "#94A3B8", "📣")
        };
        ActionLabel = post.Kind switch
        {
            "Items" => "Abrir mercado",
            "Sale" => "Ver promoção",
            "Update" => "Ver notas na loja",
            _ => "Ver na loja"
        };
        OpensMarket = post.Kind == "Items";
    }

    public string Kind { get; }
    public string Title { get; }
    public string Body { get; }
    public string GameSlug { get; }
    public string GameTitle { get; }
    public string GameInitial { get; }
    public string? GameIconUrl { get; }
    public string? ImageUrl { get; }
    public bool HasImage => ImageUrl is not null;
    public string Byline { get; }
    public IReadOnlyList<string> Highlights { get; }
    public bool HasHighlights => Highlights.Count > 0;
    public string KindLabel { get; }
    public string KindColor { get; }
    public string KindGlyph { get; }
    public string ActionLabel { get; }
    public bool OpensMarket { get; }
    public bool OpensStore => !OpensMarket;
}
