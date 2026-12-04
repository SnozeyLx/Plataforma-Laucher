using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Plataforma.Launcher.Models;

namespace Plataforma.Launcher.Services;

/// <summary>
/// Communicates with the ON FIRE platform API for authentication, store, library, studios, and social features.
/// </summary>
public sealed class PlatformApiClient(HttpClient httpClient)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _httpClient = httpClient
        ?? throw new ArgumentNullException(nameof(httpClient));
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private AuthTokensResponse? _tokens;

    /// <summary>
    /// Gets the current active bearer token when authenticated.
    /// </summary>
    public string? AccessToken => _tokens?.AccessToken;

    /// <summary>
    /// Gets the current refresh token when authenticated.
    /// </summary>
    public string? RefreshToken => _tokens?.RefreshToken;

    /// <summary>
    /// Gets the base API address configured for the launcher.
    /// </summary>
    public Uri? BaseAddress => _httpClient.BaseAddress;

    public async Task LoginAsync(string email, string password, CancellationToken cancellationToken)
    {
        var response = await _httpClient.PostAsJsonAsync(
            "api/auth/login",
            new LoginRequest(
                email.Trim(),
                password,
                DeviceName: Environment.MachineName,
                ClientPlatform: "WindowsLauncher"),
            JsonOptions,
            cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível entrar com essas credenciais.", cancellationToken);

        var tokens = await response.Content.ReadFromJsonAsync<AuthTokensResponse>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("A resposta de autenticação está vazia.");
        _tokens = tokens;
        _httpClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
    }

    public async Task CheckConnectivityAsync(CancellationToken cancellationToken)
    {
        using var response = await _httpClient.GetAsync(
            "health",
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<string> ForgotPasswordAsync(string email, CancellationToken cancellationToken)
    {
        var response = await _httpClient.PostAsJsonAsync(
            "api/auth/forgot-password",
            new ForgotPasswordRequest(email.Trim()),
            JsonOptions,
            cancellationToken);
        await EnsureSuccessAsync(
            response,
            "Não foi possível solicitar a recuperação de senha.",
            cancellationToken);

        return "Se existir uma conta cadastrada com esse e-mail, enviaremos o link de recuperação.";
    }

    public async Task LogoutAsync(CancellationToken cancellationToken)
    {
        var refreshToken = _tokens?.RefreshToken;
        ClearSession();
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return;
        }

        try
        {
            using var response = await _httpClient.PostAsJsonAsync(
                "api/auth/logout",
                new LogoutRequest(refreshToken),
                JsonOptions,
                cancellationToken);
        }
        catch (HttpRequestException)
        {
        }
        catch (TaskCanceledException)
        {
        }
    }

    public void ClearSession()
    {
        _tokens = null;
        _httpClient.DefaultRequestHeaders.Authorization = null;
    }

    public async Task<PlayerProfileResponse> GetProfileAsync(CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.GetAsync("api/profile", cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível carregar o perfil.", cancellationToken);

        return await response.Content.ReadFromJsonAsync<PlayerProfileResponse>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("A resposta do perfil está vazia.");
    }

    public async Task<PlayerProfileResponse> UpdateProfileAsync(
        UpdatePlayerProfileRequest request,
        CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.PutAsJsonAsync("api/profile", request, JsonOptions, cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível salvar o perfil.", cancellationToken);

        return await response.Content.ReadFromJsonAsync<PlayerProfileResponse>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("A resposta do perfil está vazia.");
    }

    public async Task ChangePasswordAsync(
        string currentPassword,
        string newPassword,
        bool revokeOtherSessions,
        CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.PutAsJsonAsync(
            "api/auth/password",
            new ChangePasswordRequest(currentPassword, newPassword, revokeOtherSessions, _tokens?.RefreshToken),
            JsonOptions,
            cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível atualizar a senha.", cancellationToken);
    }

    public async Task<IReadOnlyList<SessionInfoResponse>> GetSessionsAsync(CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.GetAsync("api/auth/sessions", cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível carregar as sessões ativas.", cancellationToken);

        return await response.Content.ReadFromJsonAsync<IReadOnlyList<SessionInfoResponse>>(
            JsonOptions,
            cancellationToken) ?? [];
    }

    public async Task RevokeSessionAsync(Guid familyId, CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.DeleteAsync($"api/auth/sessions/{familyId}", cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível encerrar a sessão selecionada.", cancellationToken);
    }

    public async Task RevokeOtherSessionsAsync(CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.DeleteAsync("api/auth/sessions/others", cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível encerrar os outros dispositivos.", cancellationToken);
    }

    public async Task<IReadOnlyList<GameLibraryItemResponse>> GetLibraryAsync(CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.GetAsync("api/library", cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível carregar a biblioteca.", cancellationToken);

        return await response.Content.ReadFromJsonAsync<IReadOnlyList<GameLibraryItemResponse>>(
            JsonOptions,
            cancellationToken) ?? [];
    }

    public async Task SetLibraryFavoriteAsync(string gameSlug, bool isFavorite, CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.PutAsJsonAsync(
            $"api/library/{Uri.EscapeDataString(gameSlug)}/favorite",
            new FavoriteToggleRequest(isFavorite),
            JsonOptions,
            cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível atualizar favorito.", cancellationToken);
    }

    public async Task<GameBuildAccessResponse> GetBuildAccessAsync(
        string gameSlug,
        string platform,
        CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var url = $"api/games/{Uri.EscapeDataString(gameSlug)}/access?platform={Uri.EscapeDataString(platform)}";
        var response = await _httpClient.GetAsync(url, cancellationToken);
        await EnsureSuccessAsync(
            response,
            "Não foi possível liberar o acesso a esta build.",
            cancellationToken);

        return await response.Content.ReadFromJsonAsync<GameBuildAccessResponse>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("A resposta de acesso do jogo está vazia.");
    }

    public async Task<IReadOnlyList<StoreGameCardResponse>> GetStoreGamesAsync(
        string? query,
        string? category,
        string? platform,
        CancellationToken cancellationToken)
    {
        var queryParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(query))
        {
            queryParts.Add($"q={Uri.EscapeDataString(query.Trim())}");
        }

        if (!string.IsNullOrWhiteSpace(category) && !string.Equals(category, "Todos", StringComparison.OrdinalIgnoreCase))
        {
            queryParts.Add($"category={Uri.EscapeDataString(category.Trim())}");
        }

        if (!string.IsNullOrWhiteSpace(platform) && !string.Equals(platform, "Todos", StringComparison.OrdinalIgnoreCase))
        {
            queryParts.Add($"platform={Uri.EscapeDataString(platform.Trim())}");
        }

        var path = queryParts.Count > 0
            ? $"api/store/games?{string.Join('&', queryParts)}"
            : "api/store/games";

        var response = await _httpClient.GetAsync(path, cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível carregar o catálogo da loja.", cancellationToken);

        return await response.Content.ReadFromJsonAsync<IReadOnlyList<StoreGameCardResponse>>(
            JsonOptions,
            cancellationToken) ?? [];
    }

    public async Task<StoreGameDetailResponse> GetStoreGameDetailAsync(
        string gameSlug,
        CancellationToken cancellationToken)
    {
        var response = await _httpClient.GetAsync(
            $"api/store/games/{Uri.EscapeDataString(gameSlug)}",
            cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível carregar os detalhes do jogo.", cancellationToken);

        return await response.Content.ReadFromJsonAsync<StoreGameDetailResponse>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("Detalhes do jogo indisponíveis.");
    }

    public async Task<StudioDetailResponse> GetStudioDetailAsync(
        string studioSlug,
        CancellationToken cancellationToken)
    {
        var response = await _httpClient.GetAsync(
            $"api/studios/{Uri.EscapeDataString(studioSlug)}",
            cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível carregar a página da produtora.", cancellationToken);

        return await response.Content.ReadFromJsonAsync<StudioDetailResponse>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("Detalhes da produtora indisponíveis.");
    }

    public async Task FollowStudioAsync(string studioSlug, CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.PostAsync(
            $"api/studios/{Uri.EscapeDataString(studioSlug)}/follow",
            content: null,
            cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível seguir a produtora.", cancellationToken);
    }

    public async Task UnfollowStudioAsync(string studioSlug, CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.DeleteAsync(
            $"api/studios/{Uri.EscapeDataString(studioSlug)}/follow",
            cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível deixar de seguir a produtora.", cancellationToken);
    }

    public async Task<IReadOnlyList<WishlistItemResponse>> GetWishlistAsync(CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.GetAsync("api/wishlist", cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível carregar sua lista de desejos.", cancellationToken);

        return await response.Content.ReadFromJsonAsync<IReadOnlyList<WishlistItemResponse>>(
            JsonOptions,
            cancellationToken) ?? [];
    }

    public async Task AddWishlistAsync(string gameSlug, CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.PostAsync(
            $"api/wishlist/{Uri.EscapeDataString(gameSlug)}",
            content: null,
            cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível adicionar à lista de desejos.", cancellationToken);
    }

    public async Task RemoveWishlistAsync(string gameSlug, CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.DeleteAsync(
            $"api/wishlist/{Uri.EscapeDataString(gameSlug)}",
            cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível remover da lista de desejos.", cancellationToken);
    }

    public async Task<StoreCheckoutResultResponse> CheckoutGamesAsync(
        IReadOnlyList<string> gameSlugs,
        string? paymentMethod,
        CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.PostAsJsonAsync(
            "api/store/checkout",
            new StoreCheckoutRequest(gameSlugs, paymentMethod),
            JsonOptions,
            cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível concluir a aquisição do jogo.", cancellationToken);

        return await response.Content.ReadFromJsonAsync<StoreCheckoutResultResponse>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("Resposta de checkout vazia.");
    }

    public async Task<IReadOnlyList<PlatformAchievementResponse>> GetPlatformAchievementsAsync(
        CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.GetAsync("api/platform-achievements", cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível carregar as conquistas.", cancellationToken);

        return await response.Content.ReadFromJsonAsync<IReadOnlyList<PlatformAchievementResponse>>(
            JsonOptions,
            cancellationToken) ?? [];
    }

    public async Task<IReadOnlyList<GameAchievementGroupResponse>> GetGameAchievementsAsync(
        CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.GetAsync("api/game-achievements", cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível carregar as conquistas dos jogos.", cancellationToken);

        return await response.Content.ReadFromJsonAsync<IReadOnlyList<GameAchievementGroupResponse>>(
            JsonOptions,
            cancellationToken) ?? [];
    }

    public async Task<NotificationFeedResponse> GetNotificationsAsync(
        int limit,
        CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.GetAsync($"api/notifications?limit={limit}", cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível carregar as notificações.", cancellationToken);

        return await response.Content.ReadFromJsonAsync<NotificationFeedResponse>(JsonOptions, cancellationToken)
            ?? new NotificationFeedResponse(0, []);
    }

    public async Task MarkNotificationReadAsync(Guid notificationId, CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.PostAsync(
            $"api/notifications/{notificationId}/read",
            content: null,
            cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível atualizar a notificação.", cancellationToken);
    }

    public async Task MarkAllNotificationsReadAsync(CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.PostAsync("api/notifications/read-all", content: null, cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível marcar todas como lidas.", cancellationToken);
    }

    public async Task<IReadOnlyList<FriendResponse>> GetFriendsAsync(CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.GetAsync("api/friends", cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível carregar a lista de amigos.", cancellationToken);

        return await response.Content.ReadFromJsonAsync<IReadOnlyList<FriendResponse>>(
            JsonOptions,
            cancellationToken) ?? [];
    }

    public async Task<IReadOnlyList<PlayerSearchResponse>> SearchPlayersAsync(
        string query,
        CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.GetAsync(
            $"api/friends/search?q={Uri.EscapeDataString(query.Trim())}",
            cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível buscar jogadores.", cancellationToken);

        return await response.Content.ReadFromJsonAsync<IReadOnlyList<PlayerSearchResponse>>(
            JsonOptions,
            cancellationToken) ?? [];
    }

    public async Task<IReadOnlyList<FriendRequestResponse>> GetIncomingFriendRequestsAsync(
        CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.GetAsync("api/friends/requests/incoming", cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível carregar pedidos recebidos.", cancellationToken);

        return await response.Content.ReadFromJsonAsync<IReadOnlyList<FriendRequestResponse>>(
            JsonOptions,
            cancellationToken) ?? [];
    }

    public async Task<IReadOnlyList<FriendRequestResponse>> GetOutgoingFriendRequestsAsync(
        CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.GetAsync("api/friends/requests/outgoing", cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível carregar pedidos enviados.", cancellationToken);

        return await response.Content.ReadFromJsonAsync<IReadOnlyList<FriendRequestResponse>>(
            JsonOptions,
            cancellationToken) ?? [];
    }

    public async Task SendFriendRequestAsync(Guid targetUserId, CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.PostAsJsonAsync(
            "api/friends/requests",
            new TargetPlayerRequest(targetUserId),
            JsonOptions,
            cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível enviar pedido de amizade.", cancellationToken);
    }

    public async Task AcceptFriendRequestAsync(Guid requestId, CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.PostAsync(
            $"api/friends/requests/{requestId}/accept",
            content: null,
            cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível aceitar o pedido.", cancellationToken);
    }

    public async Task DeclineFriendRequestAsync(Guid requestId, CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.PostAsync(
            $"api/friends/requests/{requestId}/decline",
            content: null,
            cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível recusar o pedido.", cancellationToken);
    }

    public async Task CancelFriendRequestAsync(Guid requestId, CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.DeleteAsync($"api/friends/requests/{requestId}", cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível cancelar o pedido.", cancellationToken);
    }

    public async Task RemoveFriendAsync(Guid friendUserId, CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.DeleteAsync($"api/friends/{friendUserId}", cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível remover o amigo.", cancellationToken);
    }

    public async Task<IReadOnlyList<BlockedPlayerResponse>> GetBlockedPlayersAsync(
        CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.GetAsync("api/friends/blocks", cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível carregar bloqueados.", cancellationToken);

        return await response.Content.ReadFromJsonAsync<IReadOnlyList<BlockedPlayerResponse>>(
            JsonOptions,
            cancellationToken) ?? [];
    }

    public async Task BlockPlayerAsync(Guid targetUserId, CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.PutAsync(
            $"api/friends/blocks/{targetUserId}",
            content: null,
            cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível bloquear o jogador.", cancellationToken);
    }

    public async Task UnblockPlayerAsync(Guid targetUserId, CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.DeleteAsync($"api/friends/blocks/{targetUserId}", cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível desbloquear o jogador.", cancellationToken);
    }

    public async Task<IReadOnlyList<ChatConversationSummaryResponse>> GetChatConversationsAsync(
        CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.GetAsync("api/chat/conversations", cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível carregar conversas.", cancellationToken);

        return await response.Content.ReadFromJsonAsync<IReadOnlyList<ChatConversationSummaryResponse>>(
            JsonOptions,
            cancellationToken) ?? [];
    }

    public async Task<ChatHistoryResponse> GetChatHistoryAsync(
        Guid friendUserId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.GetAsync(
            $"api/chat/conversations/{friendUserId}/messages?page={page}&pageSize={pageSize}",
            cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível carregar mensagens.", cancellationToken);

        return await response.Content.ReadFromJsonAsync<ChatHistoryResponse>(JsonOptions, cancellationToken)
            ?? new ChatHistoryResponse([], page, pageSize, false);
    }

    public async Task MarkConversationReadAsync(Guid friendUserId, CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.PostAsync(
            $"api/chat/conversations/{friendUserId}/read",
            content: null,
            cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível marcar conversa como lida.", cancellationToken);
    }

    private void EnsureAuthenticated()
    {
        if (_tokens is null || string.IsNullOrWhiteSpace(_tokens.AccessToken))
        {
            throw new InvalidOperationException("Faça login para continuar.");
        }

        if (_tokens.AccessTokenExpiresAtUtc <= DateTime.UtcNow.AddSeconds(45)
            && !string.IsNullOrWhiteSpace(_tokens.RefreshToken))
        {
            _ = TryRefreshTokensAsync(CancellationToken.None);
        }
    }

    public async Task<bool> TryRefreshTokensAsync(CancellationToken cancellationToken)
    {
        var currentRefresh = _tokens?.RefreshToken;
        if (string.IsNullOrWhiteSpace(currentRefresh))
        {
            return false;
        }

        await _refreshLock.WaitAsync(cancellationToken);
        try
        {
            if (_tokens is null || _tokens.AccessTokenExpiresAtUtc > DateTime.UtcNow.AddSeconds(45))
            {
                return _tokens is not null;
            }

            using var response = await _httpClient.PostAsJsonAsync(
                "api/auth/refresh",
                new LogoutRequest(_tokens.RefreshToken),
                JsonOptions,
                cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return false;
            }

            var refreshed = await response.Content.ReadFromJsonAsync<AuthTokensResponse>(JsonOptions, cancellationToken);
            if (refreshed is null || string.IsNullOrWhiteSpace(refreshed.AccessToken))
            {
                return false;
            }

            _tokens = refreshed;
            _httpClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", refreshed.AccessToken);
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private static async Task EnsureSuccessAsync(
        HttpResponseMessage response,
        string fallbackMessage,
        CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        string? message = null;
        try
        {
            var payload = await response.Content.ReadFromJsonAsync<ProblemDetailsPayload>(
                JsonOptions,
                cancellationToken);
            if (!string.IsNullOrWhiteSpace(payload?.Detail))
            {
                message = payload.Detail;
            }
            else if (!string.IsNullOrWhiteSpace(payload?.Title))
            {
                message = payload.Title;
            }
            else if (payload?.Errors is not null)
            {
                message = payload.Errors.Values
                    .SelectMany(items => items)
                    .FirstOrDefault(item => !string.IsNullOrWhiteSpace(item));
            }
        }
        catch (JsonException)
        {
        }
        catch (NotSupportedException)
        {
        }

        throw new PlatformApiException(response.StatusCode, message ?? fallbackMessage);
    }

    private sealed record ProblemDetailsPayload(
        string? Title,
        string? Detail,
        Dictionary<string, string[]>? Errors);
}

public sealed class PlatformApiException(System.Net.HttpStatusCode statusCode, string message)
    : Exception(message)
{
    public System.Net.HttpStatusCode StatusCode { get; } = statusCode;
}
