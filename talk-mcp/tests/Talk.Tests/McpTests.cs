using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Talk.Infrastructure;
using Talk.Server;

namespace Talk.Tests;

[TestClass]
public sealed class McpTests
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "talk-mcp-" + Guid.NewGuid().ToString("N"));

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
    }

    private async Task<WebApplication> StartServerAsync(bool allowWrites)
    {
        var settings = new TalkSettings(name => name switch
        {
            "TALK_ALLOW_WRITES" => allowWrites ? "1" : "0",
            "TALK_CONFIG_DIR" => folder,
            "TALK_BASE_URL" => "http://127.0.0.1:1",
            "TALK_SOCKET" => "ws://127.0.0.1:1",
            _ => null
        });
        var app = TalkHost.Build(settings, port: 0);
        try
        {
            await app.StartAsync();
            return app;
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }
    }

    private static Uri Endpoint(WebApplication app) => new(app.Urls.Single() + TalkHost.McpPath);

    private static Task<McpClient> ConnectAsync(WebApplication app) => McpClient.CreateAsync(new HttpClientTransport(new()
    {
        Endpoint = Endpoint(app),
        TransportMode = HttpTransportMode.StreamableHttp
    }));

    private static JsonObject Parse(CallToolResult result) =>
        JsonNode.Parse(result.Content.OfType<TextContentBlock>().Single().Text)!.AsObject();

    [TestMethod]
    public async Task CompactFileLogsExcludeArguments()
    {
        const string privateMessage = "private-content-1234";
        await using (var app = await StartServerAsync(allowWrites: false))
        {
            await using var client = await ConnectAsync(app);
            var result = await client.CallToolAsync("talk_send_message", new Dictionary<string, object?>
            {
                ["threadId"] = 1, ["text"] = privateMessage, ["confirm"] = true
            });
            Assert.AreEqual("write", Parse(result)["blocked"]!.GetValue<string>());
        }
        var file = Directory.GetFiles(Path.Combine(folder, "logs"), "talk-*.clef").Single();
        var lines = await File.ReadAllLinesAsync(file);
        Assert.IsTrue(lines.Length > 0);
        Assert.IsFalse(lines.Any(line => line.Contains(privateMessage, StringComparison.Ordinal)));
        var events = lines.Select(line => JsonNode.Parse(line)!.AsObject()).ToArray();
        Assert.IsTrue(events.Any(entry => entry["ToolName"]?.GetValue<string>() == "talk_send_message"
            && entry.ContainsKey("@t") && entry.ContainsKey("@mt")));
    }

    [TestMethod]
    public async Task EveryWriteRequiresBothKeys()
    {
        await using var readOnlyServer = await StartServerAsync(allowWrites: false);
        await using var writeServer = await StartServerAsync(allowWrites: true);
        await using var disabled = await ConnectAsync(readOnlyServer);
        await using var enabled = await ConnectAsync(writeServer);
        var tools = await disabled.ListToolsAsync();
        Assert.AreEqual(24, tools.Count);
        Assert.AreEqual(8, tools.Count(tool => tool.ProtocolTool.Annotations?.ReadOnlyHint == true));
        var writes = tools.Where(tool => tool.ProtocolTool.InputSchema.GetProperty("properties").TryGetProperty("confirm", out _)).ToArray();
        Assert.AreEqual(15, writes.Length);
        var arguments = new Dictionary<string, object?>
        {
            ["threadId"] = 1, ["messageId"] = 2, ["targetThreadId"] = 3, ["userId"] = 4, ["participantId"] = 5,
            ["text"] = "سلام", ["title"] = "Group", ["username"] = "test", ["reaction"] = 2,
            ["invitees"] = new[] { new { value = "test" } }, ["filePath"] = "unavailable.png",
            ["muted"] = true, ["archived"] = false, ["blocked"] = true
        };
        foreach (var tool in writes)
        {
            arguments["confirm"] = true;
            var blocked = await disabled.CallToolAsync(tool.Name, arguments);
            Assert.IsFalse(blocked.IsError == true, tool.Name);
            Assert.AreEqual("write", Parse(blocked)["blocked"]!.GetValue<string>(), tool.Name);
            arguments.Remove("confirm");
            var unconfirmed = await enabled.CallToolAsync(tool.Name, arguments);
            Assert.IsFalse(unconfirmed.IsError == true, tool.Name);
            var preview = Parse(unconfirmed);
            Assert.AreEqual("confirm", preview["blocked"]!.GetValue<string>(), tool.Name);
            Assert.AreEqual(tool.Name, preview["tool"]!.GetValue<string>());
            Assert.IsNull(preview["args"]!["confirm"]);
            if (tool.Name == "talk_delete_message") Assert.IsFalse(preview["args"]!["forEveryone"]!.GetValue<bool>());
        }
    }

    [TestMethod]
    public async Task InvalidArgumentsAndLargePreviewsAreValidErrorsAndJson()
    {
        await using var app = await StartServerAsync(allowWrites: true);
        await using var client = await ConnectAsync(app);
        foreach (var args in new Dictionary<string, object?>[]
        {
            new() { ["threadId"] = 0, ["text"] = "text" },
            new() { ["threadId"] = 1, ["text"] = "" },
            new() { ["threadId"] = 1, ["text"] = "text", ["confirm"] = "true" }
        })
        {
            var result = await client.CallToolAsync("talk_send_message", args);
            Assert.IsTrue(result.IsError == true);
            Assert.IsFalse(Parse(result)["ok"]!.GetValue<bool>());
        }
        var large = Parse(await client.CallToolAsync("talk_send_message",
            new Dictionary<string, object?> { ["threadId"] = 1, ["text"] = new string('س', 25_000) }));
        Assert.IsTrue(large["truncated"]!.GetValue<bool>());
        Assert.IsTrue(large["preview"]!.GetValue<string>().Length <= 20_000);
    }

    [TestMethod]
    public async Task SkillsExposeVerifiedReferences()
    {
        await using var app = await StartServerAsync(allowWrites: false);
        await using var client = await ConnectAsync(app);
#pragma warning disable MCPEXP001
        Assert.IsTrue(client.ServerCapabilities!.Extensions!.ContainsKey("io.modelcontextprotocol/skills"));
#pragma warning restore MCPEXP001
        var catalog = await client.SendRequestAsync<JsonObject, JsonObject>("skills/list", new());
        var skills = catalog["skills"]!.AsArray();
        Assert.AreEqual(2, skills.Count);
        foreach (var skill in skills)
        {
            var manifest = await client.SendRequestAsync<JsonObject, JsonObject>("skills/get", new() { ["uri"] = skill!["uri"]!.DeepClone() });
            Assert.IsTrue(JsonNode.DeepEquals(skill, manifest["skill"]));
            foreach (var file in skill["resources"]!.AsArray())
            {
                var response = await client.ReadResourceAsync(file!["uri"]!.GetValue<string>());
                var bytes = Encoding.UTF8.GetBytes(response.Contents.OfType<TextResourceContents>().Single().Text);
                Assert.AreEqual(file["size"]!.GetValue<int>(), bytes.Length);
                Assert.AreEqual(file["digest"]!.GetValue<string>(), "sha256:" + Convert.ToHexStringLower(SHA256.HashData(bytes)));
            }
        }
        var directory = await client.SendRequestAsync<JsonObject, JsonObject>("resources/directory/read", new() { ["uri"] = "skill://talk/references/" });
        Assert.AreEqual("api.md", directory["resources"]![0]!["name"]!.GetValue<string>());
    }

    [TestMethod]
    public async Task RejectsNonLocalHostAndCrossOriginRequests()
    {
        await using var app = await StartServerAsync(allowWrites: false);
        using var client = new HttpClient();

        using var otherHost = new HttpRequestMessage(HttpMethod.Post, Endpoint(app));
        otherHost.Headers.Host = "example.test";
        using var hostResponse = await client.SendAsync(otherHost);
        Assert.AreEqual(HttpStatusCode.Forbidden, hostResponse.StatusCode);

        using var otherOrigin = new HttpRequestMessage(HttpMethod.Post, Endpoint(app));
        otherOrigin.Headers.Add("Origin", "https://example.test");
        using var originResponse = await client.SendAsync(otherOrigin);
        Assert.AreEqual(HttpStatusCode.Forbidden, originResponse.StatusCode);
    }
}
