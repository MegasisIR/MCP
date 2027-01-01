using System.Text.Json.Serialization;

namespace Snappfood.Mcp.Server;

public sealed record LocationMatches([property: JsonPropertyName("results")] LocationMatch[] Results);

public sealed record LocationMatch(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("latitude")] double Latitude,
    [property: JsonPropertyName("longitude")] double Longitude);

public sealed record StreetAddress(
    [property: JsonPropertyName("address")] string Address,
    [property: JsonPropertyName("streets")] string[] Streets,
    [property: JsonPropertyName("neighbourhood")] string? Neighbourhood,
    [property: JsonPropertyName("city")] string? City,
    [property: JsonPropertyName("county")] string? County);

public sealed record CityList([property: JsonPropertyName("cities")] City[] Cities);

public sealed record City(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("latitude")] double Latitude,
    [property: JsonPropertyName("longitude")] double Longitude);
