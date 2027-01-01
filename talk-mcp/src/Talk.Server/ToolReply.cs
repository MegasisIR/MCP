using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using Talk.Infrastructure;

namespace Talk.Server;

internal static class ToolReply
{
    private const int MaxText = 20_000;
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, WriteIndented = true, IndentSize = 1
    };

    public static CallToolResult Success(object result)
    {
        var data = JsonSerializer.SerializeToNode(result, Options)!.AsObject();
        data["ok"] = true;
        return Render(data);
    }

    public static CallToolResult Error(string message)
    {
        var data = new JsonObject { ["ok"] = false, ["error"] = message };
        if (new[] { "session", "cookie", "login", "401", "token", "not authenticated" }
            .Any(word => message.Contains(word, StringComparison.OrdinalIgnoreCase)))
            data["hint"] = $"Ask the user to run `{TalkAuth.LoginCommand}` in the project directory, then retry.";
        return Render(data);
    }

    public static CallToolResult Render(JsonObject data)
    {
        var text = data.ToJsonString(Options);
        var failed = data["ok"]?.GetValue<bool>() == false && !data.ContainsKey("blocked");
        if (text.Length > MaxText)
        {
            var limit = char.IsHighSurrogate(text[MaxText - 1]) ? MaxText - 1 : MaxText;
            text = JsonSerializer.Serialize(new
            {
                ok = data["ok"], truncated = true, totalChars = text.Length, preview = text[..limit]
            }, Options);
        }
        return new CallToolResult { Content = [new TextContentBlock { Text = text }], IsError = failed ? true : null };
    }
}
