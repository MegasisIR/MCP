using Talk.Core;
using Talk.Infrastructure;
using Talk.Server;

try
{
    await using var app = TalkHost.Build(new TalkSettings());
    if (args is [] or ["serve"])
    {
        await app.StartAsync();
        Console.WriteLine($"MCP: {app.Urls.Single()}{TalkHost.McpPath}");
        await app.WaitForShutdownAsync();
        return 0;
    }

    using var stop = new CancellationTokenSource();
    Console.CancelKeyPress += (_, eventArgs) =>
    {
        eventArgs.Cancel = true;
        stop.Cancel();
    };
    return await app.Services.GetRequiredService<Commands>().RunAsync(args, stop.Token);
}
catch (OperationCanceledException)
{
    return 130;
}
catch (Exception error)
{
    Console.Error.WriteLine(error switch
    {
        TalkException or IOException or ArgumentOutOfRangeException => error.Message,
        HttpRequestException when args is ["smoke", ..] => "Can't reach MCP. Start the server and check its port.",
        _ => $"Talk failed: {error.GetType().Name}"
    });
    return 1;
}
