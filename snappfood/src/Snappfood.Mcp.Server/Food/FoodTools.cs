using System.ComponentModel;
using ModelContextProtocol.Server;

namespace Snappfood.Mcp.Server.Food;

[McpServerToolType]
internal sealed class FoodTools(FoodService service)
{
    [McpServerTool(Name = "food_search", ReadOnly = true, Idempotent = true, OpenWorld = true, UseStructuredContent = true)]
    [Description("جست‌وجوی نام غذا در رستوران‌های نزدیک. مرتب‌سازی قیمت در صفحهٔ انتخابی، قیمت و موجودی را از منوی زنده بازبینی می‌کند. همهٔ قیمت‌ها تومان هستند.")]
    public Task<SearchPage> SearchAsync(
        [Description("نام غذا")] string query,
        [Description("relevance، price_asc یا price_desc")] string sort = "relevance",
        double? latitude = null, double? longitude = null, int page = 1, int pageSize = 10,
        CancellationToken cancellationToken = default) =>
        service.SearchAsync(FoodInput.Query(query), Coordinates.Resolve(latitude, longitude),
            FoodInput.Page(page, pageSize), pageSize, sort, cancellationToken);

    [McpServerTool(Name = "food_find_cheapest", ReadOnly = true, Idempotent = true, OpenWorld = true, UseStructuredContent = true)]
    [Description("ارزان‌ترین یک پرس غذا در منوهای نزدیک و فودپارتی فعال، با هزینه‌های مشخص ارسال، مالیات، سرویس و بسته‌بندی. فقط سفارش قابل مقایسه با حداقل سفارش رعایت‌شده.")]
    public Task<CheapestResult> CheapestAsync(
        [Description("نام غذا، مثلاً پیتزا یا چلوکباب")] string query,
        double? latitude = null, double? longitude = null,
        [Description("حداکثر تعداد منوهای زنده برای بررسی، ۱ تا ۲۰")] int scanLimit = 10,
        CancellationToken cancellationToken = default) =>
        service.CheapestAsync(FoodInput.Query(query), Coordinates.Resolve(latitude, longitude),
            FoodInput.ScanLimit(scanLimit), cancellationToken);

    [McpServerTool(Name = "food_restaurants", ReadOnly = true, Idempotent = true, OpenWorld = true, UseStructuredContent = true)]
    [Description("فهرست رستوران‌های نزدیک با فیلتر ارسال رایگان، تخفیف و کوپن و مرتب‌سازی. شناسهٔ vendorCode را به ابزارهای منو و نظرات بدهید.")]
    public Task<RestaurantPage> RestaurantsAsync(
        double? latitude = null, double? longitude = null,
        bool freeDelivery = false, bool discount = false, bool coupon = false,
        [Description("default, max_rate, nearest, least_expensive, recent, top_performance, coupon_discount, most_expensive")] string sort = "default",
        int page = 1, int pageSize = 10, CancellationToken cancellationToken = default) =>
        service.RestaurantsAsync(Coordinates.Resolve(latitude, longitude), FoodInput.Page(page, pageSize),
            pageSize, freeDelivery, discount, coupon, sort, cancellationToken);

    [McpServerTool(Name = "food_menu", ReadOnly = true, Idempotent = true, OpenWorld = true, UseStructuredContent = true)]
    [Description("دریافت منوی کامل و زندهٔ یک رستوران با دسته‌ها، قیمت اصلی و فعلی به تومان، موجودی، گزینه‌های الزامی و وضعیت هزینهٔ بسته‌بندی.")]
    public Task<Menu> MenuAsync(
        [Description("vendorCode رستوران")] string vendorCode,
        double? latitude = null, double? longitude = null, CancellationToken cancellationToken = default) =>
        service.MenuAsync(FoodInput.Vendor(vendorCode), Coordinates.Resolve(latitude, longitude), cancellationToken);

    [McpServerTool(Name = "food_order_costs", ReadOnly = true, Idempotent = true, OpenWorld = true, UseStructuredContent = true)]
    [Description("اطلاعات عمومی هزینهٔ ارسال، زمان تخمینی، حداقل سفارش، بسته‌بندی، کوپن و هزینه‌های سفارش یک رستوران. اطلاعات ناموجود null است و کوپن شخصی کاربر قابل دریافت نیست.")]
    public Task<OrderCosts> OrderCostsAsync(
        [Description("vendorCode رستوران")] string vendorCode,
        double? latitude = null, double? longitude = null, CancellationToken cancellationToken = default) =>
        service.OrderCostsAsync(FoodInput.Vendor(vendorCode), Coordinates.Resolve(latitude, longitude), cancellationToken);

    [McpServerTool(Name = "food_reviews", ReadOnly = true, Idempotent = true, OpenWorld = true, UseStructuredContent = true)]
    [Description("نظرات مشتریان رستوران، امتیاز، غذاهای سفارش‌داده‌شده و پاسخ رستوران اگر موجود باشد.")]
    public Task<ReviewPage> ReviewsAsync(
        [Description("vendorCode رستوران")] string vendorCode,
        double? latitude = null, double? longitude = null, int page = 1, int pageSize = 10,
        CancellationToken cancellationToken = default) =>
        service.ReviewsAsync(FoodInput.Vendor(vendorCode), Coordinates.Resolve(latitude, longitude),
            FoodInput.Page(page, pageSize), pageSize, cancellationToken);

    [McpServerTool(Name = "food_party_deals", ReadOnly = true, Idempotent = true, OpenWorld = true, UseStructuredContent = true)]
    [Description("پیشنهادهای فودپارتی رستوران‌ها که اکنون فعال و دارای موجودی هستند، با قیمت تومان و زمان شروع و پایان.")]
    public Task<PartyPage> PartyAsync(
        double? latitude = null, double? longitude = null, int page = 1, int pageSize = 10,
        CancellationToken cancellationToken = default) =>
        service.PartyAsync(Coordinates.Resolve(latitude, longitude), FoodInput.Page(page, pageSize), pageSize,
            cancellationToken);

    [McpServerTool(Name = "food_meal_for_one", ReadOnly = true, Idempotent = true, OpenWorld = true, UseStructuredContent = true)]
    [Description("وعده‌های تک‌نفرهٔ اسنپ‌فود با قیمت حداکثر ۲۹۹ هزار تومان و ارسال رایگان.")]
    public Task<MealPage> MealsAsync(
        double? latitude = null, double? longitude = null, int page = 1, int pageSize = 10,
        CancellationToken cancellationToken = default) =>
        service.MealsAsync(Coordinates.Resolve(latitude, longitude), FoodInput.Page(page, pageSize), pageSize,
            cancellationToken);

    [McpServerTool(Name = "food_discounted_vendors", ReadOnly = true, Idempotent = true, OpenWorld = true, UseStructuredContent = true)]
    [Description("رستوران‌های باز با تخفیف فعلی و پیشنهادهای فعال شکار (Gem)، به همراه زمان انقضای شکار.")]
    public Task<DiscountPage> DiscountsAsync(
        double? latitude = null, double? longitude = null, int page = 1, int pageSize = 10,
        CancellationToken cancellationToken = default) =>
        service.DiscountsAsync(Coordinates.Resolve(latitude, longitude), FoodInput.Page(page, pageSize), pageSize,
            cancellationToken);
}
