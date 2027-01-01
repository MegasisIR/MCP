namespace Snappfood.Mcp.Server.Food;

public sealed record Restaurant(
    string VendorCode, string Title, bool IsOpen, decimal? Rating, int? EtaMinutes,
    decimal? DeliveryToman, decimal? MinimumToman, bool? HasCoupon, decimal? DiscountPercent,
    string? Address);

public sealed record RestaurantPage(int Page, int? Total, Restaurant[] Restaurants);

public sealed record Menu(string VendorCode, string Title, bool? ChargesPackaging, MenuSection[] Sections);
public sealed record MenuSection(int Id, string Title, MenuItem[] Items);
public sealed record MenuItem(
    int? ProductId, int VariationId, string Title, string? Variation, string? Description,
    decimal? PriceToman, decimal? OriginalToman, bool Available, bool RequiresOptions, bool HasParty);

public sealed record OrderCosts(
    string VendorCode, string Title, bool IsOpen, decimal? DeliveryToman, int? EtaMinutes,
    decimal? MinimumToman, bool? ChargesPackaging, bool? HasCoupon, Coupon[] Coupons,
    string? CouponSummary, bool CouponsComplete, decimal? ServiceToman, decimal? TaxPercent);

public sealed record Coupon(string? Title, string? Condition, string? ValidUntil);
public sealed record ReviewPage(int Page, int? Total, Review[] Reviews);
public sealed record Review(string? Date, decimal? Rating, string? Text, string[] Foods, string[] Replies);

public sealed record Dish(
    string VendorCode, string Restaurant, int VariationId, string Title, decimal PriceToman,
    decimal? DeliveryToman, bool? IsOpen, bool MenuVerified);

public sealed record SearchPage(int Page, int? Total, Dish[] Results, int UnverifiedCount, int UnavailableCount);
public sealed record Deal(Dish Dish, int Stock, DateTimeOffset StartsAt, DateTimeOffset EndsAt,
    int? VendorId, decimal? MinimumToman, bool NewUsersOnly);
public sealed record PartyPage(int Page, Deal[] Deals, DateTimeOffset? StartsAt, DateTimeOffset? EndsAt, int? Total);
public sealed record MealPage(int Page, Dish[] Meals);
public sealed record Offer(string VendorCode, string Title, string Promotion, DateTimeOffset? EndsAt);
public sealed record DiscountPage(int Page, Offer[] Discounts, Offer[] GemDeals, string[] Warnings);

public sealed record PricedDish(
    Dish Dish, string Source, decimal TaxToman, decimal ServiceToman, decimal PackagingToman,
    decimal TotalToman, decimal? MinimumToman, DateTimeOffset? DealEndsAt);
public sealed record CheapestResult(
    PricedDish? Cheapest, int MenusScanned, int Compared, int Excluded, string[] Warnings);
