namespace ReactMeals_WebApi.Services.Interfaces;

public record ManagementToken(string Value, TimeSpan Lifetime);

public interface IJwtService
{
    // Null if Auth0 didn't give us a token we can use
    public Task<ManagementToken> RenewTokenAsync(CancellationToken cancellationToken);
}
