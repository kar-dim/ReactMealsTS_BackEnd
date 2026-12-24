using ReactMeals_WebApi.DTO;
using ReactMeals_WebApi.Services.Interfaces;
using RestSharp;

namespace ReactMeals_WebApi.Services.Implementations;

public class JwtService(ILogger<JwtService> logger, IConfiguration configuration, RestClient client) : IJwtService
{
    private readonly ManagementInputDTO _requestBody = new(
        ClientId: configuration["Auth0:M2M_ClientID"],
        ClientSecret: configuration["Auth0:M2M_ClientSecret"],
        Audience: $"https://{configuration["Auth0:M2M_Domain"]}/api/v2/",
        GrantType: "client_credentials");

    // Asks Auth0 for a new token
    public async Task<ManagementToken> RenewTokenAsync(CancellationToken cancellationToken)
    {
        var request = new RestRequest("oauth/token", Method.Post).AddJsonBody(_requestBody);
        var response = await client.ExecuteAsync<ManagementResponseDTO>(request, cancellationToken);
        if (!response.IsSuccessful || response.Data == null)
        {
            // We don't log the response on purpose. There could be a token in it
            logger.LogError(response.ErrorException, "Could not get a ManagementAPI token, status {Status}", response.StatusCode);
            return null;
        }
        var token = response.Data;
        if (token.ExpiresIn <= 0 || string.IsNullOrWhiteSpace(token.AccessToken) || token.Scope == null ||
            !string.Equals(token.TokenType, "Bearer", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogError("ManagementAPI token is malformed or has no scopes! Check Auth0 configuration");
            return null;
        }
        return new ManagementToken(token.AccessToken, TimeSpan.FromSeconds(token.ExpiresIn));
    }
}
