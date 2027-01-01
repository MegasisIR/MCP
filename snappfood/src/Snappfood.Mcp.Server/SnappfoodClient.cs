using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Caching.Memory;
using ModelContextProtocol;

namespace Snappfood.Mcp.Server;

public sealed class SnappfoodClient(SnappfoodApi api, IMemoryCache cache)
{
    public async Task<CategoryList> GetCategoriesAsync(
        Coordinates point, bool skipCache, CancellationToken cancellationToken)
    {
        if (!skipCache && cache.TryGetValue<CategoryList>(point, out var cached) && cached is not null)
            return cached;

        var path = FormattableString.Invariant(
            $"search/api/v7/home?client=PWA&lat={point.Latitude}&long={point.Longitude}");
        var home = await api.GetAsync<HomeResponse>(path, cancellationToken);
        try
        {
            var categories = ExtractCategories(home);
            if (!skipCache)
                cache.Set(point, categories, new MemoryCacheEntryOptions
                {
                    Size = 1,
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5)
                });
            return categories;
        }
        catch (JsonException)
        {
            throw new McpException("ساختار پاسخ اسنپ‌فود برای دریافت دسته‌ها معتبر نیست.");
        }
    }

    private static CategoryList ExtractCategories(HomeResponse? home)
    {
        if (home?.Success != true || home.Data?.Sections is null)
            throw new McpException("اسنپ‌فود اطلاعات دسته‌ها را برنگرداند.");

        var services = new Dictionary<int, Category>();
        var cuisines = new Dictionary<int, Category>();
        foreach (var section in home.Data.Sections)
        {
            if (section?.Data.ValueKind != JsonValueKind.Object)
                continue;

            if (section.Data.TryGetProperty("data", out var group) &&
                group.ValueKind == JsonValueKind.Object && group.TryGetProperty("items", out var items))
            {
                foreach (var item in items.Deserialize<Service[]>() ?? [])
                {
                    if (item is { Id: > 0 } && !string.IsNullOrWhiteSpace(item.Title) &&
                        !string.IsNullOrWhiteSpace(item.Alias))
                        services.TryAdd(item.Id, new(item.Id, item.Title.Trim(), item.Alias, item.Icons?.FirstOrDefault()));
                }
            }

            if (section.Data.TryGetProperty("cuisineContent", out var content))
            {
                foreach (var item in content.Deserialize<Cuisine[]>() ?? [])
                {
                    if (item is { Id: > 0 } && !string.IsNullOrWhiteSpace(item.Title))
                        cuisines.TryAdd(item.Id, new(item.Id, item.Title.Trim(),
                            string.IsNullOrWhiteSpace(item.Alias) ? null : item.Alias, item.Icon));
                }
            }
        }

        if (services.Count == 0 && cuisines.Count == 0)
            throw new McpException("برای این موقعیت دسته‌ای یافت نشد. مختصات را بررسی کنید.");

        return new([.. services.Values], [.. cuisines.Values]);
    }

    private sealed record HomeResponse(
        [property: JsonPropertyName("success")] bool Success,
        [property: JsonPropertyName("data")] HomeData? Data);

    private sealed record HomeData([property: JsonPropertyName("section")] Section?[]? Sections);
    private sealed record Section([property: JsonPropertyName("data")] JsonElement Data);

    private sealed record Service(
        [property: JsonPropertyName("id")] int Id,
        [property: JsonPropertyName("title")] string? Title,
        [property: JsonPropertyName("superTypeAlias")] string? Alias,
        [property: JsonPropertyName("icon")] string[]? Icons);

    private sealed record Cuisine(
        [property: JsonPropertyName("id")] int Id,
        [property: JsonPropertyName("title")] string? Title,
        [property: JsonPropertyName("title_en")] string? Alias,
        [property: JsonPropertyName("icon")] string? Icon);
}
