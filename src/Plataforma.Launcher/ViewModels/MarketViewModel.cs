using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Plataforma.Launcher.Models;
using Plataforma.Launcher.Services;

namespace Plataforma.Launcher.ViewModels;

/// <summary>
/// Item market inside the launcher: quotes, buying with the wallet balance (from the store or the cheapest player
/// listing) and the player's inventory. Listing items for sale and withdrawals stay on the web wallet.
/// </summary>
public sealed partial class MarketViewModel(
    PlatformApiClient api,
    WalletViewModel wallet,
    Action<string, string, string> pushToast) : ObservableObject
{
    private List<MarketItemViewModel> _allItems = [];
    private DateTime _lastRefreshUtc = DateTime.MinValue;

    [ObservableProperty]
    private string tab = "items";

    [ObservableProperty]
    private string searchText = string.Empty;

    [ObservableProperty]
    private bool isLoading;

    [ObservableProperty]
    private string errorMessage = string.Empty;

    [ObservableProperty]
    private InventoryResponse? inventory;

    /// <summary>The last error was a short balance: the banner then offers the web top-up.</summary>
    [ObservableProperty]
    private bool isBalanceError;

    public WalletViewModel Wallet { get; } = wallet;

    public ObservableCollection<MarketItemViewModel> Items { get; } = [];

    public ObservableCollection<InventoryGroupViewModel> InventoryGroups { get; } = [];

    public bool IsItemsTab => Tab == "items";
    public bool IsInventoryTab => Tab == "inventory";
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public bool HasNoItems => !IsLoading && Items.Count == 0;
    public bool HasNoInventory => !IsLoading && InventoryGroups.Count == 0;
    public string InventoryTotalText => Inventory is null ? "—" : DisplayFormat.Brl(Inventory.TotalValueCents);
    public string InventoryCountText => Inventory is null
        ? string.Empty
        : Inventory.ItemCount == 1 ? "1 item" : $"{Inventory.ItemCount} itens";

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
            _allItems = (await itemsTask)
                .Select(item => new MarketItemViewModel(item))
                .OrderBy(item => item.GameTitle, StringComparer.CurrentCultureIgnoreCase)
                .ThenByDescending(item => item.PriceCents)
                .ToList();
            Inventory = await inventoryTask;
            ApplyFilter();
            RebuildInventory();
        }
        catch (Exception exception)
        {
            ErrorMessage = exception.Message;
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(HasNoItems));
            OnPropertyChanged(nameof(HasNoInventory));
        }
    }

    public Task RefreshIfStaleAsync() =>
        DateTime.UtcNow - _lastRefreshUtc < TimeSpan.FromSeconds(10) ? Task.CompletedTask : RefreshAsync();

    public void Clear()
    {
        _allItems = [];
        Items.Clear();
        InventoryGroups.Clear();
        Inventory = null;
    }

    [RelayCommand]
    private void SetTab(string? value) => Tab = value == "inventory" ? "inventory" : "items";

    /// <summary>First click arms the purchase; the card then asks for confirmation.</summary>
    [RelayCommand]
    private void AskBuy(MarketItemViewModel? item)
    {
        foreach (var other in Items)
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

    private void ApplyFilter()
    {
        var query = SearchText.Trim();
        Items.Clear();
        foreach (var item in _allItems.Where(item => query.Length == 0
                     || item.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                     || item.GameTitle.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                     || item.KindLabel.Contains(query, StringComparison.CurrentCultureIgnoreCase)))
        {
            Items.Add(item);
        }

        OnPropertyChanged(nameof(HasNoItems));
    }

    /// <summary>Copies of the same item (chips come by the hundred) collapse into one row.</summary>
    private void RebuildInventory()
    {
        InventoryGroups.Clear();
        foreach (var group in (Inventory?.Items ?? [])
                     .GroupBy(item => item.ItemSlug)
                     .Select(copies => new InventoryGroupViewModel(copies.ToList()))
                     .OrderByDescending(group => group.TotalValueCents))
        {
            InventoryGroups.Add(group);
        }

        OnPropertyChanged(nameof(HasNoInventory));
    }

    partial void OnTabChanged(string value)
    {
        OnPropertyChanged(nameof(IsItemsTab));
        OnPropertyChanged(nameof(IsInventoryTab));
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnErrorMessageChanged(string value) => OnPropertyChanged(nameof(HasError));

    partial void OnIsLoadingChanged(bool value)
    {
        OnPropertyChanged(nameof(HasNoItems));
        OnPropertyChanged(nameof(HasNoInventory));
    }

    partial void OnInventoryChanged(InventoryResponse? value)
    {
        OnPropertyChanged(nameof(InventoryTotalText));
        OnPropertyChanged(nameof(InventoryCountText));
    }
}

/// <summary>Shared labels for items in the market and the inventory.</summary>
internal static class ItemLabels
{
    public static string Kind(string kind) => kind switch
    {
        "Chip" => "Ficha",
        "Character" => "Personagem",
        "Victory" => "Vitória",
        "Outfit" => "Roupa",
        "TableAnimation" => "Animação de mesa",
        _ => "Cosmético"
    };

    /// <summary>Unlocks a player only needs once (buying a second copy would be wasted).</summary>
    public static bool IsUnique(string kind) => kind is "Character" or "Victory" or "Outfit" or "TableAnimation";

    public static string RarityColor(string rarity) => rarity.Trim().ToLowerInvariant() switch
    {
        "incomum" => "#34D399",
        "raro" => "#38BDF8",
        "épico" or "epico" => "#C084FC",
        "lendário" or "lendario" => "#FBBF24",
        "mítico" or "mitico" => "#F87171",
        _ => "#94A3B8"
    };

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
        Rarity = item.Rarity;
        RarityColor = ItemLabels.RarityColor(item.Rarity);
        KindLabel = item.FaceValue is { } face && item.Kind == "Chip" ? $"Ficha · {face}" : ItemLabels.Kind(item.Kind);
        ImageUrl = ItemLabels.Image(item.ImageUrl);
        PriceCents = item.CurrentPriceCents;
        PriceText = DisplayFormat.Brl(item.CurrentPriceCents);
        PriceCaption = item.HasMarketQuote ? "cotação entre jogadores" : "preço de lançamento";
        ChangeText = ItemLabels.Change(item.Change7dPercent);
        ChangeColor = ItemLabels.ChangeColor(item.Change7dPercent);
        OwnedText = item.OwnedCount switch
        {
            0 => string.Empty,
            1 => "Você tem 1",
            var count => $"Você tem {count}"
        };

        StoreText = item.IsSoldInStore
            ? item.RemainingInStore is { } left ? $"Loja: {DisplayFormat.Brl(item.ReferencePriceCents)} · restam {left}" : $"Loja: {DisplayFormat.Brl(item.ReferencePriceCents)}"
            : item.MaxSupply is not null ? "Esgotado na loja" : "Fora da loja";
        MarketText = item.LowestListingCents is { } lowest
            ? $"Jogadores: a partir de {DisplayFormat.Brl(lowest)} · {item.ActiveListingCount} {(item.ActiveListingCount == 1 ? "anúncio" : "anúncios")}"
            : "Nenhum anúncio de jogador";

        // Cheapest way to get one copy: the store or the lowest player listing.
        int? storePrice = item.IsSoldInStore ? item.ReferencePriceCents : null;
        BuysFromStore = storePrice is not null && (item.LowestListingCents is null || storePrice <= item.LowestListingCents);
        BuyPriceCents = BuysFromStore ? storePrice : item.LowestListingCents;

        var alreadyUnlocked = ItemLabels.IsUnique(item.Kind) && item.OwnedCount > 0;
        CanBuy = BuyPriceCents is not null && !alreadyUnlocked;
        BuyLabel = alreadyUnlocked
            ? "✓ Já liberado"
            : BuyPriceCents is { } price
                ? $"Comprar · {DisplayFormat.Brl(price)}"
                : "Indisponível";
        ConfirmText = BuyPriceCents is { } total
            ? $"Pagar {DisplayFormat.Brl(total)} com saldo {(BuysFromStore ? "(loja)" : "(de outro jogador)")}?"
            : string.Empty;
    }

    public string Slug { get; }
    public string Name { get; }
    public string GameTitle { get; }
    public string Description { get; }
    public string Rarity { get; }
    public string RarityColor { get; }
    public string KindLabel { get; }
    public string? ImageUrl { get; }
    public string Initial => string.IsNullOrWhiteSpace(Name) ? "?" : Name[..1].ToUpperInvariant();
    public int PriceCents { get; }
    public string PriceText { get; }
    public string PriceCaption { get; }
    public string ChangeText { get; }
    public string ChangeColor { get; }
    public string OwnedText { get; }
    public bool IsOwned => OwnedText.Length > 0;
    public string StoreText { get; }
    public string MarketText { get; }
    public bool BuysFromStore { get; }
    public int? BuyPriceCents { get; }
    public bool CanBuy { get; }
    public string BuyLabel { get; }
    public string ConfirmText { get; }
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
        Rarity = first.Rarity;
        RarityColor = ItemLabels.RarityColor(first.Rarity);
        KindLabel = ItemLabels.Kind(first.Kind);
        ImageUrl = ItemLabels.Image(first.ImageUrl);
        Initial = string.IsNullOrWhiteSpace(first.ItemName) ? "?" : first.ItemName[..1].ToUpperInvariant();
        TotalValueCents = copies.Sum(copy => (long)copy.CurrentValueCents);
        QuantityText = copies.Count == 1 ? "1 unidade" : $"{copies.Count} unidades";
        UnitValueText = $"{DisplayFormat.Brl(first.CurrentValueCents)} cada";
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
    public string Rarity { get; }
    public string RarityColor { get; }
    public string KindLabel { get; }
    public string? ImageUrl { get; }
    public string Initial { get; }
    public long TotalValueCents { get; }
    public string QuantityText { get; }
    public string UnitValueText { get; }
    public string TotalValueText { get; }
    public string ChangeText { get; }
    public string ChangeColor { get; }
    public string StatusText { get; }
    public bool HasStatus => StatusText.Length > 0;
}
