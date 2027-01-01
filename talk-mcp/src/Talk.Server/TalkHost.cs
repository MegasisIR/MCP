using System.Net;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Serilog;
using Talk.Core;
using Talk.Infrastructure;

namespace Talk.Server;

internal static class TalkHost
{
    internal const string McpPath = "/mcp";

    internal static int GetPort(IConfiguration configuration) => configuration.GetValue("Talk:McpPort", 5080);

    internal static WebApplication Build(TalkSettings settings, int? port = null)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            ContentRootPath = AppContext.BaseDirectory
        });
        builder.WebHost.ConfigureKestrel(options =>
            options.Listen(IPAddress.Loopback, port ?? GetPort(builder.Configuration)));

        const string logPath = "Serilog:WriteTo:0:Args:path";
        builder.Configuration[logPath] ??= Path.Combine(settings.DirectoryPath, "logs", "talk-.clef");
        builder.Logging.ClearProviders();
        var services = builder.Services;
        services.AddSerilog((_, logger) => logger.ReadFrom.Configuration(builder.Configuration));

        services.AddSingleton(settings);
        services.AddSingleton<SessionFiles>();
        services.AddSingleton(_ => new HttpClient(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false })
            { Timeout = TimeSpan.FromSeconds(25) });
        services.AddSingleton<TalkAuth>();
        services.AddSingleton<IChatSession, ChatSession>();
        services.AddSingleton<IImageStore, PodSpace>();
        services.AddSingleton<ConversationService>();
        services.AddSingleton<MessageService>();
        services.AddSingleton<GroupService>();
        services.AddSingleton<ContactService>();
        services.AddSingleton<ChromeLogin>();
        services.AddSingleton<Commands>();

        services.AddSingleton(_ => new SkillCatalog(Path.Combine(AppContext.BaseDirectory, "skills")));
        services.AddMcpServer(options =>
        {
            options.ServerInfo = new Implementation { Name = "talk", Version = "0.1.0" };
            options.ServerInstructions = """
                Call talk_auth_status after an auth error. Use talk_threads to find thread IDs.
                Writes require TALK_ALLOW_WRITES=1 and confirm:true after the user approves the exact change.
                See the talk and persian-message skills for usage.
                """;
        }).WithHttpTransport(options => options.Stateless = true);
        services.AddOptions<McpServerOptions>().Configure<SkillCatalog, IServiceProvider>((options, skills, provider) =>
        {
            skills.Configure(options);
            options.ToolCollection = ToolCatalog.Create(provider);
        });

        var app = builder.Build();
        app.Use(async (context, next) =>
        {
            var request = context.Request;
            if (request.Host.Host is not ("127.0.0.1" or "localhost") ||
                (request.Headers.TryGetValue("Origin", out var origin) &&
                 (origin.Count != 1 || origin[0] != $"http://{request.Host}")))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            await next(context);
        });
        app.MapMcp(McpPath);
        return app;
    }
}
