using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Plataforma.Launcher.Models;
using Plataforma.Launcher.Services;

namespace Plataforma.Launcher.ViewModels;

/// <summary>
/// Checkout drawer for one game: review, payment with the ON FIRE balance, and receipt. The launcher never takes
/// payments itself: when the balance is short it sends the player to the web wallet to top up.
/// </summary>
public sealed partial class CheckoutViewModel : ObservableObject
{
    private readonly PlatformApiClient _api;
    private readonly Func<StoreCheckoutResultResponse, Task> _onPurchased;

    [ObservableProperty]
    private string step = "review";

    [ObservableProperty]
    private WalletSummaryResponse? wallet;

    [ObservableProperty]
    private bool isSubmitting;

    [ObservableProperty]
    private string errorMessage = string.Empty;

    [ObservableProperty]
    private string receiptMessage = string.Empty;

    [ObservableProperty]
    private string receiptMethodText = string.Empty;

    [ObservableProperty]
    private long receiptTotalCents;

    public CheckoutViewModel(
        PlatformApiClient api,
        StoreGameViewModel game,
        Func<StoreCheckoutResultResponse, Task> onPurchased)
    {
        _api = api;
        _onPurchased = onPurchased;
        Game = game;
    }

    /// <summary>Raised when the drawer should close.</summary>
    public event Action? CloseRequested;

    /// <summary>Raised when the player wants to see the game in the library after buying.</summary>
    public event Action<string>? OpenLibraryRequested;

    public StoreGameViewModel Game { get; }

    public int TotalCents => Game.EffectivePriceCents;
    public string TotalText => DisplayFormat.Brl(TotalCents);
    public bool IsFree => TotalCents <= 0;

    public bool IsReviewStep => Step == "review";
    public bool IsPaymentStep => Step == "payment";
    public bool IsReceiptStep => Step == "receipt";
    public string HeaderTitle => IsReceiptStep ? "Compra concluída" : "Finalizar compra";

    public bool IsStepOneDone => !IsReviewStep;
    public bool IsStepTwoActive => IsPaymentStep || IsReceiptStep;
    public bool IsStepTwoDone => IsReceiptStep;

    public long? BalanceCents => Wallet?.BalanceCents;
    public string BalanceText => BalanceCents is { } balance ? DisplayFormat.Brl(balance) : "…";
    public string BalanceAfterText => BalanceCents is { } balance ? DisplayFormat.Brl(balance - TotalCents) : "…";
    public long MissingCents => BalanceCents is { } balance ? Math.Max(0, TotalCents - balance) : 0;
    public bool HasMissing => MissingCents > 0;
    public string MissingText => DisplayFormat.Brl(MissingCents);

    public bool ShowTotal => !IsReceiptStep;
    public bool CanPayWithWallet => !IsSubmitting && BalanceCents is not null && MissingCents == 0;
    public string PayWithWalletText => IsSubmitting ? "Processando…" : $"Pagar {TotalText} com saldo";
    public string ReviewPrimaryText => IsFree ? (IsSubmitting ? "Liberando…" : "Resgatar grátis (R$ 0,00)") : "Ir para o pagamento";
    public string ReceiptTotalText => DisplayFormat.Brl(ReceiptTotalCents);
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);


    public async Task LoadAsync()
    {
        try
        {
            Wallet = await _api.GetWalletAsync(CancellationToken.None);
        }
        catch
        {
            // The drawer still works for free games; paid flows show the balance as "…".
        }
    }

    [RelayCommand]
    private async Task ReviewPrimaryAsync()
    {
        if (IsFree)
        {
            await CompleteCheckoutAsync("free", "pedido gratuito");
            return;
        }

        Step = "payment";
    }

    [RelayCommand]
    private void BackToReview() => Step = "review";

    [RelayCommand]
    private Task PayWithWalletAsync() => CompleteCheckoutAsync("wallet", "saldo ON FIRE");

    /// <summary>Re-reads the balance after the player topped up on the web.</summary>
    [RelayCommand]
    private Task RefreshBalanceAsync() => LoadAsync();

    [RelayCommand]
    private void Close() => CloseRequested?.Invoke();

    [RelayCommand]
    private void OpenLibrary() => OpenLibraryRequested?.Invoke(Game.Slug);

    private async Task CompleteCheckoutAsync(string paymentMethod, string shownMethod)
    {
        if (IsSubmitting)
        {
            return;
        }

        IsSubmitting = true;
        ErrorMessage = string.Empty;
        try
        {
            var result = await _api.CheckoutGamesAsync([Game.Slug], paymentMethod, CancellationToken.None);
            ReceiptMessage = result.Message;
            ReceiptTotalCents = result.TotalCents;
            ReceiptMethodText = $"Pago com {shownMethod}.";
            Step = "receipt";
            await _onPurchased(result);
        }
        catch (Exception exception)
        {
            ErrorMessage = string.IsNullOrWhiteSpace(exception.Message)
                ? "Não foi possível concluir o pedido no momento."
                : exception.Message;
        }
        finally
        {
            IsSubmitting = false;
        }
    }

    partial void OnStepChanged(string value)
    {
        OnPropertyChanged(nameof(IsReviewStep));
        OnPropertyChanged(nameof(IsPaymentStep));
        OnPropertyChanged(nameof(IsReceiptStep));
        OnPropertyChanged(nameof(HeaderTitle));
        OnPropertyChanged(nameof(IsStepOneDone));
        OnPropertyChanged(nameof(IsStepTwoActive));
        OnPropertyChanged(nameof(IsStepTwoDone));
        OnPropertyChanged(nameof(ShowTotal));
    }

    partial void OnWalletChanged(WalletSummaryResponse? value)
    {
        OnPropertyChanged(nameof(BalanceCents));
        OnPropertyChanged(nameof(BalanceText));
        OnPropertyChanged(nameof(BalanceAfterText));
        OnPropertyChanged(nameof(MissingCents));
        OnPropertyChanged(nameof(HasMissing));
        OnPropertyChanged(nameof(MissingText));
        OnPropertyChanged(nameof(CanPayWithWallet));
    }

    partial void OnIsSubmittingChanged(bool value)
    {
        OnPropertyChanged(nameof(CanPayWithWallet));
        OnPropertyChanged(nameof(PayWithWalletText));
        OnPropertyChanged(nameof(ReviewPrimaryText));
    }

    partial void OnErrorMessageChanged(string value) => OnPropertyChanged(nameof(HasError));

    partial void OnReceiptTotalCentsChanged(long value) => OnPropertyChanged(nameof(ReceiptTotalText));
}
