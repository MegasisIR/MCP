using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Talk.Core;
using Talk.Infrastructure;

namespace Talk.Tests;

[TestClass]
public sealed class SocketTests
{
    [TestMethod]
    public async Task RefreshesRejectedTokenAndCorrelatesOutOfOrderResponses()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var cancellation = deadline.Token;
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        app.UseWebSockets();
        var exchanges = 0;
        var connections = 0;
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        app.MapGet("/api/talk/auth/access", (HttpContext context) =>
        {
            Assert.AreEqual("true", context.Request.Query["forceRefresh"].ToString());
            Assert.AreEqual("access=stored", context.Request.Headers.Cookie.ToString());
            Interlocked.Increment(ref exchanges);
            return Results.Json(new { access_token = "fresh" });
        });
        app.Map("/ws", async context =>
        {
            try
            {
                using var socket = await context.WebSockets.AcceptWebSocketAsync();
                var attempt = Interlocked.Increment(ref connections);
                await SendAsync(socket, new { type = 0, content = "seed" }, cancellation);
                var registration = await ReadAsync(socket, cancellation);
                Assert.AreEqual(2, registration["type"]!.GetValue<int>());
                Assert.AreEqual("PodChat", Nested(registration)["appId"]!.GetValue<string>());
                await SendAsync(socket, new { type = 2, content = "123" }, cancellation);
                var subscription = await ReadAsync(socket, cancellation);
                Assert.AreEqual(1, subscription["type"]!.GetValue<int>());
                Assert.AreEqual("chat-server", Nested(subscription)["name"]!.GetValue<string>());
                await SendAsync(socket, new { type = 1 }, cancellation);
                var profile = await ReadRequestAsync(socket, cancellation);
                Assert.AreEqual(23, profile["type"]!.GetValue<int>());
                if (attempt == 1)
                {
                    Assert.AreEqual("stale", profile["token"]!.GetValue<string>());
                    await RespondAsync(socket, profile, 999, """{"code":21,"message":"not authenticated"}""", cancellation);
                    return;
                }
                Assert.AreEqual("fresh", profile["token"]!.GetValue<string>());
                await RespondAsync(socket, profile, 23, """{"id":42}""", cancellation);
                var first = await ReadRequestAsync(socket, cancellation);
                var second = await ReadRequestAsync(socket, cancellation);
                await RespondAsync(socket, second, 15, second["subjectId"]!.ToString(), cancellation);
                await RespondAsync(socket, first, 15, first["subjectId"]!.ToString(), cancellation);
                var request = await ReadRequestAsync(socket, cancellation);
                Assert.AreEqual(14, request["type"]!.GetValue<int>());
                await SendAsync(socket, new { type = 3, content = new { type = 14, content = "[]" } }, cancellation);
                var heartbeat = await ReadAsync(socket, cancellation);
                Assert.AreEqual("""{"type":0}""", heartbeat.ToJsonString());
                finished.TrySetResult();
            }
            catch (Exception error) { finished.TrySetException(error); }
        });
        await app.StartAsync(cancellation);
        var folder = Path.Combine(Path.GetTempPath(), "talk-socket-" + Guid.NewGuid().ToString("N"));
        try
        {
            var address = app.Urls.Single();
            var settings = new TalkSettings(name => name switch
            {
                "TALK_BASE_URL" => address,
                "TALK_CONFIG_DIR" => folder,
                "TALK_SOCKET" => address.Replace("http://", "ws://") + "/ws",
                _ => null
            });
            var files = new SessionFiles(settings);
            files.SaveCookies([new("access", "stored", "127.0.0.1")]);
            files.SaveToken("stale");
            using var http = new HttpClient();
            await using var session = new ChatSession(settings, new TalkAuth(settings, files, http), files);
            var profile = await session.ProfileAsync(cancellation);
            Assert.AreEqual(42, profile!["id"]!.GetValue<int>());
            var replies = await Task.WhenAll(session.RequestAsync(new(Operation.GetHistory, 10), cancellation),
                session.RequestAsync(new(Operation.GetHistory, 11), cancellation));
            Assert.AreEqual("10", replies[0]!.GetValue<string>());
            Assert.AreEqual("11", replies[1]!.GetValue<string>());
            Assert.IsInstanceOfType<JsonArray>(await session.RequestAsync(new(Operation.GetThreads), cancellation));
            await finished.Task.WaitAsync(cancellation);
            Assert.AreEqual(2, connections);
            Assert.AreEqual(1, exchanges);
        }
        finally
        {
            await app.StopAsync();
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    private static JsonNode Nested(JsonNode frame) => JsonNode.Parse(frame["content"]!.GetValue<string>())!;

    private static async Task<JsonNode> ReadRequestAsync(WebSocket socket, CancellationToken cancellation)
    {
        var frame = await ReadAsync(socket, cancellation);
        Assert.AreEqual(3, frame["type"]!.GetValue<int>());
        var envelope = Nested(frame);
        Assert.AreEqual("chat-server", envelope["peerName"]!.GetValue<string>());
        return Nested(envelope);
    }

    private static async Task<JsonNode> ReadAsync(WebSocket socket, CancellationToken cancellation)
    {
        var buffer = new byte[8192];
        var result = await socket.ReceiveAsync(buffer.AsMemory(), cancellation);
        Assert.IsTrue(result.EndOfMessage);
        return JsonNode.Parse(buffer.AsSpan(0, result.Count))!;
    }

    private static Task RespondAsync(WebSocket socket, JsonNode request, int type, string content, CancellationToken cancellation) =>
        SendAsync(socket, new { type = 3, content = new { type, uniqueId = request["uniqueId"], content } }, cancellation);

    private static Task SendAsync(WebSocket socket, object frame, CancellationToken cancellation) =>
        socket.SendAsync(new ArraySegment<byte>(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(frame)),
            WebSocketMessageType.Text, true, cancellation);
}
