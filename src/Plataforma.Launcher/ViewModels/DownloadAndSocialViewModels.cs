using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Plataforma.Launcher.Services;

namespace Plataforma.Launcher.ViewModels;

public partial class DownloadQueueItemViewModel : ObservableObject
{
    [ObservableProperty]
    private string slug = string.Empty;

    [ObservableProperty]
    private string title = string.Empty;

    [ObservableProperty]
    private string statusLabel = "Preparando...";

    [ObservableProperty]
    private double percent;

    [ObservableProperty]
    private string percentLabel = "0%";

    [ObservableProperty]
    private string sizeSummary = "Calculando tamanho...";

    [ObservableProperty]
    private string remainingSummary = string.Empty;

    [ObservableProperty]
    private string etaLabel = string.Empty;

    [ObservableProperty]
    private bool isActive;

    [ObservableProperty]
    private bool isCompleted;

    [ObservableProperty]
    private bool isCancelled;

    public bool CanCancel => IsActive;

    partial void OnIsActiveChanged(bool value) => OnPropertyChanged(nameof(CanCancel));
}

public partial class SocialFriendViewModel : ObservableObject
{
    [ObservableProperty]
    private Guid userId;

    [ObservableProperty]
    private string playerName = string.Empty;

    [ObservableProperty]
    private int profileIconId = 1;

    [ObservableProperty]
    private bool isOnline;

    [ObservableProperty]
    private int unreadCount;

    [ObservableProperty]
    private string lastMessagePreview = string.Empty;

    public string Initial => string.IsNullOrWhiteSpace(PlayerName) ? "P" : PlayerName[..1].ToUpperInvariant();

    public Bitmap? AvatarBitmap => LauncherAvatarCatalog.GetBitmap(ProfileIconId);

    public string PresenceColor => IsOnline ? "#22C55E" : "#64748B";

    public string PresenceText => IsOnline ? "Online" : "Offline";

    public bool HasUnread => UnreadCount > 0;

    public bool HasPreview => !string.IsNullOrWhiteSpace(LastMessagePreview);

    partial void OnIsOnlineChanged(bool value)
    {
        OnPropertyChanged(nameof(PresenceColor));
        OnPropertyChanged(nameof(PresenceText));
    }

    partial void OnUnreadCountChanged(int value) => OnPropertyChanged(nameof(HasUnread));

    partial void OnLastMessagePreviewChanged(string value) => OnPropertyChanged(nameof(HasPreview));

    partial void OnProfileIconIdChanged(int value) => OnPropertyChanged(nameof(AvatarBitmap));
}

public partial class SocialSearchResultViewModel : ObservableObject
{
    [ObservableProperty]
    private Guid userId;

    [ObservableProperty]
    private string playerName = string.Empty;

    [ObservableProperty]
    private int profileIconId = 1;

    [ObservableProperty]
    private bool requestSent;

    public string Initial => string.IsNullOrWhiteSpace(PlayerName) ? "P" : PlayerName[..1].ToUpperInvariant();

    public string InviteButtonText => RequestSent ? "Pedido enviado" : "Adicionar";
}

public partial class SocialRequestViewModel : ObservableObject
{
    [ObservableProperty]
    private Guid requestId;

    [ObservableProperty]
    private Guid userId;

    [ObservableProperty]
    private string playerName = string.Empty;

    [ObservableProperty]
    private int profileIconId = 1;

    [ObservableProperty]
    private string createdAtLabel = string.Empty;

    [ObservableProperty]
    private bool isIncoming;

    public string Initial => string.IsNullOrWhiteSpace(PlayerName) ? "P" : PlayerName[..1].ToUpperInvariant();
}

public partial class SocialBlockedViewModel : ObservableObject
{
    [ObservableProperty]
    private Guid userId;

    [ObservableProperty]
    private string playerName = string.Empty;

    [ObservableProperty]
    private string blockedAtLabel = string.Empty;

    public string Initial => string.IsNullOrWhiteSpace(PlayerName) ? "P" : PlayerName[..1].ToUpperInvariant();
}

public partial class SocialChatMessageViewModel : ObservableObject
{
    [ObservableProperty]
    private Guid messageId;

    [ObservableProperty]
    private string senderName = string.Empty;

    [ObservableProperty]
    private string content = string.Empty;

    [ObservableProperty]
    private string timestampLabel = string.Empty;

    [ObservableProperty]
    private bool isFromMe;

    public string BubbleBackground => IsFromMe ? "#EA580C" : "#162033";

    public string BubbleAlignment => IsFromMe ? "Right" : "Left";
}

public partial class NotificationItemViewModel : ObservableObject
{
    [ObservableProperty]
    private Guid id;

    [ObservableProperty]
    private string title = string.Empty;

    [ObservableProperty]
    private string body = string.Empty;

    [ObservableProperty]
    private string timestampLabel = string.Empty;

    [ObservableProperty]
    private bool isRead;

    public string OpacityValue => IsRead ? "0.65" : "1.0";
}

public partial class SessionDeviceViewModel : ObservableObject
{
    [ObservableProperty]
    private Guid familyId;

    [ObservableProperty]
    private string clientPlatform = string.Empty;

    [ObservableProperty]
    private string deviceName = string.Empty;

    [ObservableProperty]
    private string lastUsedLabel = string.Empty;

    [ObservableProperty]
    private string expiresLabel = string.Empty;
}

public partial class PlatformAchievementViewModel : ObservableObject
{
    [ObservableProperty]
    private string code = string.Empty;

    [ObservableProperty]
    private string name = string.Empty;

    [ObservableProperty]
    private string description = string.Empty;

    [ObservableProperty]
    private int points;

    [ObservableProperty]
    private long progressCurrent;

    [ObservableProperty]
    private long targetProgress;

    [ObservableProperty]
    private bool isCompleted;

    public double ProgressPercent =>
        TargetProgress <= 0 ? 100 : Math.Clamp((double)ProgressCurrent / TargetProgress * 100.0, 0, 100);

    [ObservableProperty]
    private DateTimeOffset? completedAtUtc;

    [ObservableProperty]
    private double globalUnlockPercent;

    [ObservableProperty]
    private string iconGlyph = "🏆";

    public string ProgressLabel =>
        IsCompleted ? $"Concluída (+{Points} XP)" : $"{ProgressCurrent}/{TargetProgress} · +{Points} XP";

    public bool IsLocked => !IsCompleted;

    public bool ShowProgress => !IsCompleted && TargetProgress > 1;

    public bool IsRare => GlobalUnlockPercent > 0 && GlobalUnlockPercent < 10;

    public double CardOpacity => IsCompleted ? 1.0 : 0.62;

    public string PointsLabel => $"+{Points} XP";

    public string ProgressCountLabel => $"{ProgressCurrent} / {TargetProgress}";

    public string UnlockLabel => IsCompleted && CompletedAtUtc.HasValue
        ? $"Desbloqueada em {CompletedAtUtc.Value.ToLocalTime():dd/MM/yyyy HH:mm}"
        : "Bloqueada";

    public string RarityLabel =>
        $"{GlobalUnlockPercent.ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))}% dos jogadores";

    public static string GlyphFor(string? badgeKey) => (badgeKey ?? string.Empty).ToLowerInvariant() switch
    {
        "ember" => "🔥",
        "spark" => "✨",
        "friends" => "🤝",
        "web" or "webgl" => "🌐",
        "collector" => "💎",
        "star" => "⭐",
        _ => "🏆"
    };
}

public partial class GameAchievementGroupViewModel : ObservableObject
{
    [ObservableProperty]
    private string slug = string.Empty;

    [ObservableProperty]
    private string name = string.Empty;

    [ObservableProperty]
    private int unlockedCount;

    [ObservableProperty]
    private int totalCount;

    public System.Collections.ObjectModel.ObservableCollection<PlatformAchievementViewModel> Achievements { get; } = [];

    public double ProgressPercent => TotalCount <= 0 ? 0 : UnlockedCount * 100.0 / TotalCount;

    public string SummaryLabel => $"{UnlockedCount} de {TotalCount} · {Math.Round(ProgressPercent)}%";

    public string Initial => string.IsNullOrWhiteSpace(Name) ? "?" : Name[..1].ToUpperInvariant();
}
