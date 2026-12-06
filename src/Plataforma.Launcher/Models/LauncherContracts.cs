namespace Plataforma.Launcher.Models;

public sealed record LoginRequest(
    string Email,
    string Password,
    string? DeviceName = null,
    string? ClientPlatform = null);

public sealed record TwoFactorLoginRequest(
    string ChallengeToken,
    string? Code = null,
    string? RecoveryCode = null,
    string? DeviceName = null,
    string? ClientPlatform = null);

public sealed record AuthTokensResponse(
    string TokenType,
    string AccessToken,
    DateTime AccessTokenExpiresAtUtc,
    string RefreshToken,
    DateTime RefreshTokenExpiresAtUtc);

public sealed record ForgotPasswordRequest(string Email);

public sealed record LogoutRequest(string RefreshToken);

public sealed record ChangePasswordRequest(
    string CurrentPassword,
    string NewPassword,
    bool RevokeOtherSessions = true,
    string? CurrentRefreshToken = null);

public sealed record SessionInfoResponse(
    Guid FamilyId,
    string ClientPlatform,
    string? DeviceName,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? LastUsedAtUtc,
    DateTimeOffset ExpiresAtUtc);

public sealed record PlayerProfileResponse(
    Guid UserId,
    string? PlayerName,
    int ProfileIconId,
    string? Bio = null,
    int BannerThemeId = 1,
    int PlatformLevel = 1,
    long PlatformExperience = 0,
    string ProfileVisibility = "Public",
    string LibraryVisibility = "FriendsOnly",
    string InventoryVisibility = "FriendsOnly",
    string FriendRequestPolicy = "Everyone",
    string PreferredLanguage = "pt-BR");

public sealed record UpdatePlayerProfileRequest(
    string PlayerName,
    int ProfileIconId,
    string? Bio = null,
    int? BannerThemeId = null,
    string? ProfileVisibility = null,
    string? LibraryVisibility = null,
    string? InventoryVisibility = null,
    string? FriendRequestPolicy = null,
    string? PreferredLanguage = null);

public sealed record GameLibraryItemResponse(
    string Slug,
    string Title,
    string? Description,
    bool IsOwned,
    DateTimeOffset? GrantedAtUtc,
    bool WindowsBuildAvailable,
    bool WebGlBuildAvailable,
    bool LauncherDownloadAvailable,
    bool IsFavorite = false,
    string? LastLaunchedPlatform = null,
    string? IconUrl = null,
    string? LatestVersion = null,
    string? StudioName = null,
    string? StudioSlug = null,
    DateTimeOffset? LastPlayedAtUtc = null,
    long TotalPlaytimeSeconds = 0);

public sealed record GameBuildAccessResponse(
    string GameSlug,
    string Platform,
    string Url,
    DateTimeOffset ExpiresAtUtc);

public sealed record StudioSummaryResponse(
    Guid StudioId,
    string Name,
    string Slug,
    string? LogoUrl,
    bool IsVerified);

public sealed record StoreGameCardResponse(
    string Slug,
    string Title,
    string? Tagline,
    string Category,
    int PriceCents,
    int DiscountPercent,
    string? IconUrl,
    string? BannerUrl,
    bool SupportsWebGl,
    bool SupportsWindows,
    bool SupportsMobile,
    bool IsFeatured,
    StudioSummaryResponse? Studio,
    bool IsOwned,
    bool IsWishlisted);

public sealed record StoreGameDetailResponse(
    string Slug,
    string Title,
    string? Tagline,
    string? Description,
    string Category,
    int PriceCents,
    int DiscountPercent,
    string? IconUrl,
    string? BannerUrl,
    string? TrailerUrl,
    string? ScreenshotsJson,
    string? MinRequirementsJson,
    string? RecRequirementsJson,
    string? LatestVersion,
    string? ChangelogJson,
    DateTimeOffset? ReleaseDateUtc,
    bool SupportsWebGl,
    bool SupportsWindows,
    bool SupportsMobile,
    bool IsOwned,
    bool IsWishlisted,
    bool IsFavorite,
    bool WebGlBuildAvailable,
    bool WindowsBuildAvailable,
    StudioSummaryResponse? Studio);

public sealed record StudioDetailResponse(
    Guid StudioId,
    string Name,
    string Slug,
    string? Description,
    string? LogoUrl,
    string? BannerUrl,
    string? WebsiteUrl,
    bool IsVerified,
    int FollowerCount,
    bool IsFollowing,
    IReadOnlyList<StoreGameCardResponse> Games);

public sealed record WishlistItemResponse(
    string Slug,
    string Title,
    string? Tagline,
    string? IconUrl,
    int PriceCents,
    int DiscountPercent,
    bool NotifyOnDiscount,
    bool SupportsWebGl,
    DateTimeOffset AddedAtUtc);

public sealed record FavoriteToggleRequest(bool IsFavorite);

public sealed record StoreCheckoutRequest(
    IReadOnlyList<string> GameSlugs,
    string? PaymentMethod = null);

public sealed record StoreCheckoutResultResponse(
    bool Succeeded,
    bool PaymentSkipped,
    int TotalCents,
    IReadOnlyList<string> AcquiredSlugs,
    string Message);

public sealed record PlatformAchievementResponse(
    string Code,
    string Name,
    string? Description,
    string BadgeIconKey,
    int Points,
    long TargetProgress,
    long ProgressCurrent,
    DateTimeOffset? CompletedAtUtc,
    double GlobalUnlockPercent = 0);

public sealed record GameAchievementResponse(
    string Code,
    string Name,
    string? Description,
    int Points,
    long TargetProgress,
    long ProgressCurrent,
    DateTimeOffset? CompletedAtUtc,
    double GlobalUnlockPercent);

public sealed record GameAchievementGroupResponse(
    Guid GameId,
    string Slug,
    string Name,
    string? IconUrl,
    string? BannerUrl,
    int TotalCount,
    int UnlockedCount,
    IReadOnlyList<GameAchievementResponse> Achievements);

public sealed record NotificationResponse(
    Guid Id,
    string Type,
    string Title,
    string Body,
    string? ActionPath,
    bool IsRead,
    DateTimeOffset CreatedAtUtc);

public sealed record NotificationFeedResponse(
    int UnreadCount,
    IReadOnlyList<NotificationResponse> Items);

public sealed record PlayerSearchResponse(
    Guid UserId,
    string PlayerName,
    int ProfileIconId = 1);

public sealed record FriendResponse(
    Guid UserId,
    string PlayerName,
    DateTimeOffset FriendsSinceUtc,
    int ProfileIconId = 1,
    bool IsOnline = false,
    int UnreadCount = 0);

public sealed record FriendRequestResponse(
    Guid RequestId,
    Guid UserId,
    string PlayerName,
    string Status,
    DateTimeOffset CreatedAtUtc,
    int ProfileIconId = 1);

public sealed record BlockedPlayerResponse(
    Guid UserId,
    string PlayerName,
    DateTimeOffset BlockedAtUtc);

public sealed record TargetPlayerRequest(Guid TargetUserId);

public sealed record ChatMessageResponse(
    Guid MessageId,
    Guid SenderUserId,
    Guid RecipientUserId,
    string Content,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ReadAtUtc = null);

public sealed record ChatHistoryResponse(
    IReadOnlyList<ChatMessageResponse> Messages,
    int Page,
    int PageSize,
    bool HasMore);

public sealed record ChatConversationSummaryResponse(
    Guid FriendUserId,
    string PlayerName,
    int ProfileIconId,
    bool IsOnline,
    string? LastMessageContent,
    Guid? LastMessageSenderUserId,
    DateTimeOffset? LastMessageAtUtc,
    int UnreadCount);

public sealed record GameRequirementSpec(
    string? Os = null,
    string? Cpu = null,
    string? Ram = null,
    string? Gpu = null,
    string? Storage = null);
