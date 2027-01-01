using System.Text.Json;
using ModelContextProtocol;

namespace Snappfood.Mcp.Server.Food;

internal sealed partial class FoodService(RestaurantClient client)
{
    public async Task<RestaurantPage> RestaurantsAsync(Coordinates point, int page, int size,
        bool freeDelivery, bool discount, bool coupon, string sort, CancellationToken ct)
    {
        var filters = new List<string>();
        if (freeDelivery) filters.Add("delivery_fee_until_0");
        if (discount) filters.Add("has_discount");
        if (coupon) filters.Add("has_coupon");
        var data = await client.VendorsAsync(point, page, size, filters.ToArray(),
            FoodInput.RestaurantSort(sort), ct);
        var restaurants = RestaurantClient.Restaurants(data)
            .Where(vendor => !freeDelivery || vendor.Delivery == 0)
            .Where(vendor => !coupon || vendor.HasCoupon == true)
            .Where(vendor => !discount || (vendor.DiscountValueForView ?? vendor.DiscountValue) > 0)
            .Select(vendor => new Restaurant(vendor.Key!, vendor.Title!, vendor.OpenNow == true,
                vendor.Rating, vendor.Eta, Money.Toman(vendor.Delivery), Money.Toman(vendor.MinOrder),
                vendor.HasCoupon, vendor.DiscountValueForView ?? vendor.DiscountValue, vendor.Address))
            .ToArray();
        return new(page + 1, data.Count, restaurants);
    }

    public Task<Menu> MenuAsync(string code, Coordinates point, CancellationToken ct) =>
        client.MenuAsync(code, point, ct);

    public async Task<ReviewPage> ReviewsAsync(string code, Coordinates point, int page, int size, CancellationToken ct)
    {
        await client.DetailsAsync(code, point, ct);
        return await client.ReviewsAsync(code, point, page, size, ct);
    }

    public async Task<SearchPage> SearchAsync(string query, Coordinates point, int page, int size,
        string sort, CancellationToken ct)
    {
        if (sort is not ("relevance" or "price_asc" or "price_desc"))
            throw new McpException("sort باید relevance، price_asc یا price_desc باشد.");
        var data = await client.SearchAsync(query, point, page, size, ct);
        var dishes = (data.Items ?? []).Select(ToDish).OfType<Dish>()
            .DistinctBy(dish => (dish.VendorCode, dish.VariationId)).ToArray();
        if (sort == "relevance")
            return new(page + 1, data.Total, dishes, dishes.Length, 0);

        var menus = await FetchMenusAsync(dishes.Select(dish => dish.VendorCode), point, ct);
        var results = new List<Dish>();
        var unverified = 0;
        var unavailable = 0;
        foreach (var dish in dishes)
        {
            if (!menus.TryGetValue(dish.VendorCode, out var snapshot) || snapshot is null)
            {
                unverified++;
                continue;
            }
            var item = Items(snapshot.Menu).FirstOrDefault(item => item.VariationId == dish.VariationId);
            if (item is null || item.PriceToman is null || !item.Available || snapshot.Details.IsOpenNow != true)
            {
                unavailable++;
                continue;
            }
            results.Add(dish with { PriceToman = item.PriceToman.Value, Title = ItemTitle(item),
                IsOpen = true, MenuVerified = true });
        }
        return new(page + 1, data.Total,
            (sort == "price_asc" ? results.OrderBy(dish => dish.PriceToman) :
                results.OrderByDescending(dish => dish.PriceToman)).ToArray(), unverified, unavailable);
    }

    public Task<PartyPage> PartyAsync(Coordinates point, int page, int size, CancellationToken ct) =>
        client.PartyAsync(point, page, size, ct);

    public async Task<MealPage> MealsAsync(Coordinates point, int page, int size, CancellationToken ct)
    {
        var products = await client.MealsAsync(point, page, size, ct);
        var meals = products.Select(ToDish).OfType<Dish>()
            .Where(dish => dish.DeliveryToman == 0 && dish.PriceToman <= 299_000 && dish.IsOpen == true)
            .DistinctBy(dish => (dish.VendorCode, dish.VariationId)).ToArray();
        return new(page + 1, meals);
    }

    public async Task<DiscountPage> DiscountsAsync(Coordinates point, int page, int size, CancellationToken ct)
    {
        var discountsTask = TryAsync(() => client.DiscountsAsync(point, page, size, ct));
        var gemsTask = TryAsync(() => client.GemsAsync(point, page, size, ct));
        await Task.WhenAll(discountsTask, gemsTask);
        var discounts = await discountsTask;
        var gems = await gemsTask;
        if (discounts is null && gems is null)
            throw new McpException("دریافت تخفیف‌ها و شکارهای اسنپ‌فود ناموفق بود.");
        var warnings = new List<string>();
        if (discounts is null) warnings.Add("دریافت تخفیف‌های رستوران ناموفق بود.");
        if (gems is null) warnings.Add("دریافت شکارها ناموفق بود.");
        var offers = (discounts?.Result ?? [])
            .Where(vendor => vendor.IsRestaurant && vendor.OpenNow == true &&
                !string.IsNullOrWhiteSpace(vendor.PromotionText) &&
                !vendor.PromotionText.Contains("پارتی", StringComparison.Ordinal))
            .Select(vendor => new Offer(vendor.Key!, vendor.Title!, vendor.PromotionText!, null)).ToArray();
        var now = DateTimeOffset.UtcNow;
        var gemOffers = gems?.ExpiresAt > now
            ? (gems.Result ?? []).Where(vendor => vendor.IsRestaurant && vendor.OpenNow == true && vendor.IsGem == true)
                .Select(vendor => new Offer(vendor.Key!, vendor.Title!,
                    vendor.Badges?.FirstOrDefault(badge => badge.Type == "gem")?.Text ?? "تخفیف شکار",
                    gems.ExpiresAt)).ToArray()
            : [];
        return new(page + 1, offers, gemOffers, warnings.ToArray());
    }

    public async Task<OrderCosts> OrderCostsAsync(string code, Coordinates point, CancellationToken ct)
    {
        var detailsTask = client.DetailsAsync(code, point, ct);
        var stateTask = TryAsync(() => client.StateAsync(code, point, ct));
        await Task.WhenAll(detailsTask, stateTask);
        var details = await detailsTask;
        var state = await stateTask;
        var vendor = await FindVendorAsync(details, point, ct);
        var hasCoupon = details.HasCoupon ?? vendor?.HasCoupon;
        var summary = hasCoupon == true ? CouponSummary(vendor) : null;
        var coupons = summary is null || hasCoupon != true ? Array.Empty<Coupon>() : [new Coupon(summary, null, null)];
        return new(code, details.Title!, details.IsOpenNow == true,
            DeliveryPrice(state) ?? Money.Toman(vendor?.Delivery),
            state?.Delivery?.Eta ?? vendor?.Eta, Money.Toman(details.MinOrder ?? vendor?.MinOrder),
            details.HasPackaging, hasCoupon, coupons, summary, hasCoupon == false,
            Money.Toman(vendor?.ServiceFee), TaxRate(vendor));
    }

    private async Task<Vendor?> FindVendorAsync(Details details, Coordinates point, CancellationToken ct)
    {
        if (details.Id is > 0)
        {
            var target = await TryAsync(() => client.VendorsAsync(point, 0, 5, [], null, ct, [details.Id.Value]));
            if (target is not null)
                return RestaurantClient.Restaurants(target).FirstOrDefault(vendor => vendor.Key == details.Code);
        }
        for (var page = 0; page < 3; page++)
        {
            var data = await TryAsync(() => client.VendorsAsync(point, page, 25, ct));
            if (data is null) return null;
            var vendors = RestaurantClient.Restaurants(data).ToArray();
            var vendor = vendors.FirstOrDefault(vendor => vendor.Key == details.Code);
            if (vendor is not null) return vendor;
            if (data.Count <= (page + 1) * 25 || vendors.Length == 0) break;
        }
        return null;
    }

    private static string? CouponSummary(Vendor? vendor)
    {
        if (vendor is null) return null;
        var value = vendor.BestCoupon;
        if (value.ValueKind == JsonValueKind.String)
            return string.IsNullOrWhiteSpace(value.GetString()) ? null : value.GetString();
        if (value.ValueKind == JsonValueKind.Object)
        {
            foreach (var key in new[] { "title", "text", "description" })
                if (value.TryGetProperty(key, out var title) && title.ValueKind == JsonValueKind.String)
                    return title.GetString();
        }
        return null;
    }

    private static decimal? DeliveryPrice(VendorState? state)
    {
        var delivery = state?.Delivery;
        return delivery?.Fee >= 0 && delivery.Discount >= 0 && delivery.Discount <= delivery.Fee
            ? Money.Toman(delivery.Fee - delivery.Discount) : null;
    }

    private static decimal? TaxRate(Vendor? vendor) => vendor is null ? null :
        vendor.TaxEnabled == false || vendor.TaxIncluded == true ? 0 : vendor.Tax;

    private static Dish? ToDish(SearchProduct product)
    {
        var vendor = product.Vendor;
        var price = MenuMapper.DiscountedPrice(product.Price, product.Discount, product.DiscountRatio);
        if (vendor?.SuperTypeAlias != "RESTAURANT" || string.IsNullOrWhiteSpace(vendor.Key) ||
            string.IsNullOrWhiteSpace(vendor.Title) || string.IsNullOrWhiteSpace(product.Title) ||
            product.Id <= 0 || price is not > 0)
            return null;
        return new(vendor.Key, vendor.Title, product.Id, product.Title, price.Value,
            Money.Toman(vendor.Delivery), vendor.OpenNow, false);
    }

    private sealed record MenuSnapshot(Details Details, Menu Menu);

    private async Task<Dictionary<string, MenuSnapshot?>> FetchMenusAsync(IEnumerable<string> codes,
        Coordinates point, CancellationToken ct)
    {
        var result = new Dictionary<string, MenuSnapshot?>();
        foreach (var batch in codes.Distinct().Chunk(4))
        {
            var snapshots = await Task.WhenAll(batch.Select(code => TryAsync(async () =>
            {
                var details = client.DetailsAsync(FoodInput.Vendor(code), point, ct);
                var menu = client.MenuDataAsync(code, point, ct);
                await Task.WhenAll(details, menu);
                return new MenuSnapshot(await details, MenuMapper.Map(await details, await menu));
            })));
            for (var index = 0; index < batch.Length; index++)
                result.Add(batch[index], snapshots[index]);
        }
        return result;
    }

    private static IEnumerable<MenuItem> Items(Menu menu) =>
        menu.Sections.OrderByDescending(section => section.Id > 0)
            .SelectMany(section => section.Items).DistinctBy(item => item.VariationId);

    private static string ItemTitle(MenuItem item) =>
        string.IsNullOrWhiteSpace(item.Variation) || item.Variation == item.Title
            ? item.Title : $"{item.Title} - {item.Variation}";

    private static async Task<T?> TryAsync<T>(Func<Task<T>> action) where T : class
    {
        try { return await action(); }
        catch (McpException) { return null; }
    }
}
