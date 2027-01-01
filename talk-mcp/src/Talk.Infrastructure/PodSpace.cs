using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Talk.Core;

namespace Talk.Infrastructure;

public sealed class PodSpace(TalkAuth auth, HttpClient http) : IImageStore
{
    private static readonly Dictionary<string, string> MimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "image/png", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg",
        [".gif"] = "image/gif", [".webp"] = "image/webp", [".bmp"] = "image/bmp"
    };

    public async Task<UploadedImage> UploadAsync(string filePath, string userGroupHash, long threadId, CancellationToken cancellationToken)
    {
        var extension = Path.GetExtension(filePath);
        if (!MimeTypes.TryGetValue(extension, out var mime))
            throw new TalkException($"Unsupported image type \"{extension}\". Supported: {string.Join(", ", MimeTypes.Keys)}.");
        if (!Path.IsPathFullyQualified(filePath)) throw new TalkException("Supply an absolute image file path.");
        using var stream = OpenImage(filePath);
        var token = await auth.GetTokenAsync(cancellationToken);
        var endpoints = await auth.DiscoverAsync(token, cancellationToken);
        var origin = (endpoints.PodSpaceUrl ?? TalkSettings.DefaultPodSpace).TrimEnd('/');
        var name = Path.GetFileName(filePath);
        using var form = new MultipartFormDataContent();
        var file = new StreamContent(stream);
        file.Headers.ContentType = new MediaTypeHeaderValue(mime);
        form.Add(file, "file", name);
        form.Add(new StringContent(name), "filename");
        form.Add(new StringContent(name), "originalFileName");
        form.Add(new StringContent(stream.Length.ToString(CultureInfo.InvariantCulture)), "fileSize");
        form.Add(new StringContent(threadId.ToString(CultureInfo.InvariantCulture)), "threadId");
        form.Add(new StringContent(Guid.NewGuid().ToString()), "uniqueId");
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"{origin}/api/usergroups/{Uri.EscapeDataString(userGroupHash)}/images") { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(request, cancellationToken);
        var status = (int)response.StatusCode;
        if (!response.IsSuccessStatusCode) throw new TalkException($"Upload failed ({status}).", status);
        try
        {
            var data = await JsonNode.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            if (data is JsonObject body && body["result"] is JsonObject result &&
                result["hash"]?.GetValue<string>() is { Length: > 0 } hash)
                return new(hash, result["name"]?.GetValue<string>() ?? name, result["parentHash"]?.GetValue<string>(),
                    result["size"]?.GetValue<long>() ?? stream.Length, origin,
                    result["actualHeight"]?.GetValue<int>(), result["actualWidth"]?.GetValue<int>());
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException) { }
        throw new TalkException($"Upload returned {status} without valid image metadata.", status);
    }

    private static FileStream OpenImage(string path)
    {
        try { return File.OpenRead(path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new TalkException($"Cannot read {path}: {error.Message}");
        }
    }
}
