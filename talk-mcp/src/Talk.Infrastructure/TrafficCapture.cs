using System.Text.Json;
using Microsoft.Playwright;

namespace Talk.Infrastructure;

public static class TrafficCapture
{
    private static readonly HashSet<string> CapturedTypes = ["xhr", "fetch", "document", "websocket"];

    public static async Task RunAsync(string url, CancellationToken cancellationToken)
    {
        var folder = Path.GetFullPath("captures");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"req-{DateTime.UtcNow:yyyy-MM-ddTHH-mm-ss-fff}.jsonl");
        var writeLock = new object();
        void Write(object record)
        {
            lock (writeLock) File.AppendAllText(path, JsonSerializer.Serialize(record) + Environment.NewLine);
        }

        using var playwright = await Playwright.CreateAsync();
        await using var context = await playwright.Chromium.LaunchPersistentContextAsync(Path.GetFullPath(".profile"), new()
        {
            Channel = "chrome", Headless = false, ViewportSize = ViewportSize.NoViewport,
            Args = ["--no-first-run", "--no-default-browser-check", "--disable-features=Translate", "--lang=fa-IR"]
        });
        context.Request += async (_, request) =>
        {
            if (!CapturedTypes.Contains(request.ResourceType)) return;
            var timestamp = DateTime.UtcNow;
            var safeUrl = CaptureRedaction.Url(request.Url);
            try
            {
                var response = await request.ResponseAsync();
                if (CaptureRedaction.IsSso(request.Url))
                {
                    Write(new { t = timestamp, kind = "req", url = safeUrl, status = response?.Status, redacted = "sso" });
                    return;
                }
                var headers = await request.AllHeadersAsync();
                var responseHeaders = response == null ? null : await response.AllHeadersAsync();
                var contentType = responseHeaders?.GetValueOrDefault("content-type") ?? "";
                var readable = new[] { "json", "text", "javascript", "xml", "x-www-form-urlencoded", "graphql" }
                    .Any(type => contentType.Contains(type, StringComparison.OrdinalIgnoreCase));
                var body = request.PostData;
                var responseBody = readable && response != null ? await response.TextAsync() : null;
                Write(new
                {
                    t = timestamp, kind = "req", type = request.ResourceType, method = request.Method, url = safeUrl,
                    headers = CaptureRedaction.Headers(headers), body = SafeBody(body, 200_000),
                    status = response?.Status, resHeaders = responseHeaders == null ? null : CaptureRedaction.Headers(responseHeaders),
                    resBody = SafeBody(responseBody, 300_000)
                });
            }
            catch (Exception error) { Write(new { t = timestamp, kind = "req", url = safeUrl, err = error.GetType().Name }); }
        };

        void Attach(IPage page) => page.WebSocket += (_, socket) =>
        {
            var safeUrl = CaptureRedaction.Url(socket.Url);
            Write(new { t = DateTime.UtcNow, kind = "ws-open", url = safeUrl });
            if (CaptureRedaction.IsSso(socket.Url)) return;
            socket.FrameSent += (_, frame) => Write(new { t = DateTime.UtcNow, kind = "ws-sent", url = safeUrl, payload = SafeBody(frame.Text, 20_000) });
            socket.FrameReceived += (_, frame) => Write(new { t = DateTime.UtcNow, kind = "ws-recv", url = safeUrl, payload = SafeBody(frame.Text, 20_000) });
        };
        context.Page += (_, page) => Attach(page);
        foreach (var page in context.Pages) Attach(page);
        var first = context.Pages.FirstOrDefault() ?? await context.NewPageAsync();
        Console.WriteLine($"CAPTURE_FILE={path}");
        if (url != "about:blank") await first.GotoAsync(url, new() { WaitUntil = WaitUntilState.DOMContentLoaded });
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Close += (_, _) => closed.TrySetResult();
        await closed.Task.WaitAsync(cancellationToken);
    }

    private static string? SafeBody(string? value, int limit)
    {
        if (value == null) return null;
        var safe = CaptureRedaction.Body(value);
        return safe.Length <= limit ? safe : safe[..limit];
    }
}
