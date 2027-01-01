using System.Text.Json;
using System.Text.Json.Nodes;

namespace Talk.Infrastructure;

public sealed class TalkSettings
{
    public const string DefaultBaseUrl = "https://talk.pod.ir";
    public const string DefaultSocket = "wss://msg1.pod.ir/ws";
    public const string DefaultPodSpace = "https://podspace.pod.ir";
    public const string BackupApi = "https://talkback2.pod.ir";

    public string DirectoryPath { get; }
    public string ConfigFile => Path.Combine(DirectoryPath, "config.json");
    public string CookieFile => Path.Combine(DirectoryPath, "cookies.json");
    public string TokenFile => Path.Combine(DirectoryPath, "token");
    public string BaseUrl { get; }
    public string ProfileDir { get; }
    public string? SocketAddress { get; }
    internal string? EnvironmentToken { get; }
    public bool AllowWrites { get; }

    public TalkSettings() : this(Environment.GetEnvironmentVariable) { }

    public TalkSettings(Func<string, string?> environment)
    {
        string? Env(string name) => environment(name) is { Length: > 0 } value ? value : null;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string Expand(string path) => path.StartsWith("~/", StringComparison.Ordinal) ? Path.Combine(home, path[2..]) : path;
        DirectoryPath = Expand(Env("TALK_CONFIG_DIR") ?? Path.Combine(home, ".config", "mcp-talk"));
        JsonObject? config = null;
        try { config = JsonNode.Parse(File.ReadAllText(ConfigFile)) as JsonObject; }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException) { }
        string? Setting(string name) => config?[name] is JsonValue field && field.TryGetValue<string>(out var value)
            && value.Length > 0 ? value : null;

        BaseUrl = (Env("TALK_BASE_URL") ?? Setting("baseUrl") ?? DefaultBaseUrl).Trim().TrimEnd('/');
        ProfileDir = Expand(Env("TALK_PROFILE_DIR") ?? Setting("profileDir") ?? Path.Combine(DirectoryPath, "profile"));
        SocketAddress = Env("TALK_SOCKET") ?? Setting("socketAddress");
        EnvironmentToken = Env("TALK_TOKEN")?.Trim();
        AllowWrites = Env("TALK_ALLOW_WRITES") == "1";
    }
}
