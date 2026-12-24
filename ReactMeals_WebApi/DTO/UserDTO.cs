using System.Text.Json.Serialization;

namespace ReactMeals_WebApi.DTO;

// What a user looks like to the frontend and to the Auth0 sign up action
public record UserDTO([property: JsonPropertyName("user_id")] string UserId, string Email, string Name, string LastName, string Address)
{
    public UserDTO Trimmed() => new(UserId?.Trim(), Email?.Trim(), Name?.Trim(), LastName?.Trim(), Address?.Trim());

    [JsonIgnore]
    public bool IsComplete => !new[] { UserId, Email, Name, LastName, Address }.Any(string.IsNullOrWhiteSpace);
}
