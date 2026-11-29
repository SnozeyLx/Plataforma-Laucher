using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Plataforma.Launcher.ViewModels;

public partial class StoreItemViewModel : ObservableObject
{
    [ObservableProperty]
    private string name = string.Empty;

    [ObservableProperty]
    private string gameName = string.Empty;

    [ObservableProperty]
    private string rarity = string.Empty;

    [ObservableProperty]
    private string price = string.Empty;

    [ObservableProperty]
    private string trendLabel = "+4,2%";

    [ObservableProperty]
    private bool isPhaseTwoLocked = true;
}

public partial class StoreGameViewModel : ObservableObject
{
    [ObservableProperty]
    private string title = string.Empty;

    [ObservableProperty]
    private string slug = string.Empty;

    [ObservableProperty]
    private string tagline = string.Empty;

    [ObservableProperty]
    private string genre = string.Empty;

    [ObservableProperty]
    private string description = string.Empty;

    [ObservableProperty]
    private string price = "Gratuito";

    [ObservableProperty]
    private string originalPrice = string.Empty;

    [ObservableProperty]
    private string discount = string.Empty;

    [ObservableProperty]
    private string coverInitial = "O";

    [ObservableProperty]
    private string accentHex = "#F97316";

    [ObservableProperty]
    private string studioName = "ON FIRE Studio";

    [ObservableProperty]
    private string studioSlug = string.Empty;

    [ObservableProperty]
    private bool isStudioVerified;

    [ObservableProperty]
    private bool supportsWebGl;

    [ObservableProperty]
    private bool supportsWindows;

    [ObservableProperty]
    private bool supportsMobile;

    [ObservableProperty]
    private bool isFeatured;

    [ObservableProperty]
    private bool isPurchased;

    [ObservableProperty]
    private bool isWishlisted;

    [ObservableProperty]
    private bool isSandboxManaged;

    [ObservableProperty]
    private string latestVersion = "1.0.0";

    [ObservableProperty]
    private string minRequirementsSummary = "Windows 10/11 64-bit · 8 GB RAM · DirectX 11";

    [ObservableProperty]
    private string recRequirementsSummary = "Windows 11 64-bit · 16 GB RAM · SSD 10 GB";

    public bool CanPurchase => !IsPurchased;

    public bool CanAcquireFree =>
        !IsPurchased && string.Equals(Price, "Gratuito", StringComparison.OrdinalIgnoreCase);

    public bool HasDiscount => !string.IsNullOrWhiteSpace(Discount);

    public bool HasStudioSlug => !string.IsNullOrWhiteSpace(StudioSlug);

    public string WishlistButtonText => IsWishlisted ? "♥ Na Lista de Desejos" : "♡ Lista de Desejos";

    public string WebGlAccessText => !SupportsWebGl
        ? "Somente Desktop"
        : IsPurchased
            ? "▶ WebGL Liberado"
            : "🔒 WebGL (Requer jogo)";

    partial void OnIsPurchasedChanged(bool value)
    {
        OnPropertyChanged(nameof(CanPurchase));
        OnPropertyChanged(nameof(CanAcquireFree));
        OnPropertyChanged(nameof(WebGlAccessText));
    }

    partial void OnPriceChanged(string value) => OnPropertyChanged(nameof(CanAcquireFree));

    partial void OnIsWishlistedChanged(bool value) => OnPropertyChanged(nameof(WishlistButtonText));

    partial void OnSupportsWebGlChanged(bool value) => OnPropertyChanged(nameof(WebGlAccessText));

    partial void OnDiscountChanged(string value) => OnPropertyChanged(nameof(HasDiscount));

    partial void OnStudioSlugChanged(string value) => OnPropertyChanged(nameof(HasStudioSlug));
}

public partial class StoreStudioDetailViewModel : ObservableObject
{
    [ObservableProperty]
    private string name = string.Empty;

    [ObservableProperty]
    private string slug = string.Empty;

    [ObservableProperty]
    private string description = string.Empty;

    [ObservableProperty]
    private string websiteUrl = string.Empty;

    [ObservableProperty]
    private bool isVerified;

    [ObservableProperty]
    private int followerCount;

    [ObservableProperty]
    private bool isFollowing;

    public ObservableCollection<StoreGameViewModel> Games { get; } = [];

    public string FollowButtonText => IsFollowing ? "Seguindo Produtora ✓" : "+ Seguir Produtora";

    public string FollowerSummary => $"{FollowerCount} seguidores";

    partial void OnIsFollowingChanged(bool value) => OnPropertyChanged(nameof(FollowButtonText));

    partial void OnFollowerCountChanged(int value) => OnPropertyChanged(nameof(FollowerSummary));
}
