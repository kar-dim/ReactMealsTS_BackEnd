using CliWrap;
using CliWrap.Exceptions;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using System.ComponentModel;

namespace ReactMeals_WebApi.Services.Implementations;

public class NgrokTunnelService(IConfiguration config, IServer server, IHostApplicationLifetime hostApplicationLifetime, ILogger<NgrokTunnelService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await WaitForApplicationStarted(stoppingToken);
        var addresses = server.Features.Get<IServerAddressesFeature>()?.Addresses;
        var localUrl = addresses?.FirstOrDefault(url => url.StartsWith("http://"));
        if (localUrl == null)
        {
            logger.LogError("No http:// server address found! Cannot start ngrok tunnel...");
            return;
        }

        // Close ngrok if it's already running
        if (await TryRunAsync("taskkill", ["/f", "/im", "ngrok.exe"], stoppingToken))
            await Task.Delay(3000, stoppingToken);
        else
            logger.LogInformation("No existing ngrok tunnel is running...");

        logger.LogInformation("Starting ngrok tunnel for {LocalUrl}", localUrl);
        // This waits here for as long as the tunnel is open
        if (!await TryRunAsync("ngrok", ["http", "--domain=" + config["ngrok:url"], localUrl, "--log", "stdout"], stoppingToken))
            logger.LogError("Could not start ngrok! The API still works locally, but it is not reachable from outside");
    }

    // Gives back false if the program is missing or fails.
    // Without this, a missing ngrok would stop the whole app.
    private async Task<bool> TryRunAsync(string program, string[] arguments, CancellationToken stoppingToken)
    {
        try
        {
            await Cli.Wrap(program)
                .WithArguments(arguments)
                .WithStandardErrorPipe(PipeTarget.ToDelegate(line => logger.LogWarning("{Program}: {Line}", program, line)))
                .ExecuteAsync(stoppingToken);
            return true;
        }
        catch (Exception ex) when (ex is CommandExecutionException or Win32Exception)
        {
            logger.LogDebug(ex, "{Program} failed", program);
            return false;
        }
    }

    private async Task WaitForApplicationStarted(CancellationToken stoppingToken)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var registration = hostApplicationLifetime.ApplicationStarted.Register(started.SetResult);
        await started.Task.WaitAsync(stoppingToken);
    }
}
