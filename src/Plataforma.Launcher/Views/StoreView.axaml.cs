using Avalonia.Controls;
using Avalonia.Input;
using Plataforma.Launcher.ViewModels;

namespace Plataforma.Launcher.Views;

public partial class StoreView : UserControl
{
    public StoreView()
    {
        InitializeComponent();
    }

    private void OnStoreSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is MainViewModel vm)
        {
            e.Handled = true;
            _ = vm.LoadStoreGamesCommand.ExecuteAsync(null);
        }
    }
}
