using System.Collections.Concurrent;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Svg.Skia;
using SkiaSharp;

namespace Plataforma.Launcher.Services;

/// <summary>
/// Downloads store art (PNG/JPG/WebP or SVG) once per URL and keeps it in memory for the session.
/// Failures resolve to null so the caller shows its placeholder.
/// </summary>
public static class RemoteImageLoader
{
    private const long MaxImageBytes = 8 * 1024 * 1024;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private static readonly ConcurrentDictionary<string, Task<IImage?>> Cache = new(StringComparer.Ordinal);

    public static Task<IImage?> LoadAsync(string? pathOrUrl)
    {
        var uri = PlatformLinks.ResolveAsset(pathOrUrl);
        if (uri is null)
        {
            return Task.FromResult<IImage?>(null);
        }

        var task = Cache.GetOrAdd(uri.AbsoluteUri, _ => DownloadAsync(uri));
        if (task.IsCompleted && task.Result is null)
        {
            // Let a failed URL be retried on the next request instead of caching the failure forever.
            Cache.TryRemove(uri.AbsoluteUri, out _);
        }

        return task;
    }

    private static async Task<IImage?> DownloadAsync(Uri uri)
    {
        try
        {
            using var response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead);
            if (!response.IsSuccessStatusCode
                || response.Content.Headers.ContentLength is > MaxImageBytes)
            {
                return null;
            }

            var bytes = await response.Content.ReadAsByteArrayAsync();
            if (bytes.Length == 0 || bytes.Length > MaxImageBytes)
            {
                return null;
            }

            var mediaType = response.Content.Headers.ContentType?.MediaType ?? string.Empty;
            var isSvg = mediaType.Contains("svg", StringComparison.OrdinalIgnoreCase)
                        || uri.AbsolutePath.EndsWith(".svg", StringComparison.OrdinalIgnoreCase);

            if (isSvg)
            {
                return RasterizeSvg(bytes);
            }

            using var stream = new MemoryStream(bytes);
            return new Bitmap(stream);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Renders an SVG to a bitmap (up to 1600 px wide) so it scales and crops like any photo;
    /// SvgImage does not honour UniformToFill reliably.
    /// </summary>
    private static Bitmap? RasterizeSvg(byte[] bytes)
    {
        using var svgStream = new MemoryStream(bytes);
        var source = SvgSource.LoadFromStream(svgStream);
        var picture = source?.Picture;
        if (picture is null)
        {
            return null;
        }

        var bounds = picture.CullRect;
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return null;
        }

        var scale = Math.Min(4f, 1600f / bounds.Width);
        var width = Math.Max(1, (int)Math.Ceiling(bounds.Width * scale));
        var height = Math.Max(1, (int)Math.Ceiling(bounds.Height * scale));

        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        if (surface is null)
        {
            return null;
        }

        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        canvas.Scale(scale);
        canvas.Translate(-bounds.Left, -bounds.Top);
        canvas.DrawPicture(picture);
        canvas.Flush();

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var png = new MemoryStream(data.ToArray());
        return new Bitmap(png);
    }
}
