using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Plataforma.Launcher.Models;
using Plataforma.Launcher.Services;

namespace Plataforma.Launcher.ViewModels;

/// <summary>
/// ON FIRE balance and statement (the same wallet the web portal uses). Top-ups and withdrawals happen on the web:
/// the launcher only shows the balance and spends it.
/// </summary>
public sealed partial class WalletViewModel(PlatformApiClient api) : ObservableObject
{
    [ObservableProperty]
    private WalletSummaryResponse? summary;

    [ObservableProperty]
    private bool isLoading;

    private DateTime _lastRefreshUtc = DateTime.MinValue;

    public ObservableCollection<WalletTransactionItemViewModel> Transactions { get; } = [];

    public string BalanceText => Summary is null ? "R$ —" : DisplayFormat.Brl(Summary.BalanceCents);
    public string InventoryValueText => Summary is null ? "—" : DisplayFormat.Brl(Summary.InventoryValueCents);
    public string InventoryCountText => Summary is null
        ? string.Empty
        : Summary.InventoryItemCount == 1 ? "1 item · pela cotação" : $"{Summary.InventoryItemCount} itens · pela cotação";
    public string PendingWithdrawalText => Summary is null ? "—" : DisplayFormat.Brl(Summary.PendingWithdrawalCents);
    public bool HasPendingWithdrawal => Summary is { PendingWithdrawalCents: > 0 };
    public bool HasNoTransactions => !IsLoading && Transactions.Count == 0;

    [RelayCommand]
    public async Task RefreshAsync()
    {
        IsLoading = true;
        _lastRefreshUtc = DateTime.UtcNow;
        try
        {
            var summaryTask = api.GetWalletAsync(CancellationToken.None);
            var transactionsTask = api.GetWalletTransactionsAsync(30, CancellationToken.None);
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
            OnPropertyChanged(nameof(HasNoTransactions));
        }
    }

    /// <summary>Refreshes when the player comes back to the launcher (e.g. after topping up on the web), at most every 10 s.</summary>
    public Task RefreshIfStaleAsync() =>
        DateTime.UtcNow - _lastRefreshUtc < TimeSpan.FromSeconds(10) ? Task.CompletedTask : RefreshAsync();

    public void Clear()
    {
        Summary = null;
        Transactions.Clear();
    }

    partial void OnSummaryChanged(WalletSummaryResponse? value)
    {
        OnPropertyChanged(nameof(BalanceText));
        OnPropertyChanged(nameof(InventoryValueText));
        OnPropertyChanged(nameof(InventoryCountText));
        OnPropertyChanged(nameof(PendingWithdrawalText));
        OnPropertyChanged(nameof(HasPendingWithdrawal));
    }

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(HasNoTransactions));
}

/// <summary>One statement line.</summary>
public sealed class WalletTransactionItemViewModel(WalletTransactionResponse item)
{
    public string Description { get; } = item.Description;

    public string DateText { get; } = item.CreatedAtUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm");

    public string TypeLabel { get; } = item.Type switch
    {
        "Deposit" => "Recarga",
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
