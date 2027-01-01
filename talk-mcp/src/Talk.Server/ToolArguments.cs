using System.Text.Json;
using System.Text.Json.Nodes;
using Talk.Core;

namespace Talk.Server;

internal sealed class ToolArguments(JsonObject values)
{
    public JsonObject Values => values;
    public string? Text(string key) => values[key]?.GetValue<string>();
    public long? Number(string key) => values[key]?.GetValue<long>();
    public int Count(int fallback) => (int)(Number("count") ?? fallback);
    public int Size => (int)(Number("size") ?? 20);
    public long Offset => Number("offset") ?? 0;
    public long ThreadId => Number("threadId")!.Value;
    public long MessageId => Number("messageId")!.Value;
    public bool Flag(string key) => values[key]?.GetValue<bool>() ?? false;
    public T EnumValue<T>(string key, T fallback) where T : struct, Enum =>
        Text(key) is { } text ? Enum.Parse<T>(text) : fallback;

    public Invitee[] Invitees => values["invitees"]!.AsArray().Select(item =>
    {
        var entry = new ToolArguments(item!.AsObject());
        return new Invitee(entry.Text("value")!, entry.EnumValue("idType", InviteeIdType.USERNAME));
    }).ToArray();

    public static ToolArguments Parse(JsonElement schema, IDictionary<string, JsonElement>? arguments)
    {
        var input = JsonSerializer.SerializeToElement(arguments ?? new Dictionary<string, JsonElement>());
        return new ToolArguments(ReadObject(schema, input, "arguments"));
    }

    private static JsonObject ReadObject(JsonElement schema, JsonElement input, string path)
    {
        if (input.ValueKind != JsonValueKind.Object) throw Invalid(path);
        var result = new JsonObject();
        if (schema.TryGetProperty("required", out var required))
            foreach (var field in required.EnumerateArray())
                if (!input.TryGetProperty(field.GetString()!, out _)) throw Invalid(field.GetString()!);

        foreach (var field in schema.GetProperty("properties").EnumerateObject())
            if (input.TryGetProperty(field.Name, out var value))
                result[field.Name] = ReadValue(field.Value, value, field.Name);
        return result;
    }

    private static JsonNode ReadValue(JsonElement schema, JsonElement value, string key)
    {
        switch (schema.GetProperty("type").GetString())
        {
            case "integer" when value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number):
                if (number != decimal.Truncate(number) || (schema.TryGetProperty("minimum", out var minimum) ? number < minimum.GetInt64() : number <= schema.GetProperty("exclusiveMinimum").GetInt64())
                    || number > schema.GetProperty("maximum").GetInt64()) throw Invalid(key);
                return JsonValue.Create((long)number);
            case "string" when value.ValueKind == JsonValueKind.String:
                var text = value.GetString()!;
                if (schema.TryGetProperty("minLength", out var min) && text.Length < min.GetInt32()) throw Invalid(key);
                if (schema.TryGetProperty("enum", out var choices) &&
                    !choices.EnumerateArray().Any(choice => choice.GetString() == text)) throw Invalid(key);
                return JsonValue.Create(text);
            case "boolean" when value.ValueKind is JsonValueKind.True or JsonValueKind.False:
                return JsonValue.Create(value.GetBoolean());
            case "array" when value.ValueKind == JsonValueKind.Array:
                if (value.GetArrayLength() < schema.GetProperty("minItems").GetInt32()) throw Invalid(key);
                var items = new JsonArray();
                foreach (var entry in value.EnumerateArray()) items.Add(ReadObject(schema.GetProperty("items"), entry, key));
                return items;
            default: throw Invalid(key);
        }
    }

    private static TalkException Invalid(string key) => new($"Missing or invalid argument: {key}.");
}
