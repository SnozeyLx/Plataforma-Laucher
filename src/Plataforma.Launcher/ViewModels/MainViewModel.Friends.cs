using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Plataforma.Launcher.ViewModels;

/// <summary>
/// Friends panel state: the side panel opened from the top bar (list split into online/offline, requests, chat next
/// to the list) and the dialogs stacked over it (add a friend, blocked players, confirm remove/block). The friend
/// actions themselves (search, requests, remove, block, chat) live in <see cref="MainViewModel"/>.
/// </summary>
public partial class MainViewModel
{
    private Func<Task>? _pendingConfirmation;

    /// <summary>Filters the friends list by name.</summary>
    [ObservableProperty]
    private string friendsFilter = string.Empty;

    /// <summary>Dialog over the friends panel: "", "add", "blocked" or "confirm".</summary>
    [ObservableProperty]
    private string friendsDialog = string.Empty;

    [ObservableProperty]
    private string confirmTitle = string.Empty;

    [ObservableProperty]
    private string confirmBody = string.Empty;

    [ObservableProperty]
    private string confirmActionText = string.Empty;

    public ObservableCollection<SocialFriendViewModel> OnlineFriends { get; } = [];

    public ObservableCollection<SocialFriendViewModel> OfflineFriends { get; } = [];

    public bool IsFriendsOpen => IsSocialDrawerVisible && IsAuthenticated;
    public bool IsAddFriendDialog => FriendsDialog == "add";
    public bool IsBlockedDialog => FriendsDialog == "blocked";
    public bool IsConfirmDialog => FriendsDialog == "confirm";
    public bool HasFriendsDialog => FriendsDialog.Length > 0;
    public int OnlineFriendsCount => Friends.Count(friend => friend.IsOnline);
    public int UnreadChatsCount => Friends.Sum(friend => friend.UnreadCount);
    public bool HasUnreadChats => UnreadChatsCount > 0;
    public string OnlineSectionTitle => $"ONLINE · {OnlineFriends.Count}";
    public string OfflineSectionTitle => $"OFFLINE · {OfflineFriends.Count}";
    public bool HasOnlineFriends => OnlineFriends.Count > 0;
    public bool HasOfflineFriends => OfflineFriends.Count > 0;
    public bool HasNoFriends => Friends.Count == 0;
    public bool HasIncomingRequests => IncomingFriendRequests.Count > 0;
    public bool HasOutgoingRequests => OutgoingFriendRequests.Count > 0;
    public bool HasBlockedPlayers => BlockedPlayers.Count > 0;
    public bool HasNoBlockedPlayers => BlockedPlayers.Count == 0;
    public bool HasSocialSearchResults => SocialSearchResults.Count > 0;
    public bool HasSocialFeedback => !string.IsNullOrWhiteSpace(SocialFeedbackMessage);
    public string IncomingRequestsTitle => $"PEDIDOS DE AMIZADE · {IncomingFriendRequests.Count}";
    public string BlockedPlayersLabel => $"Bloqueados ({BlockedPlayers.Count})";
    public string FriendsBadgeText => OnlineFriendsCount > 0 ? $"{OnlineFriendsCount} online" : string.Empty;
    public bool HasFriendsBadge => OnlineFriendsCount > 0;
    public bool HasFriendsAlert => HasUnreadChats || HasIncomingRequests;
    public string FriendsAlertText => (UnreadChatsCount + IncomingFriendRequests.Count).ToString();

    /// <summary>Keeps the online/offline lists and the top bar badges in step with the friends list.</summary>
    private void HookFriendsPanel()
    {
        Friends.CollectionChanged += OnFriendsChanged;
        IncomingFriendRequests.CollectionChanged += (_, _) => RaiseFriendsBadges();
        OutgoingFriendRequests.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasOutgoingRequests));
        BlockedPlayers.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasBlockedPlayers));
            OnPropertyChanged(nameof(HasNoBlockedPlayers));
            OnPropertyChanged(nameof(BlockedPlayersLabel));
        };
        SocialSearchResults.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasSocialSearchResults));
    }

    private void OnFriendsChanged(object? sender, NotifyCollectionChangedEventArgs args)
    {
        foreach (var friend in args.OldItems?.OfType<SocialFriendViewModel>() ?? [])
        {
            friend.PropertyChanged -= OnFriendPropertyChanged;
        }

        foreach (var friend in args.NewItems?.OfType<SocialFriendViewModel>() ?? [])
        {
            friend.PropertyChanged += OnFriendPropertyChanged;
        }

        if (args.Action == NotifyCollectionChangedAction.Reset)
        {
            foreach (var friend in Friends)
            {
                friend.PropertyChanged -= OnFriendPropertyChanged;
                friend.PropertyChanged += OnFriendPropertyChanged;
            }
        }

        RebuildFriendSections();
    }

    private void OnFriendPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(SocialFriendViewModel.IsOnline))
        {
            RebuildFriendSections();
        }
        else if (args.PropertyName is nameof(SocialFriendViewModel.UnreadCount))
        {
            RaiseFriendsBadges();
        }
    }

    private void RebuildFriendSections()
    {
        var filter = FriendsFilter.Trim();
        var visible = Friends
            .Where(friend => filter.Length == 0 || friend.PlayerName.Contains(filter, StringComparison.CurrentCultureIgnoreCase))
            .OrderByDescending(friend => friend.UnreadCount > 0)
            .ThenBy(friend => friend.PlayerName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        OnlineFriends.Clear();
        OfflineFriends.Clear();
        foreach (var friend in visible)
        {
            (friend.IsOnline ? OnlineFriends : OfflineFriends).Add(friend);
        }

        OnPropertyChanged(nameof(OnlineSectionTitle));
        OnPropertyChanged(nameof(OfflineSectionTitle));
        OnPropertyChanged(nameof(HasOnlineFriends));
        OnPropertyChanged(nameof(HasOfflineFriends));
        OnPropertyChanged(nameof(HasNoFriends));
        RaiseFriendsBadges();
    }

    private void RaiseFriendsBadges()
    {
        OnPropertyChanged(nameof(OnlineFriendsCount));
        OnPropertyChanged(nameof(UnreadChatsCount));
        OnPropertyChanged(nameof(HasUnreadChats));
        OnPropertyChanged(nameof(FriendsBadgeText));
        OnPropertyChanged(nameof(HasFriendsBadge));
        OnPropertyChanged(nameof(HasFriendsAlert));
        OnPropertyChanged(nameof(FriendsAlertText));
        OnPropertyChanged(nameof(HasIncomingRequests));
        OnPropertyChanged(nameof(IncomingRequestsTitle));
    }

    [RelayCommand]
    private void OpenFriends() => IsSocialDrawerVisible = true;

    [RelayCommand]
    private Task RefreshSocialAsync() => LoadSocialStateAsync(CancellationToken.None);

    /// <summary>Opens the friends panel straight into a conversation.</summary>
    [RelayCommand]
    private async Task OpenChatWithAsync(SocialFriendViewModel? friend)
    {
        IsSocialDrawerVisible = true;
        await SelectChatFriendAsync(friend);
    }

    [RelayCommand]
    private void CloseFriends()
    {
        IsSocialDrawerVisible = false;
        FriendsDialog = string.Empty;
    }

    [RelayCommand]
    private void CloseChat()
    {
        SelectedChatFriend = null;
        ChatMessages.Clear();
        OnPropertyChanged(nameof(HasSelectedChatFriend));
    }

    [RelayCommand]
    private void OpenAddFriend()
    {
        SocialFeedbackMessage = string.Empty;
        SocialSearchResults.Clear();
        FriendsDialog = "add";
    }

    [RelayCommand]
    private void OpenBlockedPlayers()
    {
        SocialFeedbackMessage = string.Empty;
        FriendsDialog = "blocked";
    }

    [RelayCommand]
    private void CloseFriendsDialog()
    {
        FriendsDialog = string.Empty;
        _pendingConfirmation = null;
    }

    [RelayCommand]
    private void AskRemoveFriend(SocialFriendViewModel? friend)
    {
        if (friend is not null)
        {
            AskConfirmation(
                $"Remover {friend.PlayerName}?",
                "Vocês deixam de ser amigos e a conversa some da sua lista. Dá para mandar um novo pedido depois.",
                "Remover amizade",
                () => RemoveFriendAsync(friend));
        }
    }

    [RelayCommand]
    private void AskBlockFriend(SocialFriendViewModel? friend)
    {
        if (friend is not null)
        {
            AskConfirmation(
                $"Bloquear {friend.PlayerName}?",
                "A amizade é desfeita e essa pessoa não consegue mais te mandar pedidos nem mensagens. Você pode desbloquear em Bloqueados.",
                "Bloquear",
                () => BlockFriendAsync(friend));
        }
    }

    [RelayCommand]
    private async Task ConfirmFriendsActionAsync()
    {
        var action = _pendingConfirmation;
        CloseFriendsDialog();
        if (action is not null)
        {
            await action();
        }
    }

    private void AskConfirmation(string title, string body, string actionText, Func<Task> action)
    {
        ConfirmTitle = title;
        ConfirmBody = body;
        ConfirmActionText = actionText;
        _pendingConfirmation = action;
        FriendsDialog = "confirm";
    }

    partial void OnFriendsFilterChanged(string value) => RebuildFriendSections();

    partial void OnFriendsDialogChanged(string value)
    {
        OnPropertyChanged(nameof(IsAddFriendDialog));
        OnPropertyChanged(nameof(IsBlockedDialog));
        OnPropertyChanged(nameof(IsConfirmDialog));
        OnPropertyChanged(nameof(HasFriendsDialog));
    }

    partial void OnIsSocialDrawerVisibleChanged(bool value)
    {
        OnPropertyChanged(nameof(IsFriendsOpen));
        if (value && IsAuthenticated)
        {
            _ = LoadSocialStateAsync(CancellationToken.None);
        }
    }

    partial void OnSocialFeedbackMessageChanged(string value) => OnPropertyChanged(nameof(HasSocialFeedback));
}
