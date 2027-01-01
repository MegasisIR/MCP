using System.Globalization;
using System.Text.Json;
using ModelContextProtocol;

namespace Snappfood.Mcp.Server.Food;

internal sealed partial class RestaurantClient
{
    public async Task<ProductPage> SearchAsync(string query, Coordinates point, int page, int size,
        CancellationToken ct)
    {
        var path = $"search/api/v5/search?{Location(point)}&query={Uri.EscapeDataString(query)}&superType=%5B1%5D{Paging(page, size)}";
        var data = await ReadAsync<SearchData>(path, ct);
        return data.Products ?? new(0, []);
    }

    public async Task<PartyPage> PartyAsync(Coordinates point, int page, int size, CancellationToken ct)
    {
        var path = $"search/api/v2/food-party?{Location(point)}&superType=1{Paging(page, size)}";
        var data = await ReadAsync<PartyData>(path, ct);
        if (data.Products is null)
            throw new McpException("فهرست فودپارتی در پاسخ اسنپ‌فود موجود نیست.");

        var now = DateTimeOffset.UtcNow;
        var start = data.FirstActivePeriodStartRFC;
        var end = data.FirstActivePeriodEndRFC;
        if (start is null || end is null || now < start || now >= end)
            return new(page + 1, [], start, end, data.Total);

        var deals = new List<Deal>();
        foreach (var product in data.Products)
        {
            var remaining = product.Remaining ?? product.Stock;
            if (remaining is not > 0 || product.StockScheduleActive == false || product.SuperTypeId is not (null or 1) ||
                string.IsNullOrWhiteSpace(product.VendorCode) || string.IsNullOrWhiteSpace(product.VendorTitle))
                continue;
            var title = product.ProductVariationTitle ?? product.Title;
            var price = product.HasProDiscount == false && product.PriceAfterDiscount > 0
                ? Money.Toman(product.PriceAfterDiscount)
                : MenuMapper.DiscountedPrice(product.Price, null, product.DiscountRatio);
            var id = product.ProductVariationId ?? product.Id;
            if (price is not > 0 || id <= 0 || string.IsNullOrWhiteSpace(title))
                continue;
            var delivery = product.IsDeliveryFeeHasDiscount == true
                ? product.DeliveryFeeAfterDiscount : product.DeliveryFee;
            var dish = new Dish(product.VendorCode, product.VendorTitle, id, title,
                price.Value, Money.Toman(delivery), null, false);
            var dealStart = start.Value;
            var dealEnd = end.Value;
            IntersectWindow(product.StartHour, product.StopHour, ref dealStart, ref dealEnd);
            IntersectWindow(product.StockScheduleStartHour, product.StockScheduleStopHour, ref dealStart, ref dealEnd);
            if (now < dealStart || now >= dealEnd) continue;
            var newUsersOnly = product.ForNewUsers.ValueKind switch
            {
                JsonValueKind.Undefined or JsonValueKind.Null or JsonValueKind.False => false,
                JsonValueKind.Number => product.ForNewUsers.GetDecimal() != 0,
                _ => true
            };
            deals.Add(new(dish, remaining.Value, dealStart, dealEnd, product.VendorId,
                Money.Toman(product.MinOrder), newUsersOnly));
        }
        return new(page + 1, deals.ToArray(), start, end, data.Total);
    }

    private static void IntersectWindow(DailyTime? from, DailyTime? to, ref DateTimeOffset start, ref DateTimeOffset end)
    {
        if (!DateTime.TryParse(from?.Date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var first) ||
            !DateTime.TryParse(to?.Date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var last))
            return;
        var day = start.Date;
        var lower = new DateTimeOffset(day + first.TimeOfDay, start.Offset);
        var upper = new DateTimeOffset(day + last.TimeOfDay, start.Offset);
        if (upper <= lower)
        {
            if (start < lower) lower = lower.AddDays(-1);
            else upper = upper.AddDays(1);
        }
        if (lower > start) start = lower;
        if (upper < end) end = upper;
    }

    public async Task<SearchProduct[]> MealsAsync(Coordinates point, int page, int size, CancellationToken ct)
    {
        var path = $"search/api/v1/meal-for-one/product-list?{Location(point)}&superType=%5B1%5D{Paging(page, size)}";
        var data = await ReadAsync<MealData>(path, ct);
        if (data.FinalResult is null)
            throw new McpException("فهرست وعده‌های تک‌نفره در پاسخ اسنپ‌فود موجود نیست.");

        try
        {
            return data.FinalResult.Where(entry => entry.ValueKind == JsonValueKind.Object)
                .Select(entry => entry.TryGetProperty("data", out var product) ? product : entry)
                .Where(entry => entry.ValueKind == JsonValueKind.Object)
                .Select(entry => entry.Deserialize<SearchProduct>(JsonOptions)).OfType<SearchProduct>().ToArray();
        }
        catch (JsonException)
        {
            throw new McpException("ساختار فهرست وعده‌های تک‌نفره معتبر نیست.");
        }
    }

    public Task<PromotionPage> DiscountsAsync(Coordinates point, int page, int size, CancellationToken ct) =>
        ReadAsync<PromotionPage>($"search/api/v1/user/off-box?{Location(point)}&superType=1{Paging(page, size)}", ct);

    public Task<PromotionPage> GemsAsync(Coordinates point, int page, int size, CancellationToken ct) =>
        ReadAsync<PromotionPage>($"search/api/v1/user/gem-vendor-list?{Location(point)}&superType=1{Paging(page, size)}", ct);
}
