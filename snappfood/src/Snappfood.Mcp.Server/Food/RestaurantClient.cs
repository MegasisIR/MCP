using ModelContextProtocol;
using System.Text.Json;

namespace Snappfood.Mcp.Server.Food;

internal sealed partial class RestaurantClient(SnappfoodApi api)
{
    private const string Gateway = "https://apigw.snappfood.ir/menu-read-model/";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static string Location(Coordinates point) =>
        FormattableString.Invariant($"lat={point.Latitude}&long={point.Longitude}&client=PWA");

    private static string Mobile(Coordinates point) =>
        Location(point) + "&optionalClient=PWA&deviceType=PWA&appVersion=6.0.0";

    private static string Paging(int page, int size) => $"&page={page}&page_size={size}";

    private async Task<T> ReadAsync<T>(string path, CancellationToken ct) where T : class
    {
        var response = await api.GetAsync<ApiResponse<T>>(path, ct);
        if (response.Status == false || response.Success == false || response.Data is null)
            throw new McpException("اسنپ‌فود دادهٔ درخواستی را برنگرداند.");
        return response.Data;
    }

    public async Task<VendorPage> VendorsAsync(Coordinates point, int page, int size, CancellationToken ct)
    {
        return await VendorsAsync(point, page, size, [], null, ct);
    }

    public async Task<VendorPage> VendorsAsync(Coordinates point, int page, int size, string[] filters,
        string? sort, CancellationToken ct, int[]? onlyVendorIds = null)
    {
        var path = $"search/api/v5/restaurant/vendors-list?{Location(point)}&superType=1{Paging(page, size)}";
        if (filters.Length > 0 || sort is not null)
        {
            var parameters = new
            {
                filters, superType = new[] { 1 }, mode = "CURRENT", item_position = "homePage",
                sortings = sort is null ? Array.Empty<string>() : new[] { sort }
            };
            path += "&filters=" + Uri.EscapeDataString(JsonSerializer.Serialize(parameters));
        }
        if (onlyVendorIds is { Length: > 0 })
            path += "&extra-filter=" + Uri.EscapeDataString(JsonSerializer.Serialize(new { only_vendor_ids = onlyVendorIds }));
        var result = await ReadAsync<VendorPage>(path, ct);
        if (result.FinalResult is null)
            throw new McpException("فهرست رستوران‌ها در پاسخ اسنپ‌فود موجود نیست.");
        return result;
    }

    public static Vendor[] Restaurants(VendorPage data)
    {
        try
        {
            return data.FinalResult!.Where(entry => entry.Type == "VENDOR")
                .Where(entry => entry.Data.ValueKind == JsonValueKind.Object)
                .Select(entry => entry.Data.Deserialize<Vendor>(JsonOptions)).OfType<Vendor>()
                .Where(vendor => vendor.SuperTypeAlias == "RESTAURANT" &&
                    !string.IsNullOrWhiteSpace(vendor.Key) && !string.IsNullOrWhiteSpace(vendor.Title))
                .ToArray();
        }
        catch (JsonException)
        {
            throw new McpException("ساختار فهرست رستوران‌ها معتبر نیست.");
        }
    }

    public async Task<Details> DetailsAsync(string code, Coordinates point, CancellationToken ct)
    {
        var details = await ReadAsync<Details>($"{Gateway}vendor-details/{code}?{Location(point)}", ct);
        if (!string.Equals(details.Code, code, StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(details.Title) || details.SuperTypeId != 1)
            throw new McpException("کد رستوران معتبر نیست یا متعلق به رستوران نیست.");
        return details;
    }

    public async Task<Menu> MenuAsync(string code, Coordinates point, CancellationToken ct)
    {
        var details = DetailsAsync(code, point, ct);
        var menu = MenuDataAsync(code, point, ct);
        await Task.WhenAll(details, menu);
        return MenuMapper.Map(await details, await menu);
    }

    public Task<MenuData> MenuDataAsync(string code, Coordinates point, CancellationToken ct) =>
        ReadAsync<MenuData>($"{Gateway}{code}?{Location(point)}", ct);

    public Task<VendorState> StateAsync(string code, Coordinates point, CancellationToken ct) =>
        ReadAsync<VendorState>($"mobile/v2/restaurant/details/state?{Mobile(point)}&vendorCode={code}", ct);

    public async Task<ReviewPage> ReviewsAsync(string code, Coordinates point, int page, int size, CancellationToken ct)
    {
        var path = $"mobile/v1/restaurant/vendor-comment?{Mobile(point)}&vendorCode={code}{Paging(page, size)}";
        var data = await ReadAsync<Comments>(path, ct);
        if (data.Items is null)
            throw new McpException("نظرهای رستوران در پاسخ اسنپ‌فود موجود نیست.");

        var reviews = data.Items.Select(comment => new Review(comment.Date, comment.Rating, comment.CommentText,
            (comment.Foods ?? []).Select(food => food.Title).OfType<string>().ToArray(),
            (comment.Replies ?? []).Where(reply => reply.Source == "VENDOR")
                .Select(reply => reply.CommentText).OfType<string>().ToArray())).ToArray();
        return new(page + 1, data.Count, reviews);
    }
}
