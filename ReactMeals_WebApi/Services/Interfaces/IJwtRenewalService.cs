namespace ReactMeals_WebApi.Services.Interfaces;

// Gives you the token we use to manage users in Auth0
public interface IJwtRenewalService
{
    // Empty if we don't have a working token right now
    public string ManagementApiToken { get; }
}
