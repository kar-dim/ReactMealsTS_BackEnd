using System.Security.Claims;

namespace ReactMeals_WebApi.Auth;

public static class ClaimsPrincipalExtensions
{
    // The id of the logged in user ("sub" in the Auth0 token), or null if there isn't one
    public static string GetUserId(this ClaimsPrincipal user)
    {
        var id = user.FindFirstValue(ClaimTypes.NameIdentifier);
        return string.IsNullOrWhiteSpace(id) ? null : id;
    }

    // When the token was created (UTC), or null if it doesn't say
    public static DateTime? GetIssuedAt(this ClaimsPrincipal user) =>
        long.TryParse(user.FindFirstValue("iat"), out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime
            : null;
}
