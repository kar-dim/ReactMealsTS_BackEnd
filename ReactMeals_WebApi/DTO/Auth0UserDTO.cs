using System.Text.Json;
using System.Text.Json.Serialization;

namespace ReactMeals_WebApi.DTO;

// The parts of an Auth0 user that we care about.
// The metadata can hold anything. One odd user should not break the whole list.
public record Auth0User(
    [property: JsonPropertyName("user_id")] string UserId,
    [property: JsonPropertyName("email")] string Email,
    [property: JsonPropertyName("user_metadata")] JsonElement UserMetadata)
{
    // Missing details become empty text. Admins can still see, fix or delete these users
    public UserDTO ToUserDTO() => new(UserId, Email ?? "", GetMetadata("name"), GetMetadata("last_name"), GetMetadata("address"));

    private string GetMetadata(string key) =>
        UserMetadata.ValueKind == JsonValueKind.Object && UserMetadata.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : "";
}

// What we send to Auth0 to update a user.
// We leave the email out when it's null. Auth0 won't change the email of a social login.
public record Auth0UserPatch(
    [property: JsonPropertyName("email"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string Email,
    [property: JsonPropertyName("user_metadata")] Auth0UserMetadataPatch UserMetadata);

public record Auth0UserMetadataPatch(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("last_name")] string LastName,
    [property: JsonPropertyName("address")] string Address);
