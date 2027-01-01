using System.Text.Json;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;

namespace Snappfood.Mcp.Server;

public sealed class SnappfoodApi(HttpClient http, ILogger<SnappfoodApi> logger)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public async Task<T> GetAsync<T>(string path, CancellationToken cancellationToken) where T : class
    {
        try
        {
            using var response = await http.GetAsync(path, cancellationToken);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            return await JsonSerializer.DeserializeAsync<T>(stream, Options, cancellationToken)
                ?? throw new JsonException();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new McpException("زمان انتظار برای پاسخ اسنپ‌فود به پایان رسید.");
        }
        catch (HttpRequestException error)
        {
            throw new McpException(error.StatusCode is { } status
                ? $"اسنپ‌فود خطای HTTP {(int)status} برگرداند."
                : "ارتباط با اسنپ‌فود برقرار نشد.");
        }
        catch (JsonException error)
        {
            logger.LogWarning("Invalid Snappfood JSON at {JsonPath}", error.Path);
            throw new McpException("ساختار پاسخ اسنپ‌فود معتبر نیست.");
        }
    }
}
