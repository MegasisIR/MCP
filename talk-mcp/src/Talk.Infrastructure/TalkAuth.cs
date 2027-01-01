using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Talk.Core;

namespace Talk.Infrastructure;

public sealed record Endpoints(string? SocketAddress = null, string? PodSpaceUrl = null);

public sealed class TalkAuth(TalkSettings settings, SessionFiles files, HttpClient http)
{
    public const string LoginCommand = "dotnet run --project src/Talk.Server -- login";
    private readonly SemaphoreSlim tokenLock = new(1, 1);

    public async Task<string> GetTokenAsync(CancellationToken cancellationToken, bool refresh = false)
    {
        if (settings.EnvironmentToken is { Length: > 0 } token) return token;
        await tokenLock.WaitAsync(cancellationToken);
        try
        {
            if (!refresh && files.ReadToken() is { } cached) return cached;
            if (refresh) files.ClearToken();
            return await ExchangeAsync(files.ReadCookies(), cancellationToken);
        }
        finally { tokenLock.Release(); }
    }

    public async Task<string> ExchangeAsync(StoredCookie[] cookies, CancellationToken cancellationToken)
    {
        var cookie = SessionFiles.CookieHeader(cookies);
        if (cookie.Length == 0)
            throw new TalkException($"No saved Talk session. Run `{LoginCommand}` once to sign in (cookies go to {settings.CookieFile}).");

        using var request = new HttpRequestMessage(HttpMethod.Get, $"{settings.BaseUrl}/api/talk/auth/access?forceRefresh=true");
        request.Headers.Add("Cookie", cookie);
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.UserAgent.ParseAdd("mcp-talk/0.1");
        using var response = await http.SendAsync(request, cancellationToken);
        var status = (int)response.StatusCode;
        if (!response.IsSuccessStatusCode)
            throw new TalkException($"Token endpoint returned {status}. Run `{LoginCommand}` to sign in again.", status);
        try
        {
            var body = await JsonNode.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            if (body is JsonObject obj && obj["access_token"] is JsonValue value &&
                value.TryGetValue<string>(out var token) && !string.IsNullOrWhiteSpace(token))
            {
                files.SaveToken(token);
                return token;
            }
        }
        catch (JsonException) { }
        throw new TalkException($"Token endpoint returned {status} without a valid token. Run `{LoginCommand}`.", status);
    }

    public async Task<Endpoints> DiscoverAsync(string token, CancellationToken cancellationToken)
    {
        var origins = settings.BaseUrl == TalkSettings.DefaultBaseUrl
            ? new[] { settings.BaseUrl, TalkSettings.BackupApi } : new[] { settings.BaseUrl };
        foreach (var origin in origins)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, $"{origin}/api/talk/auth/configs?platform=WEB");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                request.Headers.Accept.ParseAdd("application/json");
                using var response = await http.SendAsync(request, cancellationToken);
                if (!response.IsSuccessStatusCode) continue;
                var body = await JsonNode.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
                if (body is JsonObject obj && obj["result"] is JsonObject result &&
                    result["socketAddress"]?.GetValue<string>() is { Length: > 0 } address)
                    return new(address, result["podSpaceUrl"]?.GetValue<string>());
            }
            catch (Exception error) when (!cancellationToken.IsCancellationRequested &&
                error is HttpRequestException or JsonException or InvalidOperationException or OperationCanceledException) { }
        }
        return new();
    }

    public async Task<object> StatusAsync(CancellationToken cancellationToken)
    {
        var source = !string.IsNullOrEmpty(settings.EnvironmentToken) ? "env TALK_TOKEN" :
            files.ReadToken() != null ? "cached token" : "session cookies";
        string? token = null;
        string? error = null;
        try { token = await GetTokenAsync(cancellationToken); }
        catch (Exception failure) when (!cancellationToken.IsCancellationRequested)
        {
            error = failure is TalkException ? failure.Message : "Could not retrieve a Talk session token.";
        }
        var dot = token?.IndexOf('.') ?? -1;
        return new
        {
            ok = token != null, baseUrl = settings.BaseUrl, configFile = settings.ConfigFile,
            cookieFile = settings.CookieFile, savedCookies = files.ReadCookies().Length, tokenSource = source,
            token = token == null ? null : new { length = token.Length, issuer = dot < 0 ? null : token[(dot + 1)..] },
            error, hint = $"If ok is false or the socket fails with an auth error, ask the user to run `{LoginCommand}`."
        };
    }
}
