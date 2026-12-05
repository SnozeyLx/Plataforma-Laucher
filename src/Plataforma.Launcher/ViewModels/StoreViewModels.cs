using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Plataforma.Launcher.Services;

namespace Plataforma.Launcher.ViewModels;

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

    [ObservableProperty]
    private string? iconUrl;

    [ObservableProperty]
    private string? bannerUrl;

    [ObservableProperty]
    private int priceCents;

    [ObservableProperty]
    private int discountPercent;

    [ObservableProperty]
    private string category = string.Empty;

    [ObservableProperty]
    private DateTimeOffset? releaseDateUtc;

    /// <summary>Wide art for cards and the hero: banner first, icon as fallback.</summary>
    public string? ArtUrl => string.IsNullOrWhiteSpace(BannerUrl) ? IconUrl : BannerUrl;

    public bool IsFree => PriceCents <= 0;

    public int EffectivePriceCents => DisplayFormat.EffectivePriceCents(PriceCents, DiscountPercent);

    public bool HasOriginalPrice => !IsFree && DiscountPercent > 0;

    public bool CanPurchase => !IsPurchased;

    public bool CanAcquireFree => !IsPurchased && IsFree;

    /// <summary>Paid and not owned yet: opens the checkout drawer.</summary>
    public bool CanBuy => !IsPurchased && !IsFree;

    public string BuyButtonText => $"Comprar · {Price}";

    public string PlatformsText => string.Join(" · ", new[]
    {
        SupportsWindows ? "Windows" : null,
        SupportsWebGl ? "Navegador" : null,
        SupportsMobile ? "Mobile" : null
    }.Where(item => item is not null));

    public string ReleaseDateText => ReleaseDateUtc is { } date ? date.ToLocalTime().ToString("dd/MM/yyyy") : "Em breve";

    public bool HasDiscount => !string.IsNullOrWhiteSpace(Discount);

    public bool HasStudioSlug => !string.IsNullOrWhiteSpace(StudioSlug);

    public string WishlistButtonText => IsWishlisted ? "♥ Na Lista de Desejos" : "♡ Lista de Desejos";

    public string WishlistGlyph => IsWishlisted ? "♥" : "♡";

    public string WebGlAccessText => !SupportsWebGl
        ? "Somente Desktop"
        : IsPurchased
            ? "▶ WebGL Liberado"
            : "🔒 WebGL (Requer jogo)";

    partial void OnIsPurchasedChanged(bool value)
    {
        OnPropertyChanged(nameof(CanPurchase));
        OnPropertyChanged(nameof(CanAcquireFree));
        OnPropertyChanged(nameof(CanBuy));
        OnPropertyChanged(nameof(WebGlAccessText));
    }

    partial void OnPriceChanged(string value) => OnPropertyChanged(nameof(BuyButtonText));

    partial void OnPriceCentsChanged(int value)
    {
        OnPropertyChanged(nameof(IsFree));
        OnPropertyChanged(nameof(EffectivePriceCents));
        OnPropertyChanged(nameof(HasOriginalPrice));
        OnPropertyChanged(nameof(CanAcquireFree));
        OnPropertyChanged(nameof(CanBuy));
    }

    partial void OnDiscountPercentChanged(int value)
    {
        OnPropertyChanged(nameof(EffectivePriceCents));
        OnPropertyChanged(nameof(HasOriginalPrice));
    }

    partial void OnIconUrlChanged(string? value) => OnPropertyChanged(nameof(ArtUrl));

    partial void OnBannerUrlChanged(string? value) => OnPropertyChanged(nameof(ArtUrl));

    partial void OnReleaseDateUtcChanged(DateTimeOffset? value) => OnPropertyChanged(nameof(ReleaseDateText));

    partial void OnIsWishlistedChanged(bool value)
    {
        OnPropertyChanged(nameof(WishlistButtonText));
        OnPropertyChanged(nameof(WishlistGlyph));
    }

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
