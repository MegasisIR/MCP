using System.Text.RegularExpressions;
using ModelContextProtocol;

namespace Snappfood.Mcp.Server.Food;

internal static class FoodInput
{
    public static string Vendor(string code)
    {
        if (code is null || !Regex.IsMatch(code, @"\A[a-zA-Z0-9]{1,32}\z"))
            throw new McpException("کد رستوران را از فیلد vendorCode انتخاب کنید.");
        return code;
    }

    public static string Query(string query)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Length > 150)
            throw new McpException("نام غذا را با حداکثر ۱۵۰ نویسه وارد کنید.");
        return query.Trim();
    }

    public static int Page(int page, int size)
    {
        if (page is < 1 or > 1000 || size is < 1 or > 25)
            throw new McpException("شمارهٔ صفحه باید بین ۱ و ۱۰۰۰ و اندازهٔ صفحه بین ۱ و ۲۵ باشد.");
        return page - 1;
    }

    public static string? RestaurantSort(string sort) => sort switch
    {
        "default" => null,
        "max_rate" or "nearest" or "least_expensive" or "recent" or "top_performance" or
            "coupon_discount" or "most_expensive" => sort,
        _ => throw new McpException("مرتب‌سازی رستوران نامعتبر است. از گزینه‌های توضیح ابزار استفاده کنید.")
    };

    public static int ScanLimit(int limit)
    {
        if (limit is < 1 or > 20)
            throw new McpException("تعداد منوها باید بین ۱ و ۲۰ باشد.");
        return limit;
    }
}
