using ModelContextProtocol;

namespace Snappfood.Mcp.Server;

public readonly record struct Coordinates(double Latitude, double Longitude)
{
    public static Coordinates Tehran { get; } = new(35.774, 51.418);

    public static Coordinates Resolve(double? latitude, double? longitude)
    {
        if (latitude is null && longitude is null)
            return Tehran;
        if (latitude is null || longitude is null)
            throw new McpException("عرض و طول جغرافیایی را با هم وارد کنید.");
        if (!IsValid(latitude.Value, longitude.Value))
            throw new McpException("عرض جغرافیایی باید بین ‎-90 و 90 و طول جغرافیایی بین ‎-180 و 180 باشد.");

        return new(latitude.Value, longitude.Value);
    }

    public static bool IsValid(double latitude, double longitude) =>
        latitude is >= -90 and <= 90 && longitude is >= -180 and <= 180;
}
