using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Snappfood.Mcp.Server;

[McpServerToolType]
public sealed class LocationTools(LocationClient client)
{
    [McpServerTool(Name = "find_location", ReadOnly = true, Idempotent = true,
        OpenWorld = true, UseStructuredContent = true)]
    [Description("آدرس، نام مکان یا خیابان را در نقشهٔ اسنپ‌فود جست‌وجو می‌کند. مختصات هر نتیجه را می‌توان به get_categories داد.")]
    public Task<LocationMatches> FindLocationAsync(
        [Description("عبارت جست‌وجو، مثلاً میدان آزادی")] string query,
        [Description("عرض جغرافیایی مرکز جست‌وجو؛ همراه با longitude. پیش‌فرض تهران است.")] double? latitude = null,
        [Description("طول جغرافیایی مرکز جست‌وجو؛ همراه با latitude.")] double? longitude = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query))
            throw new McpException("آدرس یا نام مکان را وارد کنید.");

        return client.FindAsync(query.Trim(), Coordinates.Resolve(latitude, longitude), cancellationToken);
    }

    [McpServerTool(Name = "reverse_geocode", ReadOnly = true, Idempotent = true,
        OpenWorld = true, UseStructuredContent = true)]
    [Description("نشانی، خیابان‌ها، محله، شهر و شهرستان را در صورت وجود برای مختصات داده‌شده از نقشهٔ اسنپ‌فود می‌گیرد.")]
    public Task<StreetAddress> ReverseGeocodeAsync(
        [Description("عرض جغرافیایی بین ‎-90 و 90")] double latitude,
        [Description("طول جغرافیایی بین ‎-180 و 180")] double longitude,
        CancellationToken cancellationToken = default) =>
        client.ReverseAsync(Coordinates.Resolve(latitude, longitude), cancellationToken);

    [McpServerTool(Name = "list_cities", ReadOnly = true, Idempotent = true,
        OpenWorld = true, UseStructuredContent = true)]
    [Description("فهرست کامل شهرهای تحت پوشش اسنپ‌فود و مختصات مرکز هر شهر را برمی‌گرداند.")]
    public Task<CityList> ListCitiesAsync(
        [Description("با مقدار true فهرست را مستقیماً از اسنپ‌فود بگیر.")] bool skipCache = false,
        CancellationToken cancellationToken = default) =>
        client.ListCitiesAsync(skipCache, cancellationToken);
}
