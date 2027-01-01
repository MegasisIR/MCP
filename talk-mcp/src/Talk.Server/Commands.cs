using System.Text.Json;
using System.Text.Json.Nodes;
using Talk.Core;
using Talk.Infrastructure;

namespace Talk.Server;

internal sealed class Commands(TalkSettings settings, ChromeLogin login, TalkAuth auth, ConversationService conversations,
    IConfiguration configuration)
{
    public async Task<int> RunAsync(string[] args, CancellationToken cancellationToken)
    {
        switch (args)
        {
            case ["login"]:
                await login.RunAsync(cancellationToken);
                return 0;
            case ["status"]:
                var status = JsonSerializer.SerializeToNode(await auth.StatusAsync(cancellationToken))!;
                Console.WriteLine(status.ToJsonString(new() { WriteIndented = true }));
                if (status["ok"]?.GetValue<bool>() != true) return 1;
                var profile = JsonSerializer.SerializeToNode(await conversations.MeAsync(cancellationToken))?["me"];
                Console.WriteLine($"Connected as: {profile?["name"]} (chat id {profile?["id"]}, username {profile?["username"]})");
                var result = await conversations.ThreadsAsync(5, 0, false, null, cancellationToken);
                var threads = JsonSerializer.SerializeToNode(result)!["threads"]!.AsArray();
                foreach (var thread in threads.OfType<JsonObject>())
                    Console.WriteLine($" - {thread["id"]} {thread["title"]} ({(thread["group"]?.GetValue<bool>() == true ? "group" : "direct")})");
                return 0;
            case ["smoke"] or ["smoke", "--live"]:
                var endpoint = new Uri($"http://127.0.0.1:{TalkHost.GetPort(configuration)}{TalkHost.McpPath}");
                return await SmokeCheck.RunAsync(endpoint, args.Length == 2, cancellationToken);
            case ["capture"] or ["capture", _]:
                await TrafficCapture.RunAsync(args.Length == 2 ? args[1] : settings.BaseUrl, cancellationToken);
                return 0;
            default:
                Console.Error.WriteLine("Usage: Talk.Server [serve|login|status|smoke [--live]|capture [url]]");
                return 2;
        }
    }
}
