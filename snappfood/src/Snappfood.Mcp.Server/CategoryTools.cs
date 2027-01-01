using System.ComponentModel;
using System.Text.Json.Serialization;
using ModelContextProtocol.Server;

namespace Snappfood.Mcp.Server;

public sealed record Category(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("alias")] string? Alias,
    [property: JsonPropertyName("iconUrl")] string? IconUrl);

public sealed record CategoryList(
    [property: JsonPropertyName("services")] Category[] Services,
    [property: JsonPropertyName("cuisines")] Category[] Cuisines);

[McpServerToolType]
public sealed class CategoryTools(SnappfoodClient client)
{
    [McpServerTool(Name = "get_categories", ReadOnly = true, Idempotent = true,
        OpenWorld = true, UseStructuredContent = true)]
    [Description("دسته‌های خدمات و غذاهای رستوران‌های اسنپ‌فود را برای یک موقعیت جغرافیایی برمی‌گرداند. پیش‌فرض تهران است.")]
    public Task<CategoryList> GetCategoriesAsync(
        [Description("عرض جغرافیایی؛ همراه با longitude وارد شود.")] double? latitude = null,
        [Description("طول جغرافیایی؛ همراه با latitude وارد شود.")] double? longitude = null,
        [Description("با مقدار true داده را مستقیماً از اسنپ‌فود بگیر.")] bool skipCache = false,
        CancellationToken cancellationToken = default)
    {
        return client.GetCategoriesAsync(Coordinates.Resolve(latitude, longitude), skipCache, cancellationToken);
    }
}
