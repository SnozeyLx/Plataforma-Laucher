using System.Net;
using System.Net.Http.Headers;

namespace Plataforma.Launcher.Services;

/// <summary>
/// Keeps API calls signed with a live access token: renews it before a request when it is about to expire, and
/// once more when the server still answers 401 (bodyless requests are then replayed with the new token).
/// Authentication endpoints pass straight through, so login, 2FA and the refresh itself never loop.
/// </summary>
public sealed class TokenRefreshHandler() : DelegatingHandler(new HttpClientHandler())
{
    /// <summary>Renews the session (true forces it even if the token still looks valid); returns the new token.</summary>
    public Func<bool, CancellationToken, Task<string?>>? RenewAsync { get; set; }

    /// <summary>Whether the current token is close enough to expiring that it should be renewed first.</summary>
    public Func<bool>? IsExpiring { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (RenewAsync is null || request.Headers.Authorization is null || IsAuthEndpoint(request))
        {
            return await base.SendAsync(request, cancellationToken);
        }

        if (IsExpiring?.Invoke() == true)
        {
            Sign(request, await RenewAsync(false, cancellationToken));
        }

        var response = await base.SendAsync(request, cancellationToken);
        if (response.StatusCode != HttpStatusCode.Unauthorized || request.Content is not null)
        {
            return response;
        }

        var token = await RenewAsync(true, cancellationToken);
        if (string.IsNullOrWhiteSpace(token))
        {
            return response;
        }

        response.Dispose();
        using var retry = new HttpRequestMessage(request.Method, request.RequestUri) { Version = request.Version };
        foreach (var header in request.Headers)
        {
            retry.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        Sign(retry, token);
        return await base.SendAsync(retry, cancellationToken);
    }

    private static bool IsAuthEndpoint(HttpRequestMessage request) =>
        request.RequestUri?.AbsolutePath.Contains("/api/auth/", StringComparison.OrdinalIgnoreCase) == true;

    private static void Sign(HttpRequestMessage request, string? token)
    {
        if (!string.IsNullOrWhiteSpace(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
    }
}
