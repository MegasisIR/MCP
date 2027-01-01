using ModelContextProtocol;

namespace Snappfood.Mcp.Server.Food;

internal static class MenuMapper
{
    public static Menu Map(Details details, MenuData data)
    {
        if (data.MenuCategories is null)
            throw new McpException("اسنپ‌فود منوی رستوران را برنگرداند.");

        var sections = data.MenuCategories.Select(group => new MenuSection(group.Id, group.Title ?? "",
            (group.Products ?? []).SelectMany(product => (product.Variations ?? [])
                .Select(variation => MapItem(product, variation))).ToArray())).ToArray();
        return new(details.Code!, details.Title!, details.HasPackaging, sections);
    }

    private static MenuItem MapItem(Product product, Variation variation)
    {
        var price = variation.Price;
        var discount = variation.Discount;
        var finalPrice = DiscountedPrice(price, discount?.Amount, discount?.Ratio);
        var requiresOptions = variation.ToppingGroups?.Any(group => group.Required == true ||
            group.IsRequired == true || group.Min > 0 || group.Minimum > 0 || group.MinCount > 0) == true;
        return new(product.Id, variation.Id, product.Title ?? variation.Title ?? "",
            variation.Title, variation.Description ?? product.Description,
            finalPrice, Money.Toman(price),
            variation.Active == true && variation.DisabledUntil != true && variation.Capacity is not 0 &&
            variation.Stock is not 0 && finalPrice.HasValue, requiresOptions, variation.HasParty == true);
    }

    public static decimal? DiscountedPrice(decimal? price, decimal? amount, decimal? ratio)
    {
        var reduction = amount ?? (ratio is decimal percent ? price * percent / 100 : 0);
        return price > 0 && reduction >= 0 && reduction < price ? Money.Toman(price - reduction) : null;
    }
}

internal static class Money
{
    public static decimal? Toman(decimal? rials) => rials >= 0 ? rials / 10 : null;
}
