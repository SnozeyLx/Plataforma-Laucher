using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Plataforma.Launcher.Models;
using Plataforma.Launcher.Services;

namespace Plataforma.Launcher.ViewModels;

/// <summary>
/// One Pix top-up: creates the charge, shows QR/copy-paste code with a countdown and polls until
/// the bank confirms it. Used by the checkout drawer and by the wallet page.
/// </summary>
public sealed partial class PixDepositViewModel : ObservableObject, IDisposable
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(4);

    private readonly PlatformApiClient _api;
    private readonly DispatcherTimer _clock;
    private DateTimeOffset _nextPollAt;
    private bool _polling;

    [ObservableProperty]
    private Guid depositId;

    [ObservableProperty]
    private string status = string.Empty;

    [ObservableProperty]
    private int amountCents;

    [ObservableProperty]
    private string brCode = string.Empty;

    [ObservableProperty]
    private string? qrCodeImageUrl;

    [ObservableProperty]
    private DateTimeOffset? expiresAtUtc;

    [ObservableProperty]
    private string countdownText = string.Empty;

    [ObservableProperty]
    private string copyButtonText = "Copiar";

    [ObservableProperty]
    private bool isCreating;

    [ObservableProperty]
    private string errorMessage = string.Empty;

    public PixDepositViewModel(PlatformApiClient api)
    {
        _api = api;
        _clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clock.Tick += async (_, _) => await TickAsync();
    }

    /// <summary>Raised once when the bank confirms the payment and the balance is credited.</summary>
    public event Func<WalletDepositResponse, Task>? Completed;

    public bool HasDeposit => DepositId != Guid.Empty;
    public bool IsPending => Status == "Pending";
    public bool IsCompleted => Status == "Completed";
    public bool IsClosedUnpaid => HasDeposit && !IsPending && !IsCompleted;
    public bool HasQrCode => IsPending && !string.IsNullOrWhiteSpace(QrCodeImageUrl);
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public string AmountText => DisplayFormat.Brl(AmountCents);

    public string ClosedText => Status == "Expired"
        ? "O Pix expirou antes do pagamento."
        : "O Pix não foi concluído.";

    public async Task<bool> CreateAsync(int amountCents)
    {
        if (IsCreating || amountCents <= 0)
        {
            return false;
        }

        IsCreating = true;
        ErrorMessage = string.Empty;
        try
        {
            Apply(await _api.CreateDepositAsync(amountCents, CancellationToken.None));
            _nextPollAt = DateTimeOffset.UtcNow + PollInterval;
            _clock.Start();
            UpdateCountdown();
            return true;
        }
        catch (Exception exception)
        {
            ErrorMessage = string.IsNullOrWhiteSpace(exception.Message) ? "Não foi possível gerar o Pix." : exception.Message;
            return false;
        }
        finally
        {
            IsCreating = false;
        }
    }

    public void MarkCopied()
    {
        CopyButtonText = "Copiado ✓";
        DispatcherTimer.RunOnce(() => CopyButtonText = "Copiar", TimeSpan.FromSeconds(2.5));
    }

    [RelayCommand]
    private void Reset()
    {
        _clock.Stop();
        DepositId = Guid.Empty;
        Status = string.Empty;
        AmountCents = 0;
        BrCode = string.Empty;
        QrCodeImageUrl = null;
        ExpiresAtUtc = null;
        CountdownText = string.Empty;
        ErrorMessage = string.Empty;
    }

    public void Dispose() => _clock.Stop();

    private async Task TickAsync()
    {
        UpdateCountdown();
        if (!IsPending || _polling || DateTimeOffset.UtcNow < _nextPollAt)
        {
            return;
        }

        _polling = true;
        try
        {
            var current = await _api.GetDepositAsync(DepositId, CancellationToken.None);
            if (current.Status == "Pending")
            {
                return;
            }

            _clock.Stop();
            Apply(current);
            if (current.Status == "Completed" && Completed is not null)
            {
                await Completed.Invoke(current);
            }
        }
        catch
        {
            // Temporary failure: keep polling; the credit happens on the server anyway.
        }
        finally
        {
            _polling = false;
            _nextPollAt = DateTimeOffset.UtcNow + PollInterval;
        }
    }

    private void UpdateCountdown()
    {
        CountdownText = IsPending && ExpiresAtUtc is { } expires
            ? $"Expira em {DisplayFormat.Countdown(expires - DateTimeOffset.UtcNow)}"
            : string.Empty;
    }

    private void Apply(WalletDepositResponse deposit)
    {
        DepositId = deposit.DepositId;
        AmountCents = deposit.AmountCents;
        ExpiresAtUtc = deposit.ExpiresAtUtc;
        if (deposit.Pix is not null)
        {
            BrCode = deposit.Pix.BrCode;
            QrCodeImageUrl = deposit.Pix.QrCodeImageUrl;
        }

        Status = deposit.Status;
    }

    partial void OnDepositIdChanged(Guid value)
    {
        OnPropertyChanged(nameof(HasDeposit));
        OnPropertyChanged(nameof(IsClosedUnpaid));
    }

    partial void OnStatusChanged(string value)
    {
        OnPropertyChanged(nameof(IsPending));
        OnPropertyChanged(nameof(IsCompleted));
        OnPropertyChanged(nameof(IsClosedUnpaid));
        OnPropertyChanged(nameof(HasQrCode));
        OnPropertyChanged(nameof(ClosedText));
    }

    partial void OnQrCodeImageUrlChanged(string? value) => OnPropertyChanged(nameof(HasQrCode));

    partial void OnAmountCentsChanged(int value) => OnPropertyChanged(nameof(AmountText));

    partial void OnErrorMessageChanged(string value) => OnPropertyChanged(nameof(HasError));
}
