namespace Plataforma.Launcher.Models;

/// <summary>Who is signed in, including whether they can open the studio dashboard.</summary>
public sealed record CurrentUserResponse(
    Guid UserId,
    string Email,
    string? PlayerName = null,
    bool IsAdmin = false,
    bool IsStudioMember = false);

public sealed record WalletSummaryResponse(
    long BalanceCents,
    long InventoryValueCents,
    int InventoryItemCount,
    long PendingWithdrawalCents,
    WalletLimitsResponse Limits);

public sealed record WalletLimitsResponse(
    bool PixAvailable,
    int MinDepositCents,
    int MaxDepositCents,
    bool WithdrawalsEnabled);

public sealed record WalletTransactionResponse(
    Guid TransactionId,
    string Type,
    long AmountCents,
    long BalanceAfterCents,
    long FeeCents,
    string Description,
    DateTimeOffset CreatedAtUtc);

public sealed record PixChargeResponse(string BrCode, string? QrCodeImageUrl, string? PaymentLinkUrl);

/// <summary>A Pix top-up. Status is Pending, Completed, Expired or Failed.</summary>
public sealed record WalletDepositResponse(
    Guid DepositId,
    string Status,
    int AmountCents,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ExpiresAtUtc,
    DateTimeOffset? CompletedAtUtc,
    PixChargeResponse? Pix);

public sealed record CreateDepositRequest(int AmountCents);

public sealed record GameReviewSummaryResponse(
    int TotalReviews,
    int PositiveReviews,
    int PositivePercent,
    string Label);

public sealed record GameReviewResponse(
    Guid ReviewId,
    string PlayerName,
    int ProfileIconId,
    bool IsRecommended,
    string Body,
    long PlaytimeSeconds,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    bool IsOwn);

public sealed record GameReviewPageResponse(
    GameReviewSummaryResponse Summary,
    bool CanReview,
    GameReviewResponse? ViewerReview,
    IReadOnlyList<GameReviewResponse> Items,
    string? NextCursor);

public sealed record UpsertGameReviewRequest(bool IsRecommended, string? Body);

public sealed record GameCommentResponse(
    Guid CommentId,
    string PlayerName,
    int ProfileIconId,
    string Body,
    bool AuthorOwnsGame,
    DateTimeOffset CreatedAtUtc,
    bool CanDelete);

public sealed record GameCommentPageResponse(
    int TotalComments,
    IReadOnlyList<GameCommentResponse> Items,
    string? NextCursor);

public sealed record CreateGameCommentRequest(string? Body);

/// <summary>One entry of a game's ChangelogJson, as written by the studio dashboard.</summary>
public sealed record GameChangelogEntry(string? Version, string? Date, IReadOnlyList<string>? Highlights);
