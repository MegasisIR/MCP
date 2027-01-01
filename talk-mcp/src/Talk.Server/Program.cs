using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Serilog;
using Talk.Core;
using Talk.Infrastructure;

namespace Talk.Server;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        try
        {
            var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
            {
                ContentRootPath = AppContext.BaseDirectory
            });
            var settings = new TalkSettings();
            ConfigureLogging(builder, settings);
            RegisterServices(builder.Services, settings);
            var serve = args.Length == 0 || args is ["serve"];
            if (serve) RegisterMcp(builder.Services);

            var host = builder.Build();
            if (serve)
            {
                await host.RunAsync();
                return 0;
            }

            await using var lifetime = (IAsyncDisposable)host;
            using var stop = new CancellationTokenSource();
            Console.CancelKeyPress += (_, eventArgs) => { eventArgs.Cancel = true; stop.Cancel(); };
            return await host.Services.GetRequiredService<Commands>().RunAsync(args, stop.Token);
        }
        catch (OperationCanceledException) { return 130; }
        catch (Exception error)
        {
            Console.Error.WriteLine(error is TalkException ? error.Message : $"Talk failed: {error.GetType().Name}");
            return 1;
        }
    }

    private static void ConfigureLogging(HostApplicationBuilder builder, TalkSettings settings)
    {
        const string pathKey = "Serilog:WriteTo:0:Args:path";
        builder.Configuration[pathKey] ??= Path.Combine(settings.DirectoryPath, "logs", "talk-.clef");
        builder.Logging.ClearProviders();
        builder.Services.AddSerilog((_, logger) => logger.ReadFrom.Configuration(builder.Configuration));
    }

    private static void RegisterServices(IServiceCollection services, TalkSettings settings)
    {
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
    }

    private static void RegisterMcp(IServiceCollection services)
    {
        services.AddSingleton(_ => new SkillCatalog(Path.Combine(AppContext.BaseDirectory, "skills")));
        services.AddMcpServer(options =>
        {
            options.ServerInfo = new Implementation { Name = "talk", Version = "0.1.0" };
            options.ServerInstructions = "POD Talk chat over a private WebSocket protocol. Call talk_auth_status first when a tool fails with an auth error; list threads with talk_threads before any thread-scoped tool. Writes need TALK_ALLOW_WRITES=1 and confirm:true after the user has seen the exact target and text. The talk and persian-message skills are the usage guide.";
        }).WithStdioServerTransport();
        services.AddOptions<McpServerOptions>().Configure<SkillCatalog, IServiceProvider>((options, skills, provider) =>
        {
            skills.Configure(options);
            options.ToolCollection = ToolCatalog.Create(provider);
        });
    }
}
