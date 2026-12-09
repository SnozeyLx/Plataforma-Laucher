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

    private string? _twoFactorChallenge;

    /// <summary>
    /// Signs in with e-mail and password. Returns <c>true</c> when the account has 2FA on: the password was
    /// accepted and <see cref="CompleteTwoFactorLoginAsync"/> must be called with the authenticator code.
    /// </summary>
    public async Task<bool> LoginAsync(string email, string password, CancellationToken cancellationToken)
    {
        _twoFactorChallenge = null;
        var response = await _httpClient.PostAsJsonAsync(
            "api/auth/login",
            new LoginRequest(
                email.Trim(),
                password,
                DeviceName: Environment.MachineName,
                ClientPlatform: "WindowsLauncher"),
            JsonOptions,
            cancellationToken);

        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var challenge = await TryReadTwoFactorChallengeAsync(response, cancellationToken);
            if (challenge is not null)
            {
                _twoFactorChallenge = challenge;
                return true;
            }
        }

        await EnsureSuccessAsync(response, "Não foi possível entrar com essas credenciais.", cancellationToken);
        await StoreTokensAsync(response, cancellationToken);
        return false;
    }

    /// <summary>Second login step: the 6-digit authenticator code or a recovery code.</summary>
    public async Task CompleteTwoFactorLoginAsync(string? code, string? recoveryCode, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_twoFactorChallenge))
        {
            throw new InvalidOperationException("A verificação expirou. Entre com e-mail e senha novamente.");
        }

        var response = await _httpClient.PostAsJsonAsync(
            "api/auth/login/2fa",
            new TwoFactorLoginRequest(
                _twoFactorChallenge,
                string.IsNullOrWhiteSpace(code) ? null : code.Replace(" ", string.Empty, StringComparison.Ordinal),
                string.IsNullOrWhiteSpace(recoveryCode) ? null : recoveryCode.Trim(),
                DeviceName: Environment.MachineName,
                ClientPlatform: "WindowsLauncher"),
            JsonOptions,
            cancellationToken);
        await EnsureSuccessAsync(response, "Código inválido.", cancellationToken);
        await StoreTokensAsync(response, cancellationToken);
        _twoFactorChallenge = null;
    }

    /// <summary>Forgets a pending 2FA challenge (user went back to the password step).</summary>
    public void CancelTwoFactorLogin() => _twoFactorChallenge = null;

    private async Task StoreTokensAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var tokens = await response.Content.ReadFromJsonAsync<AuthTokensResponse>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("A resposta de autenticação está vazia.");
        _tokens = tokens;
        _httpClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
    }

    private static async Task<string?> TryReadTwoFactorChallengeAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            using var document = System.Text.Json.JsonDocument.Parse(body);
            var root = document.RootElement;
            return root.ValueKind == System.Text.Json.JsonValueKind.Object
                && root.TryGetProperty("twoFactorRequired", out var required)
                && required.ValueKind == System.Text.Json.JsonValueKind.True
                && root.TryGetProperty("challengeToken", out var token)
                && token.ValueKind == System.Text.Json.JsonValueKind.String
                    ? token.GetString()
                    : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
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

    /// <summary>
    /// Signed URL of the current build for an update check, without registering a launch. Null when the server
    /// cannot answer (offline, older server without the endpoint, no build) — callers then skip the check.
    /// </summary>
    public async Task<GameBuildAccessResponse?> GetBuildCheckAsync(
        string gameSlug,
        string platform,
        CancellationToken cancellationToken)
    {
        if (_tokens is null || string.IsNullOrWhiteSpace(_tokens.AccessToken))
        {
            return null;
        }

        try
        {
            var url = $"api/games/{Uri.EscapeDataString(gameSlug)}/build-check?platform={Uri.EscapeDataString(platform)}";
            using var response = await _httpClient.GetAsync(url, cancellationToken);
            return response.IsSuccessStatusCode
                ? await response.Content.ReadFromJsonAsync<GameBuildAccessResponse>(JsonOptions, cancellationToken)
                : null;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            return null;
        }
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

    public async Task<CurrentUserResponse> GetCurrentUserAsync(CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.GetAsync("api/auth/me", cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível carregar sua conta.", cancellationToken);
        return await response.Content.ReadFromJsonAsync<CurrentUserResponse>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("A resposta da conta está vazia.");
    }

    public async Task<IReadOnlyList<StoreGameCardResponse>> GetTopSellersAsync(
        int days,
        int limit,
        CancellationToken cancellationToken)
    {
        var response = await _httpClient.GetAsync($"api/store/top-sellers?days={days}&limit={limit}", cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível carregar os mais vendidos.", cancellationToken);
        return await response.Content.ReadFromJsonAsync<IReadOnlyList<StoreGameCardResponse>>(JsonOptions, cancellationToken) ?? [];
    }

    public async Task<WalletSummaryResponse> GetWalletAsync(CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.GetAsync("api/wallet", cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível carregar sua carteira.", cancellationToken);
        return await response.Content.ReadFromJsonAsync<WalletSummaryResponse>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("A resposta da carteira está vazia.");
    }

    public async Task<IReadOnlyList<WalletTransactionResponse>> GetWalletTransactionsAsync(
        int limit,
        CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.GetAsync($"api/wallet/transactions?limit={limit}", cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível carregar o extrato.", cancellationToken);
        return await response.Content.ReadFromJsonAsync<IReadOnlyList<WalletTransactionResponse>>(JsonOptions, cancellationToken) ?? [];
    }

    /// <summary>Platform news (update notes, releases, upcoming launches, promotions, new items), newest first.</summary>
    public async Task<IReadOnlyList<CommunityPostResponse>> GetCommunityFeedAsync(string? gameSlug, CancellationToken cancellationToken)
    {
        var path = string.IsNullOrWhiteSpace(gameSlug)
            ? "api/community/feed?limit=60"
            : $"api/community/feed?limit=60&game={Uri.EscapeDataString(gameSlug)}";
        var response = await _httpClient.GetAsync(path, cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível carregar as novidades da comunidade.", cancellationToken);
        return await response.Content.ReadFromJsonAsync<IReadOnlyList<CommunityPostResponse>>(JsonOptions, cancellationToken) ?? [];
    }

    public async Task<IReadOnlyList<GameItemResponse>> GetItemsAsync(CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.GetAsync("api/items", cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível carregar o mercado.", cancellationToken);
        return await response.Content.ReadFromJsonAsync<IReadOnlyList<GameItemResponse>>(JsonOptions, cancellationToken) ?? [];
    }

    public async Task<InventoryResponse> GetInventoryAsync(CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.GetAsync("api/inventory", cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível carregar seu inventário.", cancellationToken);
        return await response.Content.ReadFromJsonAsync<InventoryResponse>(JsonOptions, cancellationToken)
            ?? new InventoryResponse(0, 0, []);
    }

    /// <summary>Buys one new copy from the store with the wallet balance. The key makes a retry never buy twice.</summary>
    public async Task<ItemPurchaseResponse> BuyItemFromStoreAsync(string itemSlug, string idempotencyKey, CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"api/items/{Uri.EscapeDataString(itemSlug)}/purchase?quantity=1");
        request.Headers.Add("Idempotency-Key", idempotencyKey);
        var response = await _httpClient.SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível comprar este item.", cancellationToken);
        return await response.Content.ReadFromJsonAsync<ItemPurchaseResponse>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("A resposta da compra está vazia.");
    }

    /// <summary>Buys the cheapest player listing of an item, never paying more than the given unit price.</summary>
    public async Task<BulkMarketPurchaseResponse> BuyCheapestListingAsync(string itemSlug, int maxUnitPriceCents, CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.PostAsJsonAsync(
            "api/market/listings/buy-cheapest",
            new BuyCheapestRequest(itemSlug, 1, maxUnitPriceCents),
            JsonOptions,
            cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível comprar no mercado.", cancellationToken);
        return await response.Content.ReadFromJsonAsync<BulkMarketPurchaseResponse>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("A resposta da compra está vazia.");
    }

    public async Task<GameReviewPageResponse> GetReviewsAsync(
        string gameSlug,
        string? filter,
        string? cursor,
        CancellationToken cancellationToken)
    {
        var query = new List<string> { "limit=10" };
        if (!string.IsNullOrWhiteSpace(filter))
        {
            query.Add($"filter={Uri.EscapeDataString(filter)}");
        }

        if (!string.IsNullOrWhiteSpace(cursor))
        {
            query.Add($"cursor={Uri.EscapeDataString(cursor)}");
        }

        var response = await _httpClient.GetAsync(
            $"api/store/games/{Uri.EscapeDataString(gameSlug)}/reviews?{string.Join('&', query)}",
            cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível carregar as avaliações.", cancellationToken);
        return await response.Content.ReadFromJsonAsync<GameReviewPageResponse>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("A resposta das avaliações está vazia.");
    }

    public async Task<GameReviewResponse> UpsertReviewAsync(
        string gameSlug,
        UpsertGameReviewRequest request,
        CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.PutAsJsonAsync(
            $"api/store/games/{Uri.EscapeDataString(gameSlug)}/reviews",
            request,
            JsonOptions,
            cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível salvar sua avaliação.", cancellationToken);
        return await response.Content.ReadFromJsonAsync<GameReviewResponse>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("A resposta da avaliação está vazia.");
    }

    public async Task DeleteReviewAsync(string gameSlug, CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.DeleteAsync(
            $"api/store/games/{Uri.EscapeDataString(gameSlug)}/reviews",
            cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível remover sua avaliação.", cancellationToken);
    }

    public async Task<GameCommentPageResponse> GetCommentsAsync(
        string gameSlug,
        string? cursor,
        CancellationToken cancellationToken)
    {
        var path = $"api/store/games/{Uri.EscapeDataString(gameSlug)}/comments?limit=20";
        if (!string.IsNullOrWhiteSpace(cursor))
        {
            path += $"&cursor={Uri.EscapeDataString(cursor)}";
        }

        var response = await _httpClient.GetAsync(path, cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível carregar os comentários.", cancellationToken);
        return await response.Content.ReadFromJsonAsync<GameCommentPageResponse>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("A resposta dos comentários está vazia.");
    }

    public async Task<GameCommentResponse> CreateCommentAsync(
        string gameSlug,
        string body,
        CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.PostAsJsonAsync(
            $"api/store/games/{Uri.EscapeDataString(gameSlug)}/comments",
            new CreateGameCommentRequest(body),
            JsonOptions,
            cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível publicar o comentário.", cancellationToken);
        return await response.Content.ReadFromJsonAsync<GameCommentResponse>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("A resposta do comentário está vazia.");
    }

    public async Task DeleteCommentAsync(string gameSlug, Guid commentId, CancellationToken cancellationToken)
    {
        EnsureAuthenticated();
        var response = await _httpClient.DeleteAsync(
            $"api/store/games/{Uri.EscapeDataString(gameSlug)}/comments/{commentId}",
            cancellationToken);
        await EnsureSuccessAsync(response, "Não foi possível remover o comentário.", cancellationToken);
    }

    private void EnsureAuthenticated()
    {
        if (_tokens is null || string.IsNullOrWhiteSpace(_tokens.AccessToken))
        {
            throw new InvalidOperationException("Faça login para continuar.");
        }

    }

    /// <summary>Whether the access token expires within the next 45 seconds (renew before using it).</summary>
    public bool IsAccessTokenExpiring =>
        _tokens is not null
        && !string.IsNullOrWhiteSpace(_tokens.RefreshToken)
        && _tokens.AccessTokenExpiresAtUtc <= DateTime.UtcNow.AddSeconds(45);

    /// <summary>Lets <see cref="TokenRefreshHandler"/> renew the session for every API call made by this client.</summary>
    public void AttachTo(TokenRefreshHandler handler)
    {
        handler.IsExpiring = () => IsAccessTokenExpiring;
        handler.RenewAsync = async (force, cancellationToken) =>
            await TryRefreshTokensAsync(cancellationToken, force) ? _tokens?.AccessToken : null;
    }

    public async Task<bool> TryRefreshTokensAsync(CancellationToken cancellationToken, bool force = false)
    {
        var tokenBefore = _tokens?.AccessToken;
        var currentRefresh = _tokens?.RefreshToken;
        if (string.IsNullOrWhiteSpace(currentRefresh))
        {
            return false;
        }

        await _refreshLock.WaitAsync(cancellationToken);
        try
        {
            // another caller may have renewed it while we waited on the lock
            if (_tokens is null
                || _tokens.AccessToken != tokenBefore
                || (!force && _tokens.AccessTokenExpiresAtUtc > DateTime.UtcNow.AddSeconds(45)))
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

        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized
            && response.RequestMessage?.RequestUri?.AbsolutePath.Contains("/api/auth/", StringComparison.OrdinalIgnoreCase) == false
            && (message is null || message.Equals("Unauthorized", StringComparison.OrdinalIgnoreCase)))
        {
            message = "Sua sessão expirou. Saia e entre novamente na sua conta.";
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
