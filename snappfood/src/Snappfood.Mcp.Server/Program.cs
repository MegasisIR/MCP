using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Snappfood.Mcp.Server;
using Snappfood.Mcp.Server.Food;

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);

builder.Services.AddMemoryCache(options => options.SizeLimit = 128);
builder.Services.AddSingleton(_ => new HttpClient(new HttpClientHandler
{
    AutomaticDecompression = System.Net.DecompressionMethods.All
})
{
    BaseAddress = new Uri("https://snappfood.ir/"),
    Timeout = TimeSpan.FromSeconds(15),
    MaxResponseContentBufferSize = 16 * 1024 * 1024
});
builder.Services.AddSingleton<SnappfoodApi>();
builder.Services.AddSingleton<SnappfoodClient>();
builder.Services.AddSingleton<LocationClient>();
builder.Services.AddSingleton<RestaurantClient>();
builder.Services.AddSingleton<FoodService>();
builder.Services.AddMcpServer()
    .WithStdioServerTransport()
    .WithTools<CategoryTools>()
    .WithTools<LocationTools>()
    .WithTools<FoodTools>();

using var host = builder.Build();
await host.RunAsync();
