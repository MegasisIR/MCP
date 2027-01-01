using System.Text.Json;
using System.Text.Json.Serialization;

namespace Snappfood.Mcp.Server.Food;

internal sealed record ApiResponse<T>(bool? Status, bool? Success, T? Data);
internal sealed record VendorPage(int? Count, VendorEntry[]? FinalResult);
internal sealed record VendorEntry(string? Type, JsonElement Data);

internal sealed record Vendor(
    string? VendorCode, string? Code, string? Title, string? Address, string? SuperTypeAlias,
    bool? IsOpen, [property: JsonPropertyName("is_open")] bool? Open,
    decimal? Rating, int? Eta, decimal? DeliveryFee,
    [property: JsonPropertyName("delivery_fee")] decimal? Fee,
    bool? IsDeliveryFeeHasDiscount, decimal? DeliveryFeeAfterDiscount,
    decimal? MinOrder, decimal? DiscountValueForView, decimal? DiscountValue,
    [property: JsonPropertyName("has_coupon")] bool? HasCoupon,
    [property: JsonPropertyName("best_coupon")] JsonElement BestCoupon,
    decimal? ServiceFee, decimal? Tax, bool? TaxEnabled, bool? TaxIncluded,
    bool? TaxEnabledInProducts, bool? TaxEnabledInPackaging, bool? TaxEnabledInDeliveryFee,
    decimal? ContainerFee, [property: JsonPropertyName("is_gem")] bool? IsGem,
    [property: JsonPropertyName("vendor_badge_list")] Badge[]? Badges)
{
    public string? Key => VendorCode ?? Code;
    public bool? OpenNow => IsOpen ?? Open;
    public decimal? Delivery => IsDeliveryFeeHasDiscount == true ? DeliveryFeeAfterDiscount : DeliveryFee ?? Fee;
}

internal sealed record Badge(string? Type, string? Text);
internal sealed record Details(string? Code, string? Title, bool? IsOpenNow, bool? HasPackaging,
    bool? HasCoupon, decimal? MinOrder, bool? CalculateMinOrderByDiscountedProducts, int? SuperTypeId, int? Id);
internal sealed record VendorState(Delivery? Delivery, string? State);
internal sealed record Delivery(decimal? Fee, decimal? Discount, int? Eta, string? Code);
internal sealed record MenuData(MenuGroup[]? MenuCategories);
internal sealed record MenuGroup(int Id, string? Title, Product[]? Products);
internal sealed record Product(int? Id, string? Title, string? Description, Variation[]? Variations);
internal sealed record Variation(int Id, string? Title, string? Description, decimal? Price, Discount? Discount,
    bool? Active, bool? DisabledUntil, int? Capacity, int? Stock, bool? HasParty, OptionGroup[]? ToppingGroups);
internal sealed record OptionGroup(int? Min, int? MinCount, int? Minimum, bool? Required, bool? IsRequired);
internal sealed record Discount(decimal? Amount, decimal? Ratio);
internal sealed record Comments(int? Count, [property: JsonPropertyName("comments")] Comment[]? Items);
internal sealed record Comment(string? Date, decimal? Rating, string? CommentText, OrderedFood[]? Foods, Reply[]? Replies);
internal sealed record OrderedFood(string? Title);
internal sealed record Reply(string? Source, string? CommentText);
