using System.Text.Json.Nodes;
using Talk.Core;

namespace Talk.Infrastructure;

public sealed class ChatSession(TalkSettings settings, TalkAuth auth, SessionFiles files) : IChatSession, IAsyncDisposable
{
    private readonly SemaphoreSlim connectionLock = new(1, 1);
    private ChatConnection? connection;

    public async Task<JsonNode?> ProfileAsync(CancellationToken cancellationToken) =>
        (await ConnectAsync(cancellationToken)).Profile?.DeepClone();

    public async Task<JsonNode?> RequestAsync(ChatRequest request, CancellationToken cancellationToken)
    {
        var current = await ConnectAsync(cancellationToken);
        return await current.RequestAsync(request, cancellationToken);
    }

    private async Task<ChatConnection> ConnectAsync(CancellationToken cancellationToken)
    {
        await connectionLock.WaitAsync(cancellationToken);
        try
        {
            if (connection is { IsOpen: true }) return connection;
            await DisconnectAsync();
            var token = await auth.GetTokenAsync(cancellationToken);
            var address = settings.SocketAddress ??
                (await auth.DiscoverAsync(token, cancellationToken)).SocketAddress ?? TalkSettings.DefaultSocket;
            try { connection = await OpenAsync(address, token, cancellationToken); }
            catch (TalkException error) when (error.IsAuthenticationFailure && string.IsNullOrEmpty(settings.EnvironmentToken))
            {
                var fresh = await auth.GetTokenAsync(cancellationToken, refresh: true);
                connection = await OpenAsync(address, fresh, cancellationToken);
            }
            return connection;
        }
        finally { connectionLock.Release(); }
    }

    private static async Task<ChatConnection> OpenAsync(string address, string token, CancellationToken cancellationToken)
    {
        var candidate = new ChatConnection(token);
        try
        {
            await candidate.OpenAsync(address, cancellationToken);
            return candidate;
        }
        catch
        {
            await candidate.DisposeAsync();
            throw;
        }
    }

    public async Task ReconnectAsync(CancellationToken cancellationToken)
    {
        await connectionLock.WaitAsync(cancellationToken);
        try
        {
            await DisconnectAsync();
            files.ClearToken();
        }
        finally { connectionLock.Release(); }
    }

    private async ValueTask DisconnectAsync()
    {
        if (connection != null) await connection.DisposeAsync();
        connection = null;
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync();
        connectionLock.Dispose();
    }
}
