using Avalonia.Controls;
using Plataforma.Launcher.ViewModels;

namespace Plataforma.Launcher.Views;

public partial class MarketView : UserControl
{
    /// <summary>Horizontal padding of the scroll area plus room for its scrollbar.</summary>
    private const double ChromeWidth = 48 + 12;

    public MarketView()
    {
        InitializeComponent();
        // Cards per row follow the available width, so the grid always fills the space.
        SizeChanged += (_, args) => (DataContext as MarketViewModel)?.UpdateWidth(args.NewSize.Width - ChromeWidth);
        DataContextChanged += (_, _) => (DataContext as MarketViewModel)?.UpdateWidth(Bounds.Width - ChromeWidth);
    }
}
