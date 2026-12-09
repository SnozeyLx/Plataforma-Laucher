using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Plataforma.Launcher.ViewModels;

namespace Plataforma.Launcher.Views;

public partial class FriendsPanel : UserControl
{
    private MainViewModel? _viewModel;

    public FriendsPanel()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_viewModel is not null)
            {
                _viewModel.ChatMessages.CollectionChanged -= OnChatMessagesChanged;
            }

            _viewModel = DataContext as MainViewModel;
            if (_viewModel is not null)
            {
                _viewModel.ChatMessages.CollectionChanged += OnChatMessagesChanged;
            }
        };
    }

    /// <summary>New messages keep the conversation scrolled to the latest one.</summary>
    private void OnChatMessagesChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        Dispatcher.UIThread.Post(() => ChatScroller.ScrollToEnd(), DispatcherPriority.Background);

    private void OnDialogBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
        _viewModel?.CloseFriendsDialogCommand.Execute(null);
    }

    private void OnPlayerSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _viewModel is not null)
        {
            e.Handled = true;
            _ = _viewModel.SearchPlayersCommand.ExecuteAsync(null);
        }
    }

    private void OnChatInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && _viewModel is not null)
        {
            e.Handled = true;
            _ = _viewModel.SendChatMessageCommand.ExecuteAsync(null);
        }
    }
}
