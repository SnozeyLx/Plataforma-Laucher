using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Plataforma.Launcher.Models;

namespace Plataforma.Launcher.Services;

/// <summary>
/// Manages the live SignalR connection to the ON FIRE direct friend chat hub.
/// </summary>
public sealed class FriendChatRealtimeService : IAsyncDisposable
{
    private HubConnection? _connection;
    private Guid? _joinedFriendId;
    private Func<string?>? _tokenProvider;

    public bool IsConnected => _connection?.State == HubConnectionState.Connected;

    public event Action<ChatMessageResponse>? MessageReceived;
    public event Action<ChatMessageResponse>? UnreadNotificationReceived;
    public event Action<bool>? ConnectionStateChanged;

    public async Task ConnectAsync(
        Uri apiBaseAddress,
        Func<string?> accessTokenProvider,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(apiBaseAddress);
        ArgumentNullException.ThrowIfNull(accessTokenProvider);

        await DisconnectAsync();

        _tokenProvider = accessTokenProvider;
        var hubUri = new Uri(apiBaseAddress, "api/chat/hub");

        _connection = new HubConnectionBuilder()
            .WithUrl(hubUri, options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.AccessTokenProvider = () => Task.FromResult(_tokenProvider?.Invoke());
            })
            .WithAutomaticReconnect()
            .Build();

        _connection.On<ChatMessageResponse>("MessageReceived", message =>
        {
            MessageReceived?.Invoke(message);
        });

        _connection.On<ChatMessageResponse>("UnreadMessageNotification", message =>
        {
            UnreadNotificationReceived?.Invoke(message);
        });

        _connection.Reconnecting += _ =>
        {
            ConnectionStateChanged?.Invoke(false);
            return Task.CompletedTask;
        };

        _connection.Reconnected += async _ =>
        {
            ConnectionStateChanged?.Invoke(true);
            if (_joinedFriendId is { } friendId)
            {
                try
                {
                    await _connection.InvokeAsync("JoinConversation", friendId);
                }
                catch
                {
                }
            }
        };

        _connection.Closed += _ =>
        {
            ConnectionStateChanged?.Invoke(false);
            return Task.CompletedTask;
        };

        await _connection.StartAsync(cancellationToken);
        ConnectionStateChanged?.Invoke(true);
    }

    public async Task JoinConversationAsync(Guid friendUserId, CancellationToken cancellationToken)
    {
        if (_connection is null || !IsConnected)
        {
            return;
        }

        if (_joinedFriendId is { } previousId && previousId != friendUserId)
        {
            try
            {
                await _connection.InvokeAsync("LeaveConversation", previousId, cancellationToken);
            }
            catch
            {
            }
        }

        _joinedFriendId = friendUserId;
        await _connection.InvokeAsync("JoinConversation", friendUserId, cancellationToken);
    }

    public async Task SendMessageAsync(Guid friendUserId, string content, CancellationToken cancellationToken)
    {
        if (_connection is null || !IsConnected)
        {
            throw new InvalidOperationException("Chat em tempo real desconectado.");
        }

        await _connection.InvokeAsync("SendMessage", friendUserId, content, cancellationToken);
    }

    public async Task MarkAsReadAsync(Guid friendUserId, CancellationToken cancellationToken)
    {
        if (_connection is null || !IsConnected)
        {
            return;
        }

        await _connection.InvokeAsync("MarkAsRead", friendUserId, cancellationToken);
    }

    public async Task DisconnectAsync()
    {
        _joinedFriendId = null;
        if (_connection is not null)
        {
            try
            {
                await _connection.DisposeAsync();
            }
            catch
            {
            }
            finally
            {
                _connection = null;
                ConnectionStateChanged?.Invoke(false);
            }
        }
    }

    public ValueTask DisposeAsync() => new(DisconnectAsync());
}
