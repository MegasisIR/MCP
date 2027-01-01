using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Talk.Core;

namespace Talk.Infrastructure;

public static class ChatWire
{
    public static string Registration(string deviceId) =>
        JsonSerializer.Serialize(new { type = 2, content = JsonSerializer.Serialize(new
        {
            appId = "PodChat", deviceId, renew = true, refresh = false
        }) });

    public static string Subscribe() =>
        JsonSerializer.Serialize(new { type = 1, content = JsonSerializer.Serialize(new { name = "chat-server" }) });

    public static string Encode(ChatRequest request, string id, string token)
    {
        var inner = new JsonObject
        {
            ["type"] = (int)request.Type,
            ["uniqueId"] = request.Type == Operation.ForwardMessage ? JsonSerializer.Serialize(new[] { id }) : id,
            ["token"] = token, ["tokenIssuer"] = 1, ["agentName"] = "mcp-talk",
            ["agentVersion"] = "0.1.0", ["typeCode"] = "default", ["ownerId"] = 1
        };
        if (request.SubjectId.HasValue) inner["subjectId"] = request.SubjectId.Value;
        if (request.Content != null) inner["content"] = request.Content;
        if (request.Metadata != null) inner["metadata"] = request.Metadata;
        if (request.MessageType is { } messageType)
            inner["messageType"] = request.Type == Operation.EditMessage
                ? JsonValue.Create((int)messageType) : JsonValue.Create(((int)messageType).ToString(CultureInfo.InvariantCulture));
        var content = JsonSerializer.Serialize(new { peerName = "chat-server", content = inner.ToJsonString() });
        return JsonSerializer.Serialize(new { type = (int)Operation.Sent, uniqueId = id, content });
    }

    public static JsonNode? ParseMaybeJson(JsonNode? input)
    {
        if (input is not JsonValue value || !value.TryGetValue<string>(out var text)) return input;
        if (text.TrimStart() is not (['{', ..] or ['[', ..])) return input;
        try { return JsonNode.Parse(text); }
        catch (JsonException) { return input; }
    }

    internal static int? Number(JsonNode? value) =>
        value is JsonValue field && field.TryGetValue<int>(out var number) ? number : null;

    internal static string? CorrelationId(JsonNode? input)
    {
        var value = ParseMaybeJson(input);
        if (value is JsonArray array) value = array.FirstOrDefault();
        return value is JsonValue field && field.TryGetValue<string>(out var id) && id.Length > 0 ? id : null;
    }
}
