using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Talk.Infrastructure;

public static class CaptureRedaction
{
    private const string Mask = "<redacted>";
    private const string Secrets = "password|passwd|otp|otc|samlresponse|samlrequest|secret|credential|access_token|id_token|refresh_token|token|authorization|cookie|set-cookie|proxy-authorization|x-api-key";
    private static readonly Regex Key = new($"^({Secrets})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Form = new($"\\b({Secrets})=([^&\\s\"]*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex JsonField = new($"(\"(?:{Secrets})\"\\s*:\\s*\")[^\"]*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly HashSet<string> SsoHosts = new(StringComparer.OrdinalIgnoreCase)
        { "sso.dotin.ir", "accounts.pod.ir", "sso.pod.ir", "sso-sandbox.sandpod.ir" };

    public static bool IsSso(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) && SsoHosts.Contains(uri.Host);

    public static string Url(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return Mask;
        return uri.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped)
            + (uri.Query.Length > 0 ? "?<redacted>" : "");
    }

    public static Dictionary<string, string> Headers(IEnumerable<KeyValuePair<string, string>> headers) =>
        headers.ToDictionary(header => header.Key, header => Key.IsMatch(header.Key) ? Mask : header.Value);

    public static string Body(string text, int depth = 0)
    {
        if (depth > 10) return Mask;
        try
        {
            var node = JsonNode.Parse(text);
            return MaskNode(node, depth)?.ToJsonString() ?? "null";
        }
        catch (JsonException)
        {
            return Form.Replace(JsonField.Replace(text, "$1" + Mask), "$1=" + Mask);
        }
    }

    private static JsonNode? MaskNode(JsonNode? node, int depth)
    {
        if (depth > 10) return Mask;
        if (node is JsonObject obj)
        {
            var safe = new JsonObject();
            foreach (var pair in obj)
                safe[pair.Key] = Key.IsMatch(pair.Key) ? Mask : MaskNode(pair.Value, depth + 1);
            return safe;
        }
        if (node is JsonArray array)
            return new JsonArray(array.Select(item => MaskNode(item, depth + 1)).ToArray());
        if (node is JsonValue field && field.TryGetValue<string>(out var text))
        {
            if (text.TrimStart() is ['{', ..] or ['[', ..] or ['"', ..]) return Body(text, depth + 1);
            return Form.Replace(text, "$1=" + Mask);
        }
        return node?.DeepClone();
    }
}
