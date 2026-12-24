using ReactMeals_WebApi.Services.Interfaces;

namespace ReactMeals_WebApi.Services.Implementations;

// Always keeps a fresh Auth0 token ready for us
public class JwtRenewalService(IJwtService jwtService, ILogger<JwtRenewalService> logger) : BackgroundService, IJwtRenewalService
{
    private static readonly TimeSpan RenewBeforeExpiry = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan MinDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan FirstRetryDelay = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromMinutes(5);

    // One thread writes this and others read it. "volatile" makes sure they see the new value
    private volatile string _managementApiToken = string.Empty;
    public string ManagementApiToken => _managementApiToken;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var retryDelay = FirstRetryDelay;
        while (!stoppingToken.IsCancellationRequested)
        {
            var token = await TryRenewTokenAsync(stoppingToken);
            _managementApiToken = token?.Value ?? string.Empty;

            TimeSpan delay;
            if (token == null)
            {
                delay = retryDelay;
                retryDelay = retryDelay * 2 < MaxRetryDelay ? retryDelay * 2 : MaxRetryDelay;
                logger.LogError("Could not renew the ManagementAPI token, trying again in {Delay}", delay);
            }
            else
            {
                delay = token.Lifetime - RenewBeforeExpiry;
                retryDelay = FirstRetryDelay;
                logger.LogInformation("Successfully renewed the ManagementAPI token");
            }
            await Task.Delay(delay > MinDelay ? delay : MinDelay, stoppingToken);
        }
    }

    private async Task<ManagementToken> TryRenewTokenAsync(CancellationToken stoppingToken)
    {
        try
        {
            return await jwtService.RenewTokenAsync(stoppingToken);
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Unexpected error while renewing the ManagementAPI token");
            return null;
        }
    }
}
