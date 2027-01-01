using System.Text.Json;
using System.Text.Json.Serialization;

namespace Snappfood.Mcp.Server.Food;

internal sealed record SearchData([property: JsonPropertyName("product_variations")] ProductPage? Products);
internal sealed record ProductPage(int? Total, SearchProduct[]? Items);
internal sealed record SearchProduct(int Id, string? Title, decimal? Price, decimal? Discount,
    decimal? DiscountRatio, decimal? PriceAfterDiscount, Vendor? Vendor);
internal sealed record PartyData(PartyProduct[]? Products, DateTimeOffset? FirstActivePeriodStartRFC,
    DateTimeOffset? FirstActivePeriodEndRFC, DateTimeOffset? CurrentTimeRFC,
    [property: JsonPropertyName("total_count")] int? Total);
internal sealed record PartyProduct(int Id, int? ProductVariationId, int? SuperTypeId, string? Title,
    string? ProductVariationTitle, string? VendorTitle, string? VendorCode, int? Stock, int? Remaining,
    decimal? Price, decimal? DiscountRatio, decimal? PriceAfterDiscount, decimal? DeliveryFee,
    decimal? DeliveryFeeAfterDiscount, bool? IsDeliveryFeeHasDiscount, int? VendorId,
    bool? HasProDiscount, bool? StockScheduleActive, DailyTime? StartHour, DailyTime? StopHour,
    DailyTime? StockScheduleStartHour, DailyTime? StockScheduleStopHour, decimal? MinOrder,
    JsonElement ForNewUsers);
internal sealed record DailyTime(string? Date);
internal sealed record MealData(int? Count, JsonElement[]? FinalResult);
internal sealed record PromotionPage(PromotionVendor[]? Result, int? Total,
    [property: JsonPropertyName("expire_date")] DateTimeOffset? ExpiresAt,
    [property: JsonPropertyName("current_date")] DateTimeOffset? CurrentTime);
internal sealed record PromotionVendor(string? Code, string? VendorCode, string? Title,
    string? SuperTypeAlias, bool? IsOpen, [property: JsonPropertyName("is_open")] bool? Open,
    [property: JsonPropertyName("is_gem")] bool? IsGem,
    [property: JsonPropertyName("promotion_text")] string? PromotionText,
    [property: JsonPropertyName("vendor_badge_list")] Badge[]? Badges)
{
    public string? Key => VendorCode ?? Code;
    public bool? OpenNow => IsOpen ?? Open;
    public bool IsRestaurant => SuperTypeAlias == "RESTAURANT" &&
        !string.IsNullOrWhiteSpace(Key) && !string.IsNullOrWhiteSpace(Title);
}
