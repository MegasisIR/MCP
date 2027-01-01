using System.Text.Json.Nodes;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Talk.Server;

internal static class SmokeCheck
{
    public static async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var passed = true;
        void Check(string label, bool success)
        {
            Console.WriteLine($"{(success ? "ok" : "FAIL")} {label}");
            passed &= success;
        }

        await using var client = await ConnectAsync(false, cancellationToken);
        var tools = await client.ListToolsAsync(cancellationToken: cancellationToken);
        Check("24 tools", tools.Count == 24);
        Check("8 read tools", tools.Count(tool => tool.ProtocolTool.Annotations?.ReadOnlyHint == true) == 8);
        var skills = await client.SendRequestAsync<JsonObject, JsonObject>("skills/list", new(), cancellationToken: cancellationToken);
        var names = skills["skills"]!.AsArray().Select(skill => skill?["frontmatter"]?["name"]?.GetValue<string>());
        Check("skills", names.Contains("talk") && names.Contains("persian-message"));

        var status = await CallAsync(client, "talk_auth_status", null, cancellationToken);
        Check("auth status", status["ok"]?.GetValue<bool>() == true);
        var profile = await CallAsync(client, "talk_me", null, cancellationToken);
        Check("socket handshake", profile["ok"]?.GetValue<bool>() == true);
        var threads = await CallAsync(client, "talk_threads", new() { ["count"] = 5 }, cancellationToken);
        var list = threads["threads"] as JsonArray;
        Check("thread list", list != null);
        if (list?.FirstOrDefault()?["id"] is JsonNode threadId)
        {
            var history = await CallAsync(client, "talk_history", new() { ["threadId"] = threadId, ["count"] = 3 }, cancellationToken);
            Check("history", history["messages"] is JsonArray);
        }

        var arguments = new Dictionary<string, object?> { ["threadId"] = 1, ["text"] = "smoke test — must not send", ["confirm"] = true };
        var blocked = await CallAsync(client, "talk_send_message", arguments, cancellationToken);
        Check("writes disabled", blocked["blocked"]?.GetValue<string>() == "write");
        await using var gated = await ConnectAsync(true, cancellationToken);
        arguments.Remove("confirm");
        var unconfirmed = await CallAsync(gated, "talk_send_message", arguments, cancellationToken);
        Check("confirmation required", unconfirmed["blocked"]?.GetValue<string>() == "confirm");
        Check("same tool list", (await gated.ListToolsAsync(cancellationToken: cancellationToken)).Count == tools.Count);
        return passed ? 0 : 1;
    }

    private static Task<McpClient> ConnectAsync(bool writes, CancellationToken cancellationToken) =>
        McpClient.CreateAsync(new StdioClientTransport(new()
        {
            Command = "dotnet", Arguments = [typeof(Program).Assembly.Location],
            EnvironmentVariables = ChildEnvironment(writes)
        }), cancellationToken: cancellationToken);

    private static Dictionary<string, string?> ChildEnvironment(bool writes)
    {
        var environment = new Dictionary<string, string?> { ["TALK_ALLOW_WRITES"] = writes ? "1" : "0" };
        foreach (var name in new[] { "TALK_CONFIG_DIR", "TALK_BASE_URL", "TALK_PROFILE_DIR", "TALK_SOCKET", "TALK_TOKEN" })
            environment[name] = Environment.GetEnvironmentVariable(name);
        return environment;
    }

    private static async Task<JsonObject> CallAsync(McpClient client, string name, Dictionary<string, object?>? arguments,
        CancellationToken cancellationToken)
    {
        var result = await client.CallToolAsync(name, arguments, cancellationToken: cancellationToken);
        return JsonNode.Parse(result.Content.OfType<TextContentBlock>().Single().Text)!.AsObject();
    }
}
