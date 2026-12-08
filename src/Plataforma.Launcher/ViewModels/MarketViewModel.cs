using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Plataforma.Launcher.Models;
using Plataforma.Launcher.Services;

namespace Plataforma.Launcher.ViewModels;

/// <summary>
/// Item market inside the launcher: a storefront (featured item, trending, one shelf per item kind) or a compact
/// sortable list, filtered by game, plus the player's inventory grouped the same way. Buying spends the wallet
/// balance (store or cheapest player listing); selling and withdrawals stay on the web wallet.
/// </summary>
public sealed partial class MarketViewModel(
    PlatformApiClient api,
    WalletViewModel wallet,
    Action<string, string, string> pushToast) : ObservableObject
{
    private const string AllGames = "";
    private const double CardMinWidth = 232;
    private const double CardGap = 14;

    private List<MarketItemViewModel> _allItems = [];
    private List<InventoryItemResponse> _allInventory = [];
    private DateTime _lastRefreshUtc = DateTime.MinValue;

    [ObservableProperty]
    private string tab = "items";

    /// <summary>"showcase" (featured + shelves) or "list" (compact sortable rows).</summary>
    [ObservableProperty]
    private string layout = "showcase";

    /// <summary>"relevance", "price-asc", "price-desc" or "trending".</summary>
    [ObservableProperty]
    private string sort = "relevance";

    [ObservableProperty]
    private string gameFilter = AllGames;

    [ObservableProperty]
    private string searchText = string.Empty;

    [ObservableProperty]
    private bool isLoading;

    [ObservableProperty]
    private string errorMessage = string.Empty;

    [ObservableProperty]
    private bool isBalanceError;

    [ObservableProperty]
    private InventoryResponse? inventory;

    [ObservableProperty]
    private MarketItemViewModel? featured;

    /// <summary>Cards per row, from the available width (set by the view), so shelves always fill the space.</summary>
    [ObservableProperty]
    private int columns = 4;

    public WalletViewModel Wallet { get; } = wallet;

    public ObservableCollection<GameFilterViewModel> Games { get; } = [];

    public ObservableCollection<MarketItemViewModel> Trending { get; } = [];

    public ObservableCollection<ShelfViewModel<MarketItemViewModel>> Shelves { get; } = [];

    public ObservableCollection<MarketItemViewModel> ListItems { get; } = [];

    public ObservableCollection<ShelfViewModel<InventoryGroupViewModel>> InventoryShelves { get; } = [];

    public bool IsItemsTab => Tab == "items";
    public bool IsInventoryTab => Tab == "inventory";
    public bool IsShowcase => IsItemsTab && Layout == "showcase";
    public bool IsList => IsItemsTab && Layout == "list";
    public bool IsSearching => SearchText.Trim().Length > 0;
    public bool ShowFeatured => IsShowcase && !IsSearching && Featured is not null;
    public bool ShowTrending => IsShowcase && !IsSearching && Trending.Count > 0;
    public bool IsSortRelevance => Sort == "relevance";
    public bool IsSortPriceAsc => Sort == "price-asc";
    public bool IsSortPriceDesc => Sort == "price-desc";
    public bool IsSortTrending => Sort == "trending";
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public bool HasNoItems => !IsLoading && IsItemsTab && ListItems.Count == 0;
    public bool HasNoInventory => !IsLoading && IsInventoryTab && InventoryShelves.Count == 0;
    public string InventoryTotalText => Inventory is null ? "—" : DisplayFormat.Brl(Inventory.TotalValueCents);
    public string InventoryCountText => Inventory is null
        ? string.Empty
        : Inventory.ItemCount == 1 ? "1 item" : $"{Inventory.ItemCount} itens";
    public string FilteredInventoryText
    {
        get
        {
            var copies = FilterByGame(_allInventory, item => item.GameTitle).ToList();
            var value = copies.Sum(copy => (long)copy.CurrentValueCents);
            return $"{copies.Count} {(copies.Count == 1 ? "item" : "itens")} · {DisplayFormat.Brl(value)} pela cotação";
        }
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        IsLoading = true;
        ErrorMessage = string.Empty;
        _lastRefreshUtc = DateTime.UtcNow;
        try
        {
            var itemsTask = api.GetItemsAsync(CancellationToken.None);
            var inventoryTask = api.GetInventoryAsync(CancellationToken.None);
            _allItems = (await itemsTask).Select(item => new MarketItemViewModel(item)).ToList();
            Inventory = await inventoryTask;
            _allInventory = Inventory.Items.ToList();
            RebuildGames();
            Rebuild();
        }
        catch (Exception exception)
        {
            ErrorMessage = exception.Message;
        }
        finally
        {
            IsLoading = false;
            RaiseEmptyStates();
        }
    }

    public Task RefreshIfStaleAsync() =>
        DateTime.UtcNow - _lastRefreshUtc < TimeSpan.FromSeconds(10) ? Task.CompletedTask : RefreshAsync();

    public void Clear()
    {
        _allItems = [];
        _allInventory = [];
        Inventory = null;
        Featured = null;
        Games.Clear();
        Trending.Clear();
        Shelves.Clear();
        ListItems.Clear();
        InventoryShelves.Clear();
    }

    /// <summary>Called by the view when its width changes.</summary>
    public void UpdateWidth(double width)
    {
        var fit = (int)Math.Floor((width + CardGap) / (CardMinWidth + CardGap));
        Columns = Math.Clamp(fit, 1, 6);
    }

    [RelayCommand]
    private void SetTab(string? value) => Tab = value == "inventory" ? "inventory" : "items";

    [RelayCommand]
    private void SetLayout(string? value) => Layout = value == "list" ? "list" : "showcase";

    [RelayCommand]
    private void SetSort(string? value) => Sort = value is "price-asc" or "price-desc" or "trending" ? value : "relevance";

    [RelayCommand]
    private void SelectGame(GameFilterViewModel? game) => GameFilter = game?.Key ?? AllGames;

    /// <summary>First click arms the purchase; the card then asks for confirmation.</summary>
    [RelayCommand]
    private void AskBuy(MarketItemViewModel? item)
    {
        foreach (var other in _allItems)
        {
            other.IsConfirming = ReferenceEquals(other, item) && item.CanBuy;
        }
    }

    [RelayCommand]
    private static void CancelBuy(MarketItemViewModel? item)
    {
        if (item is not null)
        {
            item.IsConfirming = false;
        }
    }

    [RelayCommand]
    private async Task ConfirmBuyAsync(MarketItemViewModel? item)
    {
        if (item is null || item.IsBuying || item.BuyPriceCents is not { } price)
        {
            return;
        }

        item.IsBuying = true;
        ErrorMessage = string.Empty;
        IsBalanceError = false;
        try
        {
            if (item.BuysFromStore)
            {
                await api.BuyItemFromStoreAsync(item.Slug, Guid.NewGuid().ToString("N"), CancellationToken.None);
            }
            else
            {
                var result = await api.BuyCheapestListingAsync(item.Slug, price, CancellationToken.None);
                if (result.Bought == 0)
                {
                    throw new InvalidOperationException("Esse anúncio acabou de ser vendido. Atualizamos os preços, tente de novo.");
                }
            }

            pushToast("Item comprado!", $"{item.Name} está no seu inventário.", "success");
            await Task.WhenAll(RefreshAsync(), Wallet.RefreshAsync());
        }
        catch (PlatformApiException exception) when (exception.StatusCode == System.Net.HttpStatusCode.PaymentRequired)
        {
            ErrorMessage = "Saldo insuficiente. Adicione saldo pelo site ON FIRE e volte para concluir.";
            IsBalanceError = true;
        }
        catch (Exception exception)
        {
            ErrorMessage = exception.Message;
            await RefreshAsync();
        }
        finally
        {
            item.IsBuying = false;
            item.IsConfirming = false;
        }
    }

    private IEnumerable<T> FilterByGame<T>(IEnumerable<T> source, Func<T, string> gameOf) =>
        GameFilter == AllGames
            ? source
            : source.Where(entry => string.Equals(gameOf(entry), GameFilter, StringComparison.CurrentCultureIgnoreCase));

    /// <summary>One chip per game that has items or inventory, with how many of each.</summary>
    private void RebuildGames()
    {
        var titles = _allItems.Select(item => item.GameTitle)
            .Concat(_allInventory.Select(item => item.GameTitle))
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .Order(StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        if (GameFilter != AllGames && !titles.Contains(GameFilter, StringComparer.CurrentCultureIgnoreCase))
        {
            GameFilter = AllGames;
        }

        Games.Clear();
        Games.Add(new GameFilterViewModel(AllGames, "Todos os jogos"));
        foreach (var title in titles)
        {
            Games.Add(new GameFilterViewModel(title, title));
        }

        RefreshGameChips();
    }

    private void RefreshGameChips()
    {
        foreach (var game in Games)
        {
            game.IsActive = game.Key == GameFilter;
            game.Count = IsInventoryTab
                ? _allInventory.Count(item => game.Key == AllGames || string.Equals(item.GameTitle, game.Key, StringComparison.CurrentCultureIgnoreCase))
                : _allItems.Count(item => game.Key == AllGames || string.Equals(item.GameTitle, game.Key, StringComparison.CurrentCultureIgnoreCase));
        }
    }

    private void Rebuild()
    {
        var query = SearchText.Trim();
        var visible = FilterByGame(_allItems, item => item.GameTitle)
            .Where(item => query.Length == 0
                           || item.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                           || item.GameTitle.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                           || item.KindLabel.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                           || item.Rarity.Contains(query, StringComparison.CurrentCultureIgnoreCase))
            .ToList();
        var sorted = Sorted(visible).ToList();

        ListItems.Clear();
        foreach (var item in sorted)
        {
            ListItems.Add(item);
        }

        // Featured: an event pass (championship ticket, season pass) first, else the most valuable buyable item.
        Featured = visible
            .Where(item => item.CanBuy)
            .OrderByDescending(item => item.IsEventPass)
            .ThenByDescending(item => item.RarityRank)
            .ThenByDescending(item => item.PriceCents)
            .FirstOrDefault();

        Trending.Clear();
        foreach (var item in visible.Where(item => item.Change7dPercent > 0 && item != Featured)
                     .OrderByDescending(item => item.Change7dPercent)
                     .Take(Columns))
        {
            Trending.Add(item);
        }

        Shelves.Clear();
        foreach (var shelf in sorted
                     .GroupBy(item => item.Kind)
                     .OrderBy(group => ItemLabels.ShelfOrder(group.Key)))
        {
            Shelves.Add(new ShelfViewModel<MarketItemViewModel>(ItemLabels.ShelfTitle(shelf.Key), ItemLabels.ShelfHint(shelf.Key), shelf.ToList()));
        }

        InventoryShelves.Clear();
        foreach (var shelf in FilterByGame(_allInventory, item => item.GameTitle)
                     .GroupBy(item => item.ItemSlug)
                     .Select(copies => new InventoryGroupViewModel(copies.ToList()))
                     .GroupBy(group => group.Kind)
                     .OrderBy(group => ItemLabels.ShelfOrder(group.Key)))
        {
            InventoryShelves.Add(new ShelfViewModel<InventoryGroupViewModel>(
                ItemLabels.ShelfTitle(shelf.Key),
                string.Empty,
                shelf.OrderByDescending(group => group.TotalValueCents).ToList()));
        }

        RefreshGameChips();
        RaiseEmptyStates();
        OnPropertyChanged(nameof(FilteredInventoryText));
    }

    private IEnumerable<MarketItemViewModel> Sorted(IEnumerable<MarketItemViewModel> items) => Sort switch
    {
        "price-asc" => items.OrderBy(item => item.BuyPriceCents ?? int.MaxValue),
        "price-desc" => items.OrderByDescending(item => item.BuyPriceCents ?? -1),
        "trending" => items.OrderByDescending(item => item.Change7dPercent),
        _ => items.OrderByDescending(item => item.CanBuy)
            .ThenByDescending(item => item.RarityRank)
            .ThenByDescending(item => item.PriceCents)
    };

    private void RaiseEmptyStates()
    {
        OnPropertyChanged(nameof(HasNoItems));
        OnPropertyChanged(nameof(HasNoInventory));
        OnPropertyChanged(nameof(ShowTrending));
        OnPropertyChanged(nameof(ShowFeatured));
    }

    private void RaiseLayout()
    {
        OnPropertyChanged(nameof(IsItemsTab));
        OnPropertyChanged(nameof(IsInventoryTab));
        OnPropertyChanged(nameof(IsShowcase));
        OnPropertyChanged(nameof(IsList));
        RaiseEmptyStates();
    }

    partial void OnTabChanged(string value)
    {
        RaiseLayout();
        RefreshGameChips();
    }

    partial void OnLayoutChanged(string value) => RaiseLayout();

    partial void OnSortChanged(string value)
    {
        OnPropertyChanged(nameof(IsSortRelevance));
        OnPropertyChanged(nameof(IsSortPriceAsc));
        OnPropertyChanged(nameof(IsSortPriceDesc));
        OnPropertyChanged(nameof(IsSortTrending));
        Rebuild();
    }

    partial void OnGameFilterChanged(string value) => Rebuild();

    partial void OnSearchTextChanged(string value)
    {
        OnPropertyChanged(nameof(IsSearching));
        Rebuild();
    }

    partial void OnColumnsChanged(int value)
    {
        if (_allItems.Count > 0)
        {
            Rebuild();
        }
    }

    partial void OnFeaturedChanged(MarketItemViewModel? value) => OnPropertyChanged(nameof(ShowFeatured));

    partial void OnErrorMessageChanged(string value) => OnPropertyChanged(nameof(HasError));

    partial void OnIsLoadingChanged(bool value) => RaiseEmptyStates();

    partial void OnInventoryChanged(InventoryResponse? value)
    {
        OnPropertyChanged(nameof(InventoryTotalText));
        OnPropertyChanged(nameof(InventoryCountText));
    }
}

/// <summary>A titled group of cards (one item kind).</summary>
public sealed class ShelfViewModel<T>(string title, string hint, IReadOnlyList<T> items)
{
    public string Title { get; } = title;
    public string Hint { get; } = hint;
    public bool HasHint => Hint.Length > 0;
    public IReadOnlyList<T> Items { get; } = items;
    public string CountText => Items.Count == 1 ? "1 item" : $"{Items.Count} itens";
}

/// <summary>One game chip in the filter bar.</summary>
public sealed partial class GameFilterViewModel(string key, string title) : ObservableObject
{
    [ObservableProperty]
    private bool isActive;

    [ObservableProperty]
    private int count;

    public string Key { get; } = key;
    public string Title { get; } = title;
    public string Label => $"{Title}  {Count}";

    partial void OnCountChanged(int value) => OnPropertyChanged(nameof(Label));
}

/// <summary>Shared labels and look for items in the market and the inventory.</summary>
internal static class ItemLabels
{
    /// <summary>Kinds that give access to an event (not sold by the server yet, but highlighted once they are).</summary>
    public static bool IsEventPass(string kind) => kind is "Ticket" or "SeasonPass" or "Pass";

    public static string Kind(string kind) => kind switch
    {
        "Chip" => "Ficha",
        "Character" => "Personagem",
        "Victory" => "Vitória",
        "Outfit" => "Roupa",
        "TableAnimation" => "Animação de mesa",
        "Ticket" => "Ticket de campeonato",
        "SeasonPass" or "Pass" => "Passe de temporada",
        _ => "Cosmético"
    };

    public static string ShelfTitle(string kind) => kind switch
    {
        "Ticket" => "Tickets de campeonato",
        "SeasonPass" or "Pass" => "Passes de temporada",
        "Character" => "Personagens",
        "Outfit" => "Roupas",
        "Victory" => "Comemorações de vitória",
        "TableAnimation" => "Animações de mesa",
        "Chip" => "Fichas",
        _ => "Cosméticos"
    };

    public static string ShelfHint(string kind) => kind switch
    {
        "Ticket" => "Garanta sua vaga nos campeonatos oficiais.",
        "SeasonPass" or "Pass" => "Recompensas exclusivas durante toda a temporada.",
        "Character" => "Jogue com outro visual na mesa. Comprou, liberou para sempre.",
        "Outfit" => "Troque a roupa do seu personagem.",
        "Victory" => "A animação que toca quando você vence.",
        "TableAnimation" => "Reações para usar durante a partida.",
        "Chip" => "Leve para as mesas de fichas. Também dá para revender.",
        _ => "Visuais e equipamentos dos jogos."
    };

    public static int ShelfOrder(string kind) => kind switch
    {
        "Ticket" => 0,
        "SeasonPass" or "Pass" => 1,
        "Character" => 2,
        "Outfit" => 3,
        "Victory" => 4,
        "TableAnimation" => 5,
        "Chip" => 6,
        _ => 7
    };

    public static string Glyph(string kind) => kind switch
    {
        "Ticket" => "🎟",
        "SeasonPass" or "Pass" => "⭐",
        "Character" => "🎭",
        "Outfit" => "👕",
        "Victory" => "🏆",
        "TableAnimation" => "✨",
        "Chip" => "🪙",
        _ => "💎"
    };

    /// <summary>Unlocks a player only needs once (buying a second copy would be wasted).</summary>
    public static bool IsUnique(string kind) => kind is "Character" or "Victory" or "Outfit" or "TableAnimation" or "SeasonPass" or "Pass";

    public static int RarityRank(string rarity) => rarity.Trim().ToLowerInvariant() switch
    {
        "incomum" => 1,
        "raro" => 2,
        "épico" or "epico" => 3,
        "lendário" or "lendario" => 4,
        "mítico" or "mitico" => 5,
        _ => 0
    };

    public static string RarityColor(string rarity) => RarityRank(rarity) switch
    {
        1 => "#34D399",
        2 => "#38BDF8",
        3 => "#C084FC",
        4 => "#FBBF24",
        5 => "#F87171",
        _ => "#94A3B8"
    };

    /// <summary>The rarity color at low opacity, for the art background.</summary>
    public static string RarityTint(string rarity) => "#26" + RarityColor(rarity)[1..];

    public static string Change(decimal percent) =>
        percent == 0 ? "estável · 7d" : $"{(percent > 0 ? "▲" : "▼")} {Math.Abs(percent):0.#}% · 7d";

    public static string ChangeColor(decimal percent) => percent > 0 ? "#34D399" : percent < 0 ? "#F87171" : "#64748B";

    public static string? Image(string? url) => PlatformLinks.ResolveAsset(url)?.AbsoluteUri;
}

/// <summary>One catalog item card.</summary>
public sealed partial class MarketItemViewModel : ObservableObject
{
    [ObservableProperty]
    private bool isConfirming;

    [ObservableProperty]
    private bool isBuying;

    public MarketItemViewModel(GameItemResponse item)
    {
        Slug = item.Slug;
        Name = item.Name;
        GameTitle = item.GameTitle;
        Description = item.Description ?? string.Empty;
        Kind = item.Kind;
        Rarity = item.Rarity;
        RarityRank = ItemLabels.RarityRank(item.Rarity);
        RarityColor = ItemLabels.RarityColor(item.Rarity);
        RarityTint = ItemLabels.RarityTint(item.Rarity);
        IsEventPass = ItemLabels.IsEventPass(item.Kind);
        KindLabel = item.FaceValue is { } face && item.Kind == "Chip" ? $"Ficha de {face}" : ItemLabels.Kind(item.Kind);
        Glyph = ItemLabels.Glyph(item.Kind);
        ImageUrl = ItemLabels.Image(item.ImageUrl);
        PriceCents = item.CurrentPriceCents;
        PriceText = DisplayFormat.Brl(item.CurrentPriceCents);
        PriceCaption = item.HasMarketQuote ? "cotação entre jogadores" : "preço de lançamento";
        Change7dPercent = item.Change7dPercent;
        ChangeText = ItemLabels.Change(item.Change7dPercent);
        ChangeColor = ItemLabels.ChangeColor(item.Change7dPercent);
        OwnedText = item.OwnedCount switch
        {
            0 => string.Empty,
            1 => "Você tem 1",
            var count => $"Você tem {count}"
        };

        StoreText = item.IsSoldInStore
            ? item.RemainingInStore is { } left ? $"Loja · restam {left}" : "Loja · ilimitado"
            : item.MaxSupply is not null ? "Esgotado na loja" : "Fora da loja";
        IsScarce = item.IsSoldInStore && item.RemainingInStore is <= 25;
        MarketText = item.LowestListingCents is { } lowest
            ? $"{item.ActiveListingCount} {(item.ActiveListingCount == 1 ? "anúncio" : "anúncios")} · a partir de {DisplayFormat.Brl(lowest)}"
            : "Sem anúncios de jogadores";

        // Cheapest way to get one copy: the store or the lowest player listing.
        int? storePrice = item.IsSoldInStore ? item.ReferencePriceCents : null;
        BuysFromStore = storePrice is not null && (item.LowestListingCents is null || storePrice <= item.LowestListingCents);
        BuyPriceCents = BuysFromStore ? storePrice : item.LowestListingCents;

        IsUnlocked = ItemLabels.IsUnique(item.Kind) && item.OwnedCount > 0;
        CanBuy = BuyPriceCents is not null && !IsUnlocked;
        BuyLabel = IsUnlocked
            ? "✓ Já é seu"
            : BuyPriceCents is { } price
                ? $"Comprar · {DisplayFormat.Brl(price)}"
                : "Indisponível";
        ConfirmText = BuyPriceCents is { } total
            ? $"Pagar {DisplayFormat.Brl(total)} com saldo {(BuysFromStore ? "(loja)" : "(de outro jogador)")}?"
            : string.Empty;
        FeaturedTag = IsEventPass ? KindLabel.ToUpperInvariant() : "DESTAQUE";
        FeaturedPitch = IsEventPass
            ? ItemLabels.ShelfHint(item.Kind)
            : string.IsNullOrWhiteSpace(item.Description) ? ItemLabels.ShelfHint(item.Kind) : item.Description;
    }

    public string Slug { get; }
    public string Name { get; }
    public string GameTitle { get; }
    public string Description { get; }
    public bool HasDescription => Description.Length > 0;
    public string Kind { get; }
    public string Rarity { get; }
    public int RarityRank { get; }
    public string RarityColor { get; }
    public string RarityTint { get; }
    public bool IsEventPass { get; }
    public string KindLabel { get; }
    public string Glyph { get; }
    public string? ImageUrl { get; }
    public bool HasImage => ImageUrl is not null;
    public bool HasNoImage => ImageUrl is null;
    public int PriceCents { get; }
    public string PriceText { get; }
    public string PriceCaption { get; }
    public decimal Change7dPercent { get; }
    public string ChangeText { get; }
    public string ChangeColor { get; }
    public string OwnedText { get; }
    public bool IsOwned => OwnedText.Length > 0;
    public string StoreText { get; }
    public bool IsScarce { get; }
    public string MarketText { get; }
    public bool BuysFromStore { get; }
    public int? BuyPriceCents { get; }
    public bool IsUnlocked { get; }
    public bool CanBuy { get; }
    public string BuyLabel { get; }
    public string ConfirmText { get; }
    public string FeaturedTag { get; }
    public string FeaturedPitch { get; }
    public bool ShowBuyButton => !IsConfirming;
    public string ConfirmButtonText => IsBuying ? "Comprando…" : "Confirmar";

    partial void OnIsConfirmingChanged(bool value) => OnPropertyChanged(nameof(ShowBuyButton));

    partial void OnIsBuyingChanged(bool value) => OnPropertyChanged(nameof(ConfirmButtonText));
}

/// <summary>All copies of one item in the inventory.</summary>
public sealed class InventoryGroupViewModel
{
    public InventoryGroupViewModel(IReadOnlyList<InventoryItemResponse> copies)
    {
        var first = copies[0];
        Name = first.ItemName;
        GameTitle = first.GameTitle;
        Kind = first.Kind;
        Rarity = first.Rarity;
        RarityColor = ItemLabels.RarityColor(first.Rarity);
        RarityTint = ItemLabels.RarityTint(first.Rarity);
        KindLabel = first.FaceValue is { } face && first.Kind == "Chip" ? $"Ficha de {face}" : ItemLabels.Kind(first.Kind);
        Glyph = ItemLabels.Glyph(first.Kind);
        ImageUrl = ItemLabels.Image(first.ImageUrl);
        TotalValueCents = copies.Sum(copy => (long)copy.CurrentValueCents);
        QuantityText = copies.Count == 1 ? string.Empty : $"×{copies.Count}";
        UnitValueText = copies.Count == 1 ? "pela cotação" : $"{DisplayFormat.Brl(first.CurrentValueCents)} cada";
        TotalValueText = DisplayFormat.Brl(TotalValueCents);
        ChangeText = ItemLabels.Change(first.Change7dPercent);
        ChangeColor = ItemLabels.ChangeColor(first.Change7dPercent);

        var listed = copies.Count(copy => copy.Status == "Listed");
        var inPlay = copies.Count(copy => copy.Status == "InPlay");
        StatusText = string.Join(" · ", new[]
        {
            listed > 0 ? $"{listed} à venda" : null,
            inPlay > 0 ? $"{inPlay} em jogo" : null,
            copies.Any(copy => !copy.IsTradable) ? "não negociável" : null
        }.Where(part => part is not null));
    }

    public string Name { get; }
    public string GameTitle { get; }
    public string Kind { get; }
    public string Rarity { get; }
    public string RarityColor { get; }
    public string RarityTint { get; }
    public string KindLabel { get; }
    public string Glyph { get; }
    public string? ImageUrl { get; }
    public bool HasImage => ImageUrl is not null;
    public bool HasNoImage => ImageUrl is null;
    public long TotalValueCents { get; }
    public string QuantityText { get; }
    public bool HasQuantity => QuantityText.Length > 0;
    public string UnitValueText { get; }
    public string TotalValueText { get; }
    public string ChangeText { get; }
    public string ChangeColor { get; }
    public string StatusText { get; }
    public bool HasStatus => StatusText.Length > 0;
}
