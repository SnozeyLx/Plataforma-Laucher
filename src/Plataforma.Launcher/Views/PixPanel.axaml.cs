using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Plataforma.Launcher.ViewModels;

namespace Plataforma.Launcher.Views;

public partial class PixPanel : UserControl
{
    public PixPanel()
    {
        InitializeComponent();
    }

    private async void OnCopyClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not PixDepositViewModel pix || string.IsNullOrWhiteSpace(pix.BrCode))
        {
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            return;
        }

        try
        {
            await clipboard.SetTextAsync(pix.BrCode);
            pix.MarkCopied();
        }
        catch
        {
            pix.ErrorMessage = "Não foi possível copiar automaticamente. Selecione o código e copie manualmente.";
        }
    }
}
