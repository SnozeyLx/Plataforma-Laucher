using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Plataforma.Launcher.ViewModels;

namespace Plataforma.Launcher.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Activated += (_, _) => (DataContext as MainViewModel)?.OnWindowActivated();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && DataContext is MainViewModel vm && vm.DismissLightOverlay())
            {
                e.Handled = true;
            }
        };
    }

    /// <summary>Panels the player opens just to look at close when clicking outside them.</summary>
    private void OnNotificationsBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is MainViewModel { IsNotificationsDrawerOpen: true } vm)
        {
            e.Handled = true;
            vm.IsNotificationsDrawerOpen = false;
        }
    }

    private void OnPlayerSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is MainViewModel vm)
        {
            e.Handled = true;
            _ = vm.SearchPlayersCommand.ExecuteAsync(null);
        }
    }

    private void OnChatInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && DataContext is MainViewModel vm)
        {
            e.Handled = true;
            _ = vm.SendChatMessageCommand.ExecuteAsync(null);
        }
    }

    private async void OnBrowseLocalExecutableClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        var topLevel = GetTopLevel(this);
        if (topLevel is null)
        {
            return;
        }

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Selecionar executável do jogo (.exe)",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Executáveis Windows")
                {
                    Patterns = ["*.exe"]
                }
            ]
        });

        var selected = files.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(selected))
        {
            viewModel.AttachManualExecutable(selected);
        }
    }

    private async void OnBrowseInstallDirectoryClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        var topLevel = GetTopLevel(this);
        if (topLevel is null)
        {
            return;
        }

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Selecionar pasta padrão de instalação ON FIRE",
            AllowMultiple = false
        });

        var selectedFolder = folders.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(selectedFolder))
        {
            viewModel.SetInstallRootPath(selectedFolder);
        }
    }
}
