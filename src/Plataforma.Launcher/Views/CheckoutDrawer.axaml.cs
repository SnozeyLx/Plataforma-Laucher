using Avalonia.Controls;
using Avalonia.Input;
using Plataforma.Launcher.ViewModels;

namespace Plataforma.Launcher.Views;

public partial class CheckoutDrawer : UserControl
{
    public CheckoutDrawer()
    {
        InitializeComponent();
    }

    /// <summary>Clicking outside the drawer closes it, except while the purchase is being submitted.</summary>
    private void OnBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is CheckoutViewModel checkout && !checkout.IsSubmitting)
        {
            checkout.CloseCommand.Execute(null);
        }
    }
}
