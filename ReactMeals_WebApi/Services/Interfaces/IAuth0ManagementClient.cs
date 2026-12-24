using ReactMeals_WebApi.Common;
using ReactMeals_WebApi.DTO;

namespace ReactMeals_WebApi.Services.Interfaces;

// Manages our users in Auth0
public interface IAuth0ManagementClient
{
    public Task<Result<List<UserDTO>>> GetUsersAsync(CancellationToken cancellationToken);
    // You can't cancel these two. Stopping halfway could leave Auth0 and our database out of sync.
    public Task<Result> UpdateUserAsync(UserDTO user);
    public Task<Result> DeleteUserAsync(string userId);
}
