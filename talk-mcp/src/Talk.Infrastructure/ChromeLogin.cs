using Microsoft.Playwright;
using Talk.Core;

namespace Talk.Infrastructure;

public sealed class ChromeLogin(TalkSettings settings, SessionFiles files, TalkAuth auth)
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var context = await playwright.Chromium.LaunchPersistentContextAsync(settings.ProfileDir, new()
        {
            Channel = "chrome", Headless = false, ViewportSize = ViewportSize.NoViewport,
            Args = ["--no-first-run", "--no-default-browser-check", "--lang=fa-IR"]
        });
        var page = context.Pages.FirstOrDefault() ?? await context.NewPageAsync();
        await page.GotoAsync(settings.BaseUrl + "/", new() { WaitUntil = WaitUntilState.DOMContentLoaded });
        Console.WriteLine($"Sign in to {settings.BaseUrl} in Chrome. The window closes once the session is verified.");
        var domain = new Uri(settings.BaseUrl).Host;
        var original = files.ReadCookies();
        var deadline = DateTimeOffset.UtcNow.AddMinutes(10);
        var lastError = "No session cookie present yet.";
        while (DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);
            var cookies = (await context.CookiesAsync())
                .Where(cookie => cookie.Domain.TrimStart('.').Equals(domain, StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrEmpty(cookie.Value))
                .Select(cookie => new StoredCookie(cookie.Name, cookie.Value, cookie.Domain, cookie.Path, cookie.Expires))
                .ToArray();
            if (cookies.Length == 0) continue;
            try { await auth.ExchangeAsync(cookies, cancellationToken); }
            catch (TalkException error) { lastError = error.Message; continue; }
            files.SaveCookies(cookies);
            if (cookies.All(cookie => original.Any(old => old.Name == cookie.Name && old.Value == cookie.Value)))
                Console.WriteLine("The existing session is still valid.");
            Console.WriteLine($"Signed in. Saved {cookies.Length} cookies to {settings.CookieFile}.");
            return;
        }
        throw new TalkException($"Sign-in did not complete: {lastError}");
    }
}
