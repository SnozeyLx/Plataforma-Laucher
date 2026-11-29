using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Plataforma.Launcher.ViewModels;

namespace Plataforma.Launcher.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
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
