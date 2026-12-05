using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Plataforma.Launcher.Models;
using Plataforma.Launcher.Services;

namespace Plataforma.Launcher.ViewModels;

/// <summary>ON FIRE balance, statement and Pix top-ups (the same wallet the web portal uses).</summary>
public sealed partial class WalletViewModel : ObservableObject, IDisposable
{
    private readonly PlatformApiClient _api;
    private readonly Action<string, string, string> _pushToast;

    [ObservableProperty]
    private WalletSummaryResponse? summary;

    [ObservableProperty]
    private bool isLoading;

    [ObservableProperty]
    private string depositAmountText = "50,00";

    [ObservableProperty]
    private string errorMessage = string.Empty;

    public WalletViewModel(PlatformApiClient api, Action<string, string, string> pushToast)
    {
        _api = api;
        _pushToast = pushToast;
        Pix = new PixDepositViewModel(api);
        Pix.Completed += async deposit =>
        {
            _pushToast("Pix aprovado!", $"{DisplayFormat.Brl(deposit.AmountCents)} entraram no seu saldo.", "success");
            await RefreshAsync();
        };
        Pix.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(PixDepositViewModel.HasDeposit))
            {
                OnPropertyChanged(nameof(ShowDepositForm));
            }
        };
    }

    public PixDepositViewModel Pix { get; }

    public ObservableCollection<WalletTransactionItemViewModel> Transactions { get; } = [];

    public IReadOnlyList<int> QuickAmounts { get; } = [20, 50, 100, 200];

    public string BalanceText => Summary is null ? "R$ —" : DisplayFormat.Brl(Summary.BalanceCents);
    public string InventoryText => Summary is null
        ? "—"
        : $"{DisplayFormat.Brl(Summary.InventoryValueCents)} em {Summary.InventoryItemCount} itens";
    public string PendingWithdrawalText => Summary is null ? "—" : DisplayFormat.Brl(Summary.PendingWithdrawalCents);
    public bool PixAvailable => Summary?.Limits.PixAvailable ?? false;
    public bool PixUnavailable => Summary is not null && !Summary.Limits.PixAvailable;
    public string LimitsText => Summary is null
        ? string.Empty
        : $"Recarga de {DisplayFormat.Brl(Summary.Limits.MinDepositCents)} a {DisplayFormat.Brl(Summary.Limits.MaxDepositCents)} por Pix.";
    public bool HasTransactions => Transactions.Count > 0;
    public bool HasNoTransactions => !IsLoading && Transactions.Count == 0;
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public bool ShowDepositForm => !Pix.HasDeposit;

    [RelayCommand]
    public async Task RefreshAsync()
    {
        IsLoading = true;
        try
        {
            var summaryTask = _api.GetWalletAsync(CancellationToken.None);
            var transactionsTask = _api.GetWalletTransactionsAsync(30, CancellationToken.None);
            Summary = await summaryTask;
            var transactions = await transactionsTask;
            Transactions.Clear();
            foreach (var item in transactions)
            {
                Transactions.Add(new WalletTransactionItemViewModel(item));
            }
        }
        catch
        {
            // Keep the last known values; the top bar shows "R$ —" until the API answers.
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(HasTransactions));
            OnPropertyChanged(nameof(HasNoTransactions));
        }
    }

    [RelayCommand]
    private void SetQuickAmount(int reais) => DepositAmountText = $"{reais},00";

    [RelayCommand]
    private async Task CreateDepositAsync()
    {
        ErrorMessage = string.Empty;
        var cents = DisplayFormat.ParseBrlToCents(DepositAmountText);
        if (cents is null)
        {
            ErrorMessage = "Digite um valor válido, por exemplo 50,00.";
            return;
        }

        if (Summary is { } current
            && (cents < current.Limits.MinDepositCents || cents > current.Limits.MaxDepositCents))
        {
            ErrorMessage = LimitsText;
            return;
        }

        if (!await Pix.CreateAsync(cents.Value))
        {
            ErrorMessage = Pix.ErrorMessage;
        }

        OnPropertyChanged(nameof(ShowDepositForm));
    }

    [RelayCommand]
    private void NewDeposit()
    {
        Pix.ResetCommand.Execute(null);
        OnPropertyChanged(nameof(ShowDepositForm));
    }

    public void Clear()
    {
        Pix.ResetCommand.Execute(null);
        Summary = null;
        Transactions.Clear();
        OnPropertyChanged(nameof(ShowDepositForm));
    }

    public void Dispose() => Pix.Dispose();

    partial void OnSummaryChanged(WalletSummaryResponse? value)
    {
        OnPropertyChanged(nameof(BalanceText));
        OnPropertyChanged(nameof(InventoryText));
        OnPropertyChanged(nameof(PendingWithdrawalText));
        OnPropertyChanged(nameof(PixAvailable));
        OnPropertyChanged(nameof(PixUnavailable));
        OnPropertyChanged(nameof(LimitsText));
    }

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(HasNoTransactions));

    partial void OnErrorMessageChanged(string value) => OnPropertyChanged(nameof(HasError));
}

/// <summary>One statement line.</summary>
public sealed class WalletTransactionItemViewModel(WalletTransactionResponse item)
{
    public string Description { get; } = item.Description;

    public string DateText { get; } = item.CreatedAtUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm");

    public string TypeLabel { get; } = item.Type switch
    {
        "Deposit" => "Recarga Pix",
        "Withdrawal" => "Saque",
        "WithdrawalReversal" => "Saque estornado",
        "GamePurchase" => "Compra de jogo",
        "ItemPurchase" => "Compra de item",
        "MarketPurchase" => "Compra no mercado",
        "MarketSale" => "Venda no mercado",
        "DepositRefund" => "Recarga estornada",
        _ => "Ajuste"
    };

    public string AmountText { get; } = (item.AmountCents >= 0 ? "+" : "−") + DisplayFormat.Brl(Math.Abs(item.AmountCents));

    public string AmountColor { get; } = item.AmountCents >= 0 ? "#34D399" : "#F8FAFC";

    public string BalanceAfterText { get; } = $"Saldo {DisplayFormat.Brl(item.BalanceAfterCents)}";
}
