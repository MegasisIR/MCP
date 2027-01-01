using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Talk.Core;

namespace Talk.Infrastructure;

internal sealed class ChatConnection : IAsyncDisposable
{
    private sealed record Pending(Operation Type, TaskCompletionSource<JsonNode?> Response);
    private readonly ConcurrentDictionary<string, Pending> pending = new();
    private readonly ClientWebSocket socket = new();
    private readonly SemaphoreSlim sendLock = new(1, 1);
    private readonly CancellationTokenSource lifetime = new();
    private readonly string token;
    private Task receiver = Task.CompletedTask;
    private Task heartbeat = Task.CompletedTask;
    private int closed;

    public bool IsOpen => Volatile.Read(ref closed) == 0 && socket.State == WebSocketState.Open;
    public JsonNode? Profile { get; private set; }

    public ChatConnection(string token)
    {
        this.token = token;
        socket.Options.KeepAliveInterval = Timeout.InfiniteTimeSpan;
    }

    public async Task OpenAsync(string address, CancellationToken ct)
    {
        try
        {
            using var opening = CancellationTokenSource.CreateLinkedTokenSource(ct);
            opening.CancelAfter(TimeSpan.FromSeconds(15));
            await socket.ConnectAsync(new Uri(address), opening.Token);
            var device = $"mcp-talk-{Guid.NewGuid():N}"[..19] + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            await RegisterAsync(2, ChatWire.Registration(device), ct);
            await RegisterAsync(1, ChatWire.Subscribe(), ct);
            receiver = ReceiveLoopAsync();
            Profile = await RequestAsync(new(Operation.UserInfo), ct);
            heartbeat = HeartbeatAsync();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TalkException("The chat server did not acknowledge the connection or device registration in time.");
        }
        catch (WebSocketException)
        {
            throw new TalkException("Cannot reach the chat server or the socket closed during registration.");
        }
    }

    private async Task RegisterAsync(int expected, string frame, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        await SendAsync(frame, timeout.Token);
        while (true)
        {
            var reply = await ReadFrameAsync(timeout.Token);
            if (ChatWire.Number(reply?["type"]) == expected) return;
        }
    }

    public async Task<JsonNode?> RequestAsync(ChatRequest request, CancellationToken ct)
    {
        if (!IsOpen) throw ClosedError();
        var id = Guid.NewGuid().ToString();
        var response = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        pending[id] = new(request.Type, response);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct, lifetime.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(25));
            await SendAsync(ChatWire.Encode(request, id, token), timeout.Token);
            return await response.Task.WaitAsync(timeout.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            if (lifetime.IsCancellationRequested) throw ClosedError();
            throw new TalkException($"No answer from the chat server within 25s (request type {(int)request.Type})");
        }
        catch (Exception error) when (error is WebSocketException or ObjectDisposedException)
        {
            throw ClosedError();
        }
        finally { pending.TryRemove(id, out _); }
    }

    private async Task SendAsync(string frame, CancellationToken ct)
    {
        await sendLock.WaitAsync(ct);
        try { await socket.SendAsync(Encoding.UTF8.GetBytes(frame), WebSocketMessageType.Text, true, ct); }
        finally { sendLock.Release(); }
    }

    private async Task<JsonObject?> ReadFrameAsync(CancellationToken ct)
    {
        using var stream = new MemoryStream();
        var buffer = new byte[8192];
        ValueWebSocketReceiveResult part;
        do
        {
            part = await socket.ReceiveAsync(buffer.AsMemory(), ct);
            if (part.MessageType == WebSocketMessageType.Close) throw ClosedError();
            stream.Write(buffer, 0, part.Count);
            if (stream.Length > 16 * 1024 * 1024) throw new TalkException("Chat frame exceeds 16 MiB.");
        } while (!part.EndOfMessage);
        try { return JsonNode.Parse(stream.GetBuffer().AsSpan(0, (int)stream.Length)) as JsonObject; }
        catch (JsonException) { return null; }
    }

    private async Task ReceiveLoopAsync()
    {
        try
        {
            while (!lifetime.IsCancellationRequested)
            {
                var frame = await ReadFrameAsync(lifetime.Token);
                if (ChatWire.Number(frame?["type"]) != (int)Operation.Sent ||
                    ChatWire.ParseMaybeJson(frame?["content"]) is not JsonObject inner ||
                    ChatWire.Number(inner["type"]) is not int type) continue;
                Dispatch(inner, (Operation)type);
            }
        }
        catch (Exception error) when (error is WebSocketException or OperationCanceledException or TalkException or ObjectDisposedException) { }
        finally { Close(); }
    }

    private void Dispatch(JsonObject inner, Operation type)
    {
        var id = ChatWire.CorrelationId(inner["uniqueId"]);
        if (id is null)
        {
            var candidates = pending.Where(entry => entry.Value.Type == type).Take(2).ToArray();
            if (candidates.Length != 1) return;
            id = candidates[0].Key;
        }
        if (!pending.TryRemove(id, out var entry)) return;
        var content = ChatWire.ParseMaybeJson(inner["content"]);
        if (type != Operation.Error)
        {
            entry.Response.TrySetResult(content?.DeepClone());
            return;
        }
        var error = content as JsonObject;
        var message = error?["message"]?.ToString() ?? "The chat server rejected the request";
        entry.Response.TrySetException(new TalkException(message.Replace(token, "<redacted>"), ChatWire.Number(error?["code"])));
    }

    private async Task HeartbeatAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        try
        {
            while (await timer.WaitForNextTickAsync(lifetime.Token))
                await SendAsync("{\"type\":0}", lifetime.Token);
        }
        catch (Exception error) when (error is WebSocketException or OperationCanceledException or ObjectDisposedException) { }
        finally { Close(); }
    }

    private static TalkException ClosedError() => new("Chat socket closed before the server answered");

    private void Close()
    {
        if (Interlocked.Exchange(ref closed, 1) != 0) return;
        foreach (var entry in pending.Values) entry.Response.TrySetException(ClosedError());
        lifetime.Cancel();
        socket.Abort();
    }

    public async ValueTask DisposeAsync()
    {
        Close();
        await Task.WhenAll(receiver, heartbeat);
        socket.Dispose();
        lifetime.Dispose();
    }
}
