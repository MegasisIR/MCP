using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Talk.Core;
using Talk.Infrastructure;

namespace Talk.Server;

internal sealed class TalkTool(Tool definition, TalkSettings settings, ILogger<TalkTool> logger,
    Func<ToolArguments, CancellationToken, Task<object>> action) : McpServerTool
{
    public override Tool ProtocolTool => definition;
    public override IReadOnlyList<object> Metadata => [];

    public override async ValueTask<CallToolResult> InvokeAsync(RequestContext<CallToolRequestParams> request,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Invoking {ToolName}", definition.Name);
        try
        {
            var input = ToolArguments.Parse(definition.InputSchema, request.Params?.Arguments);
            if (definition.InputSchema.GetProperty("properties").TryGetProperty("confirm", out _))
            {
                if (definition.Name == "talk_delete_message") input.Values["forEveryone"] ??= false;
                var confirmed = input.Flag("confirm");
                input.Values.Remove("confirm");
                if (!settings.AllowWrites || !confirmed) return Block(input.Values);
            }
            var result = await action(input, cancellationToken);
            return definition.Name == "talk_auth_status"
                ? ToolReply.Render(JsonSerializer.SerializeToNode(result)!.AsObject())
                : ToolReply.Success(result);
        }
        catch (TalkException error)
        {
            logger.LogWarning("Tool {ToolName} failed with Talk code {Code}", definition.Name, error.Code);
            return ToolReply.Error(error.Message);
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Tool {ToolName} failed with {ErrorType}", definition.Name, error.GetType().Name);
            return ToolReply.Error(error is HttpRequestException ? "Cannot reach the Talk service." : "Talk request failed.");
        }
    }

    private CallToolResult Block(JsonObject arguments) => ToolReply.Render(new JsonObject
    {
        ["ok"] = false, ["blocked"] = settings.AllowWrites ? "confirm" : "write",
        ["tool"] = definition.Name, ["args"] = arguments,
        ["hint"] = settings.AllowWrites
            ? "Show the user precisely what this will do and to whom, then call again with confirm:true."
            : "Writes are disabled. The user must set TALK_ALLOW_WRITES=1 for this server, then confirm the exact change."
    });
}
