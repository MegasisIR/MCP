using System.Text.Json.Serialization;
using Microsoft.Extensions.Caching.Memory;
using ModelContextProtocol;

namespace Snappfood.Mcp.Server;

public sealed class LocationClient(SnappfoodApi api, IMemoryCache cache)
{
    private const string CitiesPath = "mobile/v2/area/cities?client=PWA";

    public async Task<LocationMatches> FindAsync(string query, Coordinates center, CancellationToken cancellationToken)
    {
        var path = FormattableString.Invariant(
            $"map/address/place?lat={center.Latitude}&lon={center.Longitude}&place={Uri.EscapeDataString(query)}");
        var places = await GetMapDataAsync<Place>(path, cancellationToken);
        var results = new List<LocationMatch>();
        foreach (var place in places)
        {
            if (place?.Location is not { Latitude: double latitude, Longitude: double longitude } ||
                !Coordinates.IsValid(latitude, longitude) || string.IsNullOrWhiteSpace(place.Name))
                continue;

            results.Add(new(place.Name.Trim(), place.Description?.Trim(), latitude, longitude));
        }

        if (places.Length > 0 && results.Count == 0)
            throw new McpException("نتایج جست‌وجو مختصات معتبر ندارند.");
        return new(results.ToArray());
    }

    public async Task<StreetAddress> ReverseAsync(Coordinates point, CancellationToken cancellationToken)
    {
        var path = FormattableString.Invariant($"map/address/reverse?lat={point.Latitude}&lon={point.Longitude}");
        var data = await GetMapDataAsync<AddressPart>(path, cancellationToken);
        var parts = data.Where(part => !string.IsNullOrWhiteSpace(part?.Name)).ToArray();
        if (parts.Length == 0)
            throw new McpException("برای این مختصات نشانی پیدا نشد.");

        var streets = parts.Where(part => IsStreet(part.Type)).Select(part => part.Name).Distinct().ToArray();
        var neighbourhood = parts.FirstOrDefault(part => part.Type == "neighbourhood")?.Name;
        var city = parts.FirstOrDefault(part => part.Type == "city")?.Name;
        var county = parts.FirstOrDefault(part => part.Type == "county")?.Name;
        var address = string.Join("، ", parts.Reverse().Select(part => part.Name).Distinct());
        return new(address, streets, neighbourhood, city, county);
    }

    public async Task<CityList> ListCitiesAsync(bool skipCache, CancellationToken cancellationToken)
    {
        if (!skipCache && cache.TryGetValue<CityList>(CitiesPath, out var cached) && cached is not null)
            return cached;

        var response = await api.GetAsync<CityResponse>(CitiesPath, cancellationToken);
        if (!response.Status || response.Data?.Cities is not { Length: > 0 } cities)
            throw new McpException("اسنپ‌فود فهرست شهرها را برنگرداند.");

        var result = new CityList(cities.Select(ToCity).ToArray());
        if (!skipCache)
            cache.Set(CitiesPath, result, new MemoryCacheEntryOptions
            {
                Size = 1,
                AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5)
            });
        return result;
    }

    private async Task<T[]> GetMapDataAsync<T>(string path, CancellationToken cancellationToken)
    {
        var responses = await api.GetAsync<MapResponse<T>[]>(path, cancellationToken);
        if (responses is not [{ Status: true, Data: { } data }])
            throw new McpException("نقشهٔ اسنپ‌فود برای این درخواست پاسخ معتبری نداد. موقعیت را بررسی کنید.");
        return data;
    }

    private static bool IsStreet(string? type) => type is
        "motorway" or "trunk" or "primary" or "secondary" or "tertiary" or "residential" or
        "unclassified" or "service" or "living_street" or "pedestrian" or "street" or "road";

    private static City ToCity(CityEntry entry)
    {
        if (entry is not { Id: > 0, Latitude: double latitude, Longitude: double longitude } ||
            !Coordinates.IsValid(latitude, longitude) || string.IsNullOrWhiteSpace(entry.Title) ||
            string.IsNullOrWhiteSpace(entry.Code))
            throw new McpException("اطلاعات یکی از شهرهای اسنپ‌فود ناقص است.");

        return new(entry.Id, entry.Code, entry.Title, latitude, longitude);
    }

    private sealed record MapResponse<T>(
        [property: JsonPropertyName("status")] bool Status,
        [property: JsonPropertyName("data")] T[]? Data);

    private sealed record Place(
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("description")] string? Description,
        [property: JsonPropertyName("location")] MapPoint? Location);

    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
    private sealed record MapPoint(
        [property: JsonPropertyName("latitude")] double? Latitude,
        [property: JsonPropertyName("longitude")] double? Longitude);

    private sealed record AddressPart(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("type")] string? Type);

    private sealed record CityResponse(
        [property: JsonPropertyName("status")] bool Status,
        [property: JsonPropertyName("data")] CityData? Data);

    private sealed record CityData([property: JsonPropertyName("cities")] CityEntry[]? Cities);

    private sealed record CityEntry(
        [property: JsonPropertyName("id")] int Id,
        [property: JsonPropertyName("code")] string? Code,
        [property: JsonPropertyName("title")] string? Title,
        [property: JsonPropertyName("latitude")] double? Latitude,
        [property: JsonPropertyName("longitude")] double? Longitude);
}
