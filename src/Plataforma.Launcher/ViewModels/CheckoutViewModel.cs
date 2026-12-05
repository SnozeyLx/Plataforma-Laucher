using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Plataforma.Launcher.Models;
using Plataforma.Launcher.Services;

namespace Plataforma.Launcher.ViewModels;

/// <summary>
/// Checkout drawer for one game: review, payment (ON FIRE balance or a Pix top-up that completes the
/// purchase automatically once confirmed) and receipt. Mirrors the web portal's checkout drawer.
/// </summary>
public sealed partial class CheckoutViewModel : ObservableObject, IDisposable
{
    private readonly PlatformApiClient _api;
    private readonly Func<StoreCheckoutResultResponse, Task> _onPurchased;

    [ObservableProperty]
    private string step = "review";

    [ObservableProperty]
    private string method = "wallet";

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

    private bool _methodChosenByUser;

    public CheckoutViewModel(
        PlatformApiClient api,
        StoreGameViewModel game,
        Func<StoreCheckoutResultResponse, Task> onPurchased)
    {
        _api = api;
        _onPurchased = onPurchased;
        Game = game;
        Pix = new PixDepositViewModel(api);
        Pix.Completed += OnPixCompletedAsync;
        Pix.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(PixDepositViewModel.HasDeposit) or nameof(PixDepositViewModel.IsPending))
            {
                RaiseFooterState();
            }
        };
    }

    /// <summary>Raised when the drawer should close.</summary>
    public event Action? CloseRequested;

    /// <summary>Raised when the player wants to see the game in the library after buying.</summary>
    public event Action<string>? OpenLibraryRequested;

    public StoreGameViewModel Game { get; }

    public PixDepositViewModel Pix { get; }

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

    public bool IsWalletMethod => Method == "wallet";
    public bool IsPixMethod => Method == "pix";
    public bool PixAvailable => Wallet?.Limits.PixAvailable ?? false;

    public long? BalanceCents => Wallet?.BalanceCents;
    public string BalanceText => BalanceCents is { } balance ? DisplayFormat.Brl(balance) : "…";
    public string BalanceAfterText => BalanceCents is { } balance ? DisplayFormat.Brl(balance - TotalCents) : "…";
    public long MissingCents => BalanceCents is { } balance ? Math.Max(0, TotalCents - balance) : 0;
    public bool HasMissing => MissingCents > 0;
    public string MissingText => DisplayFormat.Brl(MissingCents);

    /// <summary>What is missing, raised to the minimum top-up and capped at the maximum.</summary>
    public int PixAmountCents => Wallet is null
        ? 0
        : (int)Math.Min(Wallet.Limits.MaxDepositCents, Math.Max(MissingCents, Wallet.Limits.MinDepositCents));
    public string PixAmountText => DisplayFormat.Brl(PixAmountCents);
    public bool PixLeavesChange => Wallet is not null && PixAmountCents > MissingCents;
    public string PixMinimumText => Wallet is null ? string.Empty : DisplayFormat.Brl(Wallet.Limits.MinDepositCents);

    public bool ShowMethodPicker => IsPaymentStep && !Pix.HasDeposit;
    public bool ShowWalletPanel => ShowMethodPicker && IsWalletMethod;
    public bool ShowPixIntro => ShowMethodPicker && IsPixMethod;
    public bool ShowPixPanel => IsPaymentStep && Pix.HasDeposit;
    public bool ShowTotal => !IsReceiptStep;
    public bool CanPayWithWallet => !IsSubmitting && BalanceCents is not null && MissingCents == 0;
    public string PayWithWalletText => IsSubmitting ? "Processando…" : $"Pagar {TotalText} com saldo";
    public string CreatePixText => Pix.IsCreating ? "Gerando Pix…" : $"Gerar Pix de {PixAmountText}";
    public string ReviewPrimaryText => IsFree ? (IsSubmitting ? "Liberando…" : "Resgatar grátis (R$ 0,00)") : "Ir para o pagamento";
    public string ReceiptTotalText => DisplayFormat.Brl(ReceiptTotalCents);
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public bool IsWaitingPix => IsPaymentStep && Pix.IsPending;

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
    private void BackToReview()
    {
        if (!Pix.HasDeposit)
        {
            Step = "review";
        }
    }

    [RelayCommand]
    private void SelectMethod(string? value)
    {
        if (value == "pix" && !PixAvailable)
        {
            return;
        }

        _methodChosenByUser = true;
        Method = value == "pix" ? "pix" : "wallet";
    }

    [RelayCommand]
    private Task PayWithWalletAsync() => CompleteCheckoutAsync("wallet", "saldo ON FIRE");

    [RelayCommand]
    private async Task CreatePixAsync()
    {
        ErrorMessage = string.Empty;
        OnPropertyChanged(nameof(CreatePixText));
        await Pix.CreateAsync(PixAmountCents);
        OnPropertyChanged(nameof(CreatePixText));
        if (Pix.HasError)
        {
            ErrorMessage = Pix.ErrorMessage;
        }
    }

    [RelayCommand]
    private void Close() => CloseRequested?.Invoke();

    [RelayCommand]
    private void OpenLibrary() => OpenLibraryRequested?.Invoke(Game.Slug);

    public void Dispose() => Pix.Dispose();

    private async Task OnPixCompletedAsync(WalletDepositResponse deposit)
    {
        await LoadAsync();
        await CompleteCheckoutAsync("wallet", "Pix");
    }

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

    private void RaiseFooterState()
    {
        OnPropertyChanged(nameof(ShowMethodPicker));
        OnPropertyChanged(nameof(ShowWalletPanel));
        OnPropertyChanged(nameof(ShowPixIntro));
        OnPropertyChanged(nameof(ShowPixPanel));
        OnPropertyChanged(nameof(IsWaitingPix));
        OnPropertyChanged(nameof(CreatePixText));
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
        RaiseFooterState();
    }

    partial void OnMethodChanged(string value)
    {
        OnPropertyChanged(nameof(IsWalletMethod));
        OnPropertyChanged(nameof(IsPixMethod));
        RaiseFooterState();
    }

    partial void OnWalletChanged(WalletSummaryResponse? value)
    {
        // Pix is the default when the balance does not cover the order.
        if (!_methodChosenByUser)
        {
            Method = MissingCents > 0 && PixAvailable ? "pix" : "wallet";
        }

        OnPropertyChanged(nameof(PixAvailable));
        OnPropertyChanged(nameof(BalanceCents));
        OnPropertyChanged(nameof(BalanceText));
        OnPropertyChanged(nameof(BalanceAfterText));
        OnPropertyChanged(nameof(MissingCents));
        OnPropertyChanged(nameof(HasMissing));
        OnPropertyChanged(nameof(MissingText));
        OnPropertyChanged(nameof(PixAmountCents));
        OnPropertyChanged(nameof(PixAmountText));
        OnPropertyChanged(nameof(PixLeavesChange));
        OnPropertyChanged(nameof(PixMinimumText));
        OnPropertyChanged(nameof(CanPayWithWallet));
        OnPropertyChanged(nameof(CreatePixText));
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
