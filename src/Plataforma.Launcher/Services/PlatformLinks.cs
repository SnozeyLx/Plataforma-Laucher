namespace Plataforma.Launcher.Services;

/// <summary>
/// Addresses of the ON FIRE web portal, derived from the API address so Debug builds point at the local site.
/// </summary>
public static class PlatformLinks
{
    private static Uri _webBase = new("https://plataforma.crefeed.com.br/");

    /// <summary>Root of the web portal, always ending with a slash.</summary>
    public static Uri WebBase => _webBase;

    /// <summary>
    /// Uses PLATAFORMA_WEB_BASE_URL when set; a loopback API means the local site on port 3000;
    /// otherwise the site is the API host's root (the API is served under /auth-api/).
    /// </summary>
    public static void Configure(Uri apiBaseAddress)
    {
        var configured = Environment.GetEnvironmentVariable("PLATAFORMA_WEB_BASE_URL");
        if (Uri.TryCreate(configured, UriKind.Absolute, out var explicitBase)
            && explicitBase.Scheme is "http" or "https")
        {
            _webBase = EnsureTrailingSlash(explicitBase);
            return;
        }

        _webBase = apiBaseAddress.IsLoopback
            ? new Uri("http://localhost:3000/")
            : new Uri($"{apiBaseAddress.Scheme}://{apiBaseAddress.Authority}/");
    }

    public static Uri GamePage(string slug) => new(_webBase, $"jogos/{Uri.EscapeDataString(slug)}");

    public static Uri Store => new(_webBase, "loja");

    public static Uri StudioDashboard => new(_webBase, "painel-produtora");

    public static Uri Wallet => new(_webBase, "carteira");

    /// <summary>Wallet page with the Pix top-up already open: balance is added on the web, never in the launcher.</summary>
    public static Uri WalletDeposit => new(_webBase, "carteira?acao=depositar");

    /// <summary>Wallet page on a given tab: mercado, inventario, extrato or saques.</summary>
    public static Uri WalletTab(string tab) => new(_webBase, $"carteira?aba={Uri.EscapeDataString(tab)}");

    /// <summary>Turns an asset path from the API ("/store/x.svg") into an absolute URL.</summary>
    public static Uri? ResolveAsset(string? pathOrUrl)
    {
        if (string.IsNullOrWhiteSpace(pathOrUrl))
        {
            return null;
        }

        if (Uri.TryCreate(pathOrUrl, UriKind.Absolute, out var absolute)
            && absolute.Scheme is "http" or "https")
        {
            return absolute;
        }

        return Uri.TryCreate(_webBase, pathOrUrl.TrimStart('/'), out var relative) ? relative : null;
    }

    private static Uri EnsureTrailingSlash(Uri uri) =>
        uri.AbsoluteUri.EndsWith('/') ? uri : new Uri(uri.AbsoluteUri + "/");
}
