using System.Collections.ObjectModel;
using System.Text.Json;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Plataforma.Launcher.Models;
using Plataforma.Launcher.Services;

namespace Plataforma.Launcher.ViewModels;

/// <summary>
/// The store page of one game: gallery, patch notes, reviews and comments (same data as the web page).
/// Buying, wishlist and playing stay on <see cref="MainViewModel"/>.
/// </summary>
public sealed partial class GameDetailViewModel : ObservableObject
{
    public const int MinReviewLength = 10;
    public const int MaxReviewLength = 4000;
    public const int MaxCommentLength = 1000;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly PlatformApiClient _api;
    private readonly Action<string, string, string> _pushToast;
    private string? _reviewsCursor;
    private string? _commentsCursor;

    [ObservableProperty]
    private string? selectedScreenshot;

    [ObservableProperty]
    private GameReviewSummaryResponse summary = new(0, 0, 0, "Sem avaliações");

    [ObservableProperty]
    private bool canReview;

    [ObservableProperty]
    private ReviewItemViewModel? viewerReview;

    [ObservableProperty]
    private bool isEditingReview;

    [ObservableProperty]
    private bool? draftRecommended;

    [ObservableProperty]
    private string draftBody = string.Empty;

    [ObservableProperty]
    private string reviewFilter = "all";

    [ObservableProperty]
    private bool hasMoreReviews;

    [ObservableProperty]
    private bool isSavingReview;

    [ObservableProperty]
    private int totalComments;

    [ObservableProperty]
    private string commentDraft = string.Empty;

    [ObservableProperty]
    private bool hasMoreComments;

    [ObservableProperty]
    private bool isPostingComment;

    public GameDetailViewModel(
        PlatformApiClient api,
        StoreGameViewModel game,
        bool isAuthenticated,
        Action<string, string, string> pushToast)
    {
        _api = api;
        _pushToast = pushToast;
        Game = game;
        IsAuthenticated = isAuthenticated;
    }

    public StoreGameViewModel Game { get; }

    public bool IsAuthenticated { get; }

    public ObservableCollection<string> Screenshots { get; } = [];

    public ObservableCollection<ChangelogEntryViewModel> Changelog { get; } = [];

    public ObservableCollection<ReviewItemViewModel> Reviews { get; } = [];

    public ObservableCollection<CommentItemViewModel> Comments { get; } = [];

    public bool HasScreenshots => Screenshots.Count > 0;
    public bool HasManyScreenshots => Screenshots.Count > 1;
    public bool HasChangelog => Changelog.Count > 0;

    /// <summary>The large media: the selected screenshot, or the game's banner.</summary>
    public string? MainMediaUrl => SelectedScreenshot ?? Game.ArtUrl;

    public bool HasReviews => Summary.TotalReviews > 0;
    public string SummaryLabel => Summary.Label;
    public string SummaryDetail => Summary.TotalReviews == 0
        ? "Seja o primeiro a avaliar"
        : $"{Summary.PositivePercent}% de {Summary.TotalReviews} {(Summary.TotalReviews == 1 ? "avaliação" : "avaliações")} recomendam";
    public string SummaryColor => Summary.TotalReviews == 0
        ? "#94A3B8"
        : Summary.PositivePercent >= 70 ? "#7DD3FC" : Summary.PositivePercent >= 40 ? "#FCD34D" : "#FDA4AF";
    public double PositiveBarValue => Summary.PositivePercent;

    public bool HasViewerReview => ViewerReview is not null;
    public bool ShowReviewEditor => CanReview && (IsEditingReview || ViewerReview is null);
    public bool ShowViewerReview => ViewerReview is not null && !IsEditingReview;
    public bool ShowReviewHint => !CanReview && ViewerReview is null;
    public string ReviewHint => IsAuthenticated
        ? "Só quem tem o jogo na biblioteca pode avaliar."
        : "Entre na sua conta para avaliar.";
    public bool IsDraftYes => DraftRecommended == true;
    public bool IsDraftNo => DraftRecommended == false;
    public string DraftCounter => $"{DraftBody.Length}/{MaxReviewLength}";
    public bool CanSubmitReview => !IsSavingReview && DraftRecommended is not null && DraftBody.Trim().Length >= MinReviewLength;
    public string SubmitReviewText => IsSavingReview ? "Salvando…" : ViewerReview is null ? "Publicar avaliação" : "Salvar alterações";

    public bool IsFilterAll => ReviewFilter == "all";
    public bool IsFilterPositive => ReviewFilter == "positive";
    public bool IsFilterNegative => ReviewFilter == "negative";
    /// <summary>Only when the filter hides other players' reviews (the viewer's own one is shown above).</summary>
    public bool HasNoReviewItems => Reviews.Count == 0 && Summary.TotalReviews > (ViewerReview is null ? 0 : 1);

    public string CommentsHeader => TotalComments == 1 ? "1 comentário" : $"{TotalComments} comentários";
    public string CommentCounter => $"{CommentDraft.Length}/{MaxCommentLength}";
    public bool CanPostComment => IsAuthenticated && !IsPostingComment && !string.IsNullOrWhiteSpace(CommentDraft);
    public bool HasNoComments => Comments.Count == 0;

    /// <summary>Fills gallery and patch notes from the detail response, then loads reviews and comments.</summary>
    public async Task LoadAsync(StoreGameDetailResponse? detail)
    {
        if (detail is not null)
        {
            foreach (var url in ParseList<string>(detail.ScreenshotsJson).Where(url => !string.IsNullOrWhiteSpace(url)))
            {
                Screenshots.Add(url);
            }

            foreach (var entry in ParseList<GameChangelogEntry>(detail.ChangelogJson).Take(10))
            {
                Changelog.Add(new ChangelogEntryViewModel(entry));
            }

            SelectedScreenshot = Screenshots.FirstOrDefault();
            OnPropertyChanged(nameof(HasScreenshots));
            OnPropertyChanged(nameof(HasManyScreenshots));
            OnPropertyChanged(nameof(HasChangelog));
        }

        await Task.WhenAll(LoadReviewsAsync(reset: true), LoadCommentsAsync(reset: true));
    }

    [RelayCommand]
    private void SelectScreenshot(string? url) => SelectedScreenshot = url;

    [RelayCommand]
    private async Task SetReviewFilterAsync(string? filter)
    {
        ReviewFilter = filter is "positive" or "negative" ? filter : "all";
        await LoadReviewsAsync(reset: true);
    }

    [RelayCommand]
    private Task LoadMoreReviewsAsync() => LoadReviewsAsync(reset: false);

    [RelayCommand]
    private void SetDraftRecommended(string? value) => DraftRecommended = value == "yes";

    [RelayCommand]
    private void EditReview()
    {
        if (ViewerReview is null)
        {
            return;
        }

        DraftRecommended = ViewerReview.IsRecommended;
        DraftBody = ViewerReview.Body;
        IsEditingReview = true;
    }

    [RelayCommand]
    private void CancelEditReview()
    {
        IsEditingReview = false;
        DraftRecommended = null;
        DraftBody = string.Empty;
    }

    [RelayCommand]
    private async Task SubmitReviewAsync()
    {
        if (!CanSubmitReview || DraftRecommended is not { } recommended)
        {
            return;
        }

        IsSavingReview = true;
        try
        {
            await _api.UpsertReviewAsync(Game.Slug, new UpsertGameReviewRequest(recommended, DraftBody.Trim()), CancellationToken.None);
            _pushToast("Avaliação publicada", "Obrigado por contar o que achou do jogo.", "success");
            CancelEditReview();
            await LoadReviewsAsync(reset: true);
        }
        catch (Exception exception)
        {
            _pushToast("Avaliação não salva", exception.Message, "error");
        }
        finally
        {
            IsSavingReview = false;
        }
    }

    [RelayCommand]
    private async Task DeleteReviewAsync()
    {
        try
        {
            await _api.DeleteReviewAsync(Game.Slug, CancellationToken.None);
            _pushToast("Avaliação removida", string.Empty, "info");
            CancelEditReview();
            await LoadReviewsAsync(reset: true);
        }
        catch (Exception exception)
        {
            _pushToast("Não foi possível remover", exception.Message, "error");
        }
    }

    [RelayCommand]
    private Task LoadMoreCommentsAsync() => LoadCommentsAsync(reset: false);

    [RelayCommand]
    private async Task PostCommentAsync()
    {
        if (!CanPostComment)
        {
            return;
        }

        IsPostingComment = true;
        try
        {
            var created = await _api.CreateCommentAsync(Game.Slug, CommentDraft.Trim(), CancellationToken.None);
            Comments.Insert(0, new CommentItemViewModel(created));
            TotalComments++;
            CommentDraft = string.Empty;
            OnPropertyChanged(nameof(HasNoComments));
        }
        catch (Exception exception)
        {
            _pushToast("Comentário não enviado", exception.Message, "error");
        }
        finally
        {
            IsPostingComment = false;
        }
    }

    [RelayCommand]
    private async Task DeleteCommentAsync(CommentItemViewModel? comment)
    {
        if (comment is null)
        {
            return;
        }

        try
        {
            await _api.DeleteCommentAsync(Game.Slug, comment.CommentId, CancellationToken.None);
            Comments.Remove(comment);
            TotalComments = Math.Max(0, TotalComments - 1);
            OnPropertyChanged(nameof(HasNoComments));
        }
        catch (Exception exception)
        {
            _pushToast("Não foi possível remover", exception.Message, "error");
        }
    }

    private async Task LoadReviewsAsync(bool reset)
    {
        try
        {
            var page = await _api.GetReviewsAsync(
                Game.Slug,
                ReviewFilter == "all" ? null : ReviewFilter,
                reset ? null : _reviewsCursor,
                CancellationToken.None);

            if (reset)
            {
                Reviews.Clear();
            }

            Summary = page.Summary;
            CanReview = page.CanReview;
            ViewerReview = page.ViewerReview is null ? null : new ReviewItemViewModel(page.ViewerReview);
            foreach (var item in page.Items.Where(item => !item.IsOwn))
            {
                Reviews.Add(new ReviewItemViewModel(item));
            }

            _reviewsCursor = page.NextCursor;
            HasMoreReviews = !string.IsNullOrWhiteSpace(page.NextCursor);
        }
        catch
        {
            HasMoreReviews = false;
        }

        OnPropertyChanged(nameof(HasNoReviewItems));
    }

    private async Task LoadCommentsAsync(bool reset)
    {
        try
        {
            var page = await _api.GetCommentsAsync(Game.Slug, reset ? null : _commentsCursor, CancellationToken.None);
            if (reset)
            {
                Comments.Clear();
            }

            TotalComments = page.TotalComments;
            foreach (var item in page.Items)
            {
                Comments.Add(new CommentItemViewModel(item));
            }

            _commentsCursor = page.NextCursor;
            HasMoreComments = !string.IsNullOrWhiteSpace(page.NextCursor);
        }
        catch
        {
            HasMoreComments = false;
        }

        OnPropertyChanged(nameof(HasNoComments));
    }

    private static IReadOnlyList<T> ParseList<T>(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<T>>(json, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    partial void OnSelectedScreenshotChanged(string? value) => OnPropertyChanged(nameof(MainMediaUrl));

    partial void OnSummaryChanged(GameReviewSummaryResponse value)
    {
        OnPropertyChanged(nameof(HasReviews));
        OnPropertyChanged(nameof(SummaryLabel));
        OnPropertyChanged(nameof(SummaryDetail));
        OnPropertyChanged(nameof(SummaryColor));
        OnPropertyChanged(nameof(PositiveBarValue));
    }

    partial void OnCanReviewChanged(bool value) => RaiseReviewEditorState();

    partial void OnViewerReviewChanged(ReviewItemViewModel? value) => RaiseReviewEditorState();

    partial void OnIsEditingReviewChanged(bool value) => RaiseReviewEditorState();

    partial void OnDraftRecommendedChanged(bool? value)
    {
        OnPropertyChanged(nameof(IsDraftYes));
        OnPropertyChanged(nameof(IsDraftNo));
        OnPropertyChanged(nameof(CanSubmitReview));
    }

    partial void OnDraftBodyChanged(string value)
    {
        OnPropertyChanged(nameof(DraftCounter));
        OnPropertyChanged(nameof(CanSubmitReview));
    }

    partial void OnIsSavingReviewChanged(bool value)
    {
        OnPropertyChanged(nameof(CanSubmitReview));
        OnPropertyChanged(nameof(SubmitReviewText));
    }

    partial void OnReviewFilterChanged(string value)
    {
        OnPropertyChanged(nameof(IsFilterAll));
        OnPropertyChanged(nameof(IsFilterPositive));
        OnPropertyChanged(nameof(IsFilterNegative));
    }

    partial void OnTotalCommentsChanged(int value) => OnPropertyChanged(nameof(CommentsHeader));

    partial void OnCommentDraftChanged(string value)
    {
        OnPropertyChanged(nameof(CommentCounter));
        OnPropertyChanged(nameof(CanPostComment));
    }

    partial void OnIsPostingCommentChanged(bool value) => OnPropertyChanged(nameof(CanPostComment));

    private void RaiseReviewEditorState()
    {
        OnPropertyChanged(nameof(HasNoReviewItems));
        OnPropertyChanged(nameof(HasViewerReview));
        OnPropertyChanged(nameof(ShowReviewEditor));
        OnPropertyChanged(nameof(ShowViewerReview));
        OnPropertyChanged(nameof(ShowReviewHint));
        OnPropertyChanged(nameof(SubmitReviewText));
    }
}

public sealed class ChangelogEntryViewModel(GameChangelogEntry entry)
{
    public string Version { get; } = string.IsNullOrWhiteSpace(entry.Version) ? "Atualização" : entry.Version;

    public string DateText { get; } = DateTime.TryParse(entry.Date, out var date) ? date.ToString("dd/MM/yyyy") : entry.Date ?? string.Empty;

    public IReadOnlyList<string> Highlights { get; } = entry.Highlights?.Where(item => !string.IsNullOrWhiteSpace(item)).ToArray() ?? [];
}

public sealed class ReviewItemViewModel(GameReviewResponse review)
{
    public Guid ReviewId { get; } = review.ReviewId;
    public string PlayerName { get; } = review.PlayerName;
    public Bitmap? AvatarBitmap { get; } = LauncherAvatarCatalog.GetBitmap(review.ProfileIconId);
    public string AvatarHex { get; } = LauncherAvatarCatalog.GetAccentHex(review.ProfileIconId);
    public bool IsRecommended { get; } = review.IsRecommended;
    public string Body { get; } = review.Body;
    public string VerdictText { get; } = review.IsRecommended ? "👍  Recomenda" : "👎  Não recomenda";
    public string VerdictColor { get; } = review.IsRecommended ? "#7DD3FC" : "#FDA4AF";
    public string MetaText { get; } =
        $"{DisplayFormat.Playtime(review.PlaytimeSeconds)} jogadas · {DisplayFormat.RelativeTime(review.CreatedAtUtc)}"
        + (review.UpdatedAtUtc > review.CreatedAtUtc.AddMinutes(1) ? " · editada" : string.Empty);
}

public sealed class CommentItemViewModel(GameCommentResponse comment)
{
    public Guid CommentId { get; } = comment.CommentId;
    public string PlayerName { get; } = comment.PlayerName;
    public Bitmap? AvatarBitmap { get; } = LauncherAvatarCatalog.GetBitmap(comment.ProfileIconId);
    public string AvatarHex { get; } = LauncherAvatarCatalog.GetAccentHex(comment.ProfileIconId);
    public string Body { get; } = comment.Body;
    public bool AuthorOwnsGame { get; } = comment.AuthorOwnsGame;
    public bool CanDelete { get; } = comment.CanDelete;
    public string DateText { get; } = DisplayFormat.RelativeTime(comment.CreatedAtUtc);
}
