namespace Snappfood.Mcp.Server.Food;

internal sealed partial class FoodService
{
    public async Task<CheapestResult> CheapestAsync(string query, Coordinates point, int scanLimit,
        CancellationToken ct)
    {
        var vendorsTask = client.VendorsAsync(point, 0, 25, [], "nearest", ct);
        var partyTask = LoadPartyCandidatesAsync(point, ct);
        await Task.WhenAll(vendorsTask, partyTask);
        var vendors = RestaurantClient.Restaurants(await vendorsTask)
            .Where(vendor => vendor.OpenNow == true).DistinctBy(vendor => vendor.Key).ToArray();
        var party = await partyTask;
        var deals = party.Deals.Where(deal => !deal.NewUsersOnly && Matches(deal.Dish.Title, query)).ToArray();
        var partyCodes = deals.Select(deal => deal.Dish.VendorCode).ToHashSet();
        var missingIds = deals.Where(deal => deal.VendorId > 0 && vendors.All(vendor => vendor.Key != deal.Dish.VendorCode))
            .Select(deal => deal.VendorId!.Value).Distinct().Take(25).ToArray();
        var targeted = missingIds.Length == 0 ? null :
            await TryAsync(() => client.VendorsAsync(point, 0, 25, [], null, ct, missingIds));
        var allVendors = vendors.Concat(targeted is null ? [] : RestaurantClient.Restaurants(targeted))
            .Where(vendor => vendor.OpenNow == true).DistinctBy(vendor => vendor.Key).ToArray();
        var partyVendors = allVendors.Where(vendor => partyCodes.Contains(vendor.Key!))
            .Take(Math.Max(1, scanLimit / 2));
        var selected = partyVendors.Concat(vendors).Concat(allVendors)
            .DistinctBy(vendor => vendor.Key).Take(scanLimit).ToArray();
        var menus = await FetchMenusAsync(selected.Select(vendor => vendor.Key!), point, ct);
        var warnings = new List<string>
        {
            $"مقایسهٔ یک پرس غذا در حداکثر {scanLimit} رستوران نزدیک و حداکثر سه صفحهٔ فودپارتی؛ " +
            "حداقل سفارش باید رعایت شود. تخفیف‌های حساب کاربری و قیمت‌های دارای هزینهٔ نامعلوم لحاظ نمی‌شوند."
        };
        if (party.Incomplete) warnings.Add("دریافت برخی صفحه‌های فودپارتی ناموفق بود.");
        if (deals.Any(deal => !menus.ContainsKey(deal.Dish.VendorCode)))
            warnings.Add("برخی پیشنهادهای فودپارتی خارج از محدودهٔ منوهای بررسی‌شده هستند.");

        var candidates = new List<PricedDish>();
        var excluded = 0;
        var scanned = 0;
        foreach (var vendor in selected)
        {
            if (menus[vendor.Key!] is not { } snapshot)
            {
                warnings.Add($"منوی {vendor.Title} دریافت نشد.");
                continue;
            }
            scanned++;
            if (snapshot.Details.IsOpenNow != true) continue;
            var regular = Items(snapshot.Menu).Where(item => Matches(ItemTitle(item), query)).ToArray();
            var flash = deals.Where(deal => deal.Dish.VendorCode == vendor.Key).ToArray();
            if (regular.Length == 0 && flash.Length == 0) continue;
            var state = await TryAsync(() => client.StateAsync(vendor.Key!, point, ct));
            var delivery = DeliveryPrice(state);
            foreach (var item in regular)
            {
                if (item.PriceToman is not { } price || delivery is null ||
                    Quote(vendor, snapshot, item, price, delivery.Value, "menu", null) is not { } quote)
                    excluded++;
                else
                    candidates.Add(quote);
            }
            foreach (var deal in flash)
            {
                var item = Items(snapshot.Menu).FirstOrDefault(item => item.VariationId == deal.Dish.VariationId);
                if (item is null || !item.HasParty || item.PriceToman != deal.Dish.PriceToman ||
                    deal.EndsAt <= DateTimeOffset.UtcNow || delivery is null ||
                    deal.Dish.DeliveryToman is not { } partyDelivery ||
                    Quote(vendor, snapshot, item, deal.Dish.PriceToman, partyDelivery, "food_party",
                        deal.EndsAt, deal.MinimumToman) is not { } quote)
                    excluded++;
                else
                    candidates.Add(quote);
            }
        }
        var now = DateTimeOffset.UtcNow;
        var active = candidates.Where(quote => quote.DealEndsAt is null || quote.DealEndsAt > now).ToArray();
        excluded += candidates.Count - active.Length;
        return new(active.MinBy(quote => quote.TotalToman), scanned, active.Length, excluded, warnings.ToArray());
    }

    private async Task<(Deal[] Deals, bool Incomplete)> LoadPartyCandidatesAsync(Coordinates point, CancellationToken ct)
    {
        var first = await TryAsync(() => client.PartyAsync(point, 0, 25, ct));
        if (first is null) return ([], true);
        if (first.Deals.Length == 0 || first.Total is <= 25) return (first.Deals, false);
        var pages = first.Total is > 25 and <= 50 ? 1 : 2;
        var next = await Task.WhenAll(Enumerable.Range(1, pages)
            .Select(page => TryAsync(() => client.PartyAsync(point, page, 25, ct))));
        return (first.Deals.Concat(next.OfType<PartyPage>().SelectMany(page => page.Deals))
            .DistinctBy(deal => (deal.Dish.VendorCode, deal.Dish.VariationId)).ToArray(),
            next.Any(page => page is null));
    }

    private static PricedDish? Quote(Vendor vendor, MenuSnapshot snapshot, MenuItem item,
        decimal price, decimal delivery, string source, DateTimeOffset? end, decimal? dealMinimum = null)
    {
        var details = snapshot.Details;
        var minimum = Money.Toman(details.MinOrder ?? vendor.MinOrder);
        if (dealMinimum is not null && minimum is not null)
            minimum = Math.Max(minimum.Value, dealMinimum.Value);
        var service = Money.Toman(vendor.ServiceFee);
        if (!item.Available || item.RequiresOptions || price <= 0 || delivery < 0 ||
            minimum is null || service is null || details.HasPackaging != false ||
            vendor.ContainerFee is not 0)
            return null;

        var minimumBasis = details.CalculateMinOrderByDiscountedProducts == false
            ? item.OriginalToman : price;
        if (minimumBasis is null || minimumBasis < minimum) return null;
        if (CalculateTax(vendor, price, delivery, service.Value) is not { } tax) return null;

        var dish = new Dish(vendor.Key!, vendor.Title!, item.VariationId, ItemTitle(item),
            price, delivery, true, true);
        return new(dish, source, tax, service.Value, 0, price + delivery + tax + service.Value,
            minimum, end);
    }

    private static decimal? CalculateTax(Vendor vendor, decimal price, decimal delivery, decimal service)
    {
        if (vendor.TaxEnabled == false || vendor.TaxIncluded == true) return 0;
        if (vendor.TaxEnabled != true || vendor.TaxIncluded != false ||
            vendor.Tax is not (>= 0 and <= 100)) return null;
        if (vendor.Tax == 0) return 0;
        if (vendor.TaxEnabledInProducts is null || (delivery > 0 && vendor.TaxEnabledInDeliveryFee is null)
            || service > 0) return null;
        var taxable = (vendor.TaxEnabledInProducts == true ? price : 0) +
            (vendor.TaxEnabledInDeliveryFee == true ? delivery : 0);
        return Math.Ceiling(taxable * vendor.Tax.Value / 100 * 10) / 10;
    }

    private static bool Matches(string title, string query) =>
        Normalize(title).Contains(Normalize(query), StringComparison.OrdinalIgnoreCase);

    private static string Normalize(string value) =>
        new(value.Replace('ي', 'ی').Replace('ك', 'ک')
            .Where(character => !char.IsWhiteSpace(character) && character != '\u200c' && character != '\u200d')
            .ToArray());
}
