using System.Net;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Talk.Core;
using Talk.Infrastructure;

[assembly: Parallelize(Scope = ExecutionScope.ClassLevel)]

namespace Talk.Tests;

[TestClass]
public sealed class SessionTests
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "talk-tests-" + Guid.NewGuid().ToString("N"));

    private TalkSettings Settings(string? token = null) => new(name => name switch
    {
        "TALK_CONFIG_DIR" => folder,
        "TALK_BASE_URL" => "http://127.0.0.1:1/",
        "TALK_TOKEN" => token,
        _ => null
    });

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
    }

    [TestMethod]
    public void ConfigurationOverridesAndPrivateSessionFiles()
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "config.json"), """{"baseUrl":"https://unused.invalid","socketAddress":"ws://localhost","profileDir":"custom"}""");
        var settings = Settings();
        Assert.AreEqual("http://127.0.0.1:1", settings.BaseUrl);
        Assert.AreEqual("ws://localhost", settings.SocketAddress);
        Assert.AreEqual("custom", settings.ProfileDir);
        var files = new SessionFiles(settings);
        files.SaveCookies([new("access", "abc", "talk.pod.ir"), new("empty", "", "talk.pod.ir")]);
        Assert.AreEqual("access=abc", SessionFiles.CookieHeader(files.ReadCookies()));
        files.SaveToken("cached");
        Assert.AreEqual("cached", files.ReadToken());
        if (!OperatingSystem.IsWindows())
        {
            const UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            Assert.AreEqual(mode | UnixFileMode.UserExecute, File.GetUnixFileMode(folder));
            Assert.AreEqual(mode, File.GetUnixFileMode(settings.CookieFile));
            Assert.AreEqual(mode, File.GetUnixFileMode(settings.TokenFile));
        }
        files.ClearToken();
        files.ClearToken();
        Assert.IsNull(files.ReadToken());
    }

    [TestMethod]
    public async Task TokenExchangeUsesForceRefreshAndCachedToken()
    {
        var settings = Settings();
        var files = new SessionFiles(settings);
        files.SaveCookies([new("access", "cookie-value", "talk.pod.ir")]);
        var handler = new StubHandler(request =>
        {
            Assert.AreEqual(HttpMethod.Get, request.Method);
            Assert.AreEqual("/api/talk/auth/access?forceRefresh=true", request.RequestUri!.PathAndQuery);
            Assert.AreEqual("access=cookie-value", request.Headers.GetValues("Cookie").Single());
            return new HttpResponseMessage { Content = new StringContent("""{"access_token":"minted"}""") };
        });
        using var http = new HttpClient(handler);
        var auth = new TalkAuth(settings, files, http);
        Assert.AreEqual("minted", await auth.GetTokenAsync(CancellationToken.None));
        Assert.AreEqual("minted", await auth.GetTokenAsync(CancellationToken.None));
        Assert.AreEqual(1, handler.Count);
        Assert.AreEqual("minted", files.ReadToken());
        await auth.GetTokenAsync(CancellationToken.None, true);
        Assert.AreEqual(2, handler.Count);
        var env = new TalkAuth(Settings("env-value"), files, http);
        Assert.AreEqual("env-value", await env.GetTokenAsync(CancellationToken.None, true));
        Assert.AreEqual("minted", files.ReadToken());
        Assert.AreEqual(2, handler.Count);
        var status = JsonSerializer.Serialize(await env.StatusAsync(CancellationToken.None));
        Assert.IsFalse(status.Contains("env-value", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task ExpiredSessionDoesNotExposeResponseBody()
    {
        var settings = Settings();
        var files = new SessionFiles(settings);
        using var http = new HttpClient(new StubHandler(request => new HttpResponseMessage(HttpStatusCode.Unauthorized)
            { Content = new StringContent("secret response") }));
        var auth = new TalkAuth(settings, files, http);
        var missing = await Assert.ThrowsExactlyAsync<TalkException>(() => auth.GetTokenAsync(CancellationToken.None));
        StringAssert.Contains(missing.Message, "login");
        files.SaveCookies([new("access", "stale", "talk.pod.ir")]);
        var expired = await Assert.ThrowsExactlyAsync<TalkException>(() => auth.GetTokenAsync(CancellationToken.None));
        Assert.AreEqual(401, expired.Code);
        StringAssert.Contains(expired.Message, "login");
        Assert.IsFalse(expired.Message.Contains("secret response", StringComparison.Ordinal));
        Assert.IsNull(files.ReadToken());
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        public int Count { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Count++;
            return Task.FromResult(handler(request));
        }
    }
}
