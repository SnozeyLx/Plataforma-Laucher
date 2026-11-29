using System.Collections.Concurrent;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Plataforma.Launcher.Services;

public sealed record LauncherAvatarEntry(int Id, string Name, string AccentHex);

public static class LauncherAvatarCatalog
{
    private static readonly ConcurrentDictionary<int, Bitmap?> BitmapCache = new();

    public static IReadOnlyList<LauncherAvatarEntry> Entries { get; } =
    [
        new(1, "Bloo Cobalt", "#38BDF8"),
        new(2, "Mac Ignition", "#F97316"),
        new(3, "Eduardo Violet", "#A855F7"),
        new(4, "Wilt Crimson", "#EF4444"),
        new(5, "Coco Aero", "#FBBF24"),
        new(6, "Frankie Foster", "#10B981"),
        new(7, "Madame Foster", "#84CC16"),
        new(8, "Sr. Herriman", "#6366F1"),
        new(9, "Queijo Solar", "#FACC15"),
        new(10, "Duquesa Prism", "#EC4899"),
        new(11, "Jackie Zen", "#22C55E"),
        new(12, "Goo Starry", "#0EA5E9"),
        new(13, "Berry Blush", "#F472B6"),
        new(14, "Bendy Ember", "#FB923C"),
        new(15, "Terrence Edge", "#DC2626"),
        new(16, "World Cosmic", "#14B8A6"),
    ];

    public static int NormalizeId(int iconId) => iconId is >= 1 and <= 16 ? iconId : 1;

    public static LauncherAvatarEntry GetEntry(int iconId) => Entries[NormalizeId(iconId) - 1];

    public static string GetAccentHex(int iconId) => GetEntry(iconId).AccentHex;

    public static Bitmap? GetBitmap(int iconId)
    {
        var safeId = NormalizeId(iconId);
        return BitmapCache.GetOrAdd(safeId, static id =>
        {
            try
            {
                var uri = new Uri($"avares://Plataforma.Launcher/Assets/avatars/avatar-{id}.png");
                using var stream = AssetLoader.Open(uri);
                return new Bitmap(stream);
            }
            catch
            {
                return null;
            }
        });
    }
}

public partial class LauncherAvatarOptionViewModel : ObservableObject
{
    public int Id { get; }
    public string CommandParameter => Id.ToString();
    public string Name { get; }
    public string AccentHex { get; }
    public Bitmap? Bitmap { get; }

    [ObservableProperty]
    private bool isSelected;

    public string BorderBrushHex => IsSelected ? "#F97316" : "#334155";
    public string BackgroundHex => IsSelected ? "#2B1810" : "#162033";

    public LauncherAvatarOptionViewModel(LauncherAvatarEntry entry, bool selected)
    {
        Id = entry.Id;
        Name = entry.Name;
        AccentHex = entry.AccentHex;
        Bitmap = LauncherAvatarCatalog.GetBitmap(entry.Id);
        isSelected = selected;
    }

    partial void OnIsSelectedChanged(bool value)
    {
        OnPropertyChanged(nameof(BorderBrushHex));
        OnPropertyChanged(nameof(BackgroundHex));
    }
}
