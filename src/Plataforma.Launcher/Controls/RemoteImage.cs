using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Plataforma.Launcher.Services;

namespace Plataforma.Launcher.Controls;

/// <summary>
/// An Image whose source is a URL or site-relative path from the API. While loading, or when the
/// download fails, it stays empty so whatever is drawn behind it (initial, gradient) shows through.
/// </summary>
public class RemoteImage : Image
{
    public static readonly StyledProperty<string?> UrlProperty =
        AvaloniaProperty.Register<RemoteImage, string?>(nameof(Url));

    private int _requestVersion;

    static RemoteImage()
    {
        // Store art fills its frame and is cropped, like a cover; pass Stretch="Uniform" to letterbox (QR codes).
        StretchProperty.OverrideDefaultValue<RemoteImage>(Stretch.UniformToFill);
    }

    protected override Type StyleKeyOverride => typeof(Image);

    public string? Url
    {
        get => GetValue(UrlProperty);
        set => SetValue(UrlProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == UrlProperty)
        {
            _ = LoadAsync(change.GetNewValue<string?>());
        }
    }

    private async Task LoadAsync(string? url)
    {
        var version = ++_requestVersion;
        Source = null;
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        var image = await RemoteImageLoader.LoadAsync(url);
        if (version != _requestVersion)
        {
            return;
        }

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (version == _requestVersion)
            {
                Source = image;
            }
        });
    }
}
