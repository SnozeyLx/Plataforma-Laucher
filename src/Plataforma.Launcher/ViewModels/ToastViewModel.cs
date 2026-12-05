using CommunityToolkit.Mvvm.ComponentModel;

namespace Plataforma.Launcher.ViewModels;

/// <summary>A short message in the top-right corner that disappears by itself.</summary>
public sealed partial class ToastViewModel : ObservableObject
{
    public ToastViewModel(string title, string body, string tone)
    {
        Title = title;
        Body = body;
        Tone = tone;
    }

    public string Title { get; }

    public string Body { get; }

    /// <summary>success, error or info.</summary>
    public string Tone { get; }

    public bool HasTitle => !string.IsNullOrWhiteSpace(Title);

    public bool HasBody => !string.IsNullOrWhiteSpace(Body);

    public string Icon => Tone switch
    {
        "success" => "✓",
        "error" => "!",
        _ => "i"
    };

    public string AccentHex => Tone switch
    {
        "success" => "#34D399",
        "error" => "#F87171",
        _ => "#38BDF8"
    };

    public string BackgroundHex => Tone switch
    {
        "success" => "#0F2A22",
        "error" => "#2A1215",
        _ => "#102438"
    };
}
