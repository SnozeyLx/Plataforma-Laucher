namespace Plataforma.Launcher.Models;

/// <summary>A catalog item with its quote, store edition and market data (mirrors the API's GameItemResponse).</summary>
public sealed record GameItemResponse(
    string Slug,
    string Name,
    string? Description,
    string Rarity,
    string? ImageUrl,
    string GameSlug,
    string GameTitle,
    int ReferencePriceCents,
    int CurrentPriceCents,
    bool HasMarketQuote,
    decimal Change7dPercent,
    int? MaxSupply,
    int? RemainingInStore,
    int? LastSalePriceCents,
    int SalesInWindow,
    bool IsSoldInStore,
    bool IsTradable,
    int? LowestListingCents,
    int ActiveListingCount,
    int OwnedCount,
    string Kind = "Cosmetic",
    int? FaceValue = null);

/// <summary>One item copy in the player's inventory.</summary>
public sealed record InventoryItemResponse(
    Guid InventoryItemId,
    string ItemSlug,
    string ItemName,
    string Rarity,
    string? ImageUrl,
    string GameTitle,
    int CurrentValueCents,
    decimal Change7dPercent,
    int AcquiredPriceCents,
    string AcquisitionType,
    DateTimeOffset AcquiredAtUtc,
    string Status,
    bool IsTradable,
    Guid? ActiveListingId,
    int? ListingPriceCents,
    string Kind = "Cosmetic",
    int? FaceValue = null);

/// <summary>The player's inventory and its total value.</summary>
public sealed record InventoryResponse(long TotalValueCents, int ItemCount, IReadOnlyList<InventoryItemResponse> Items);

/// <summary>Result of buying from the store with the wallet balance.</summary>
public sealed record ItemPurchaseResponse(long BalanceCents, int Quantity = 1);

public sealed record BuyCheapestRequest(string ItemSlug, int Quantity, int MaxUnitPriceCents);

/// <summary>Result of buying listings from other players.</summary>
public sealed record BulkMarketPurchaseResponse(int Requested, int Bought, long SpentCents, long BalanceCents);

/// <summary>One community feed post. Kind: Update, Launch, Upcoming, Sale or Items.</summary>
public sealed record CommunityPostResponse(
    string Id,
    string Kind,
    string Title,
    string Body,
    IReadOnlyList<string> Highlights,
    string GameSlug,
    string GameTitle,
    string? GameIconUrl,
    string? ImageUrl,
    string? StudioName,
    string? StudioSlug,
    string? StudioLogoUrl,
    DateTimeOffset PublishedAtUtc);
