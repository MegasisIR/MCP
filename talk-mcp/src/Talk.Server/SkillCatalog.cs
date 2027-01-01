using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Talk.Infrastructure;

namespace Talk.Server;

internal sealed class SkillCatalog
{
    private const string Extension = "io.modelcontextprotocol/skills";
    private const string Root = "skill://";
    private sealed record SkillFile(string Uri, string Text, int Size, string Digest);
    private readonly Dictionary<string, SkillFile> files = new(StringComparer.Ordinal);
    private readonly Dictionary<string, object> skills = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<object>> directories = new(StringComparer.Ordinal);
    private readonly McpServerResourceCollection resources = new();

    public SkillCatalog(string folder)
    {
        directories[Root] = [];
        foreach (var directory in Directory.GetDirectories(folder).Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(directory);
            var prefix = Root + name + "/";
            directories[Root].Add(new { name, uri = prefix, mimeType = "inode/directory" });
            directories[prefix] = [];
            var entries = new List<object>();
            foreach (var path in Directory.GetFiles(directory, "*.md", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                var relative = Path.GetRelativePath(directory, path).Replace('\\', '/');
                var uri = prefix + relative;
                var text = File.ReadAllText(path).Replace("npm run login", TalkAuth.LoginCommand);
                var bytes = Encoding.UTF8.GetBytes(text);
                var digest = "sha256:" + Convert.ToHexStringLower(SHA256.HashData(bytes));
                files[uri] = new(uri, text, bytes.Length, digest);
                entries.Add(new { uri, digest, size = bytes.Length });
                var parent = uri[..(uri.LastIndexOf('/') + 1)];
                if (!directories.ContainsKey(parent))
                {
                    directories[parent] = [];
                    directories[prefix].Add(new { name = "references", uri = parent, mimeType = "inode/directory" });
                }
                directories[parent].Add(new { name = Path.GetFileName(path), uri, size = bytes.Length, mimeType = "text/markdown" });
            }
            var manifest = files[prefix + "SKILL.md"];
            var description = manifest.Text.Split('\n').First(line => line.StartsWith("description: ", StringComparison.Ordinal))[13..].Trim();
            skills[manifest.Uri] = new { uri = manifest.Uri, frontmatter = new { name, description }, resources = entries };
            resources.Add(McpServerResource.Create(() => manifest.Text, new McpServerResourceCreateOptions
            {
                Name = name, Description = description, UriTemplate = manifest.Uri, MimeType = "text/markdown"
            }));
        }
        resources.Add(McpServerResource.Create((string path) => Read(Root + path), new McpServerResourceCreateOptions
        {
            Name = Extension, UriTemplate = "skill://{+path}", MimeType = "text/markdown"
        }));
    }

    private string Read(string uri) => files.TryGetValue(uri, out var file) ? file.Text : throw Missing();

    public void Configure(McpServerOptions options)
    {
        options.ResourceCollection = resources;
#pragma warning disable MCPEXP001
        options.Capabilities = new ServerCapabilities
        {
            Extensions = new Dictionary<string, object> { [Extension] = new JsonObject { ["directoryRead"] = true } }
        };
#pragma warning restore MCPEXP001
        options.Filters.Message.IncomingFilters.Add(next => (context, cancellationToken) =>
        {
            if (context.JsonRpcMessage is not JsonRpcRequest request ||
                request.Method is not ("skills/list" or "skills/get" or "resources/directory/read"))
                return next(context, cancellationToken);

            return context.Server.SendMessageAsync(Handle(request), cancellationToken);
        });
    }

    private JsonRpcMessage Handle(JsonRpcRequest request)
    {
        var uri = request.Params is JsonObject parameters && parameters["uri"] is JsonValue value &&
            value.TryGetValue<string>(out var address) ? address : "";
        object? result = request.Method switch
        {
            "skills/list" => new { skills = skills.Values },
            "skills/get" when skills.TryGetValue(uri, out var skill) => new { skill },
            "resources/directory/read" when directories.TryGetValue(uri, out var items) => new { resources = items },
            _ => null
        };
        return result is null
            ? new JsonRpcError
            {
                Id = request.Id,
                Error = new JsonRpcErrorDetail { Code = (int)McpErrorCode.InvalidParams, Message = "Unknown skill or resource URI." }
            }
            : new JsonRpcResponse { Id = request.Id, Result = JsonSerializer.SerializeToNode(result) };
    }

    private static McpProtocolException Missing() => new("Unknown skill or resource URI.", McpErrorCode.InvalidParams);
}
