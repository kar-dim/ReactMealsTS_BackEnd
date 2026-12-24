using Microsoft.AspNetCore.Authorization;
using ReactMeals_WebApi.Repositories;

namespace ReactMeals_WebApi.Auth;

// A token keeps working until it expires, even after we delete the user.
// This check stops deleted users right away.
public class ActiveUserRequirement : IAuthorizationRequirement;

public class ActiveUserHandler(UserRepository userRepository) : AuthorizationHandler<ActiveUserRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, ActiveUserRequirement requirement)
    {
        var userId = context.User.GetUserId();
        if (userId == null)
            return;

        var deletedAt = await userRepository.GetDeletedAtAsync(userId);
        // A newer token means the user signed up again (social logins keep the same id)
        if (deletedAt == null || context.User.GetIssuedAt() > deletedAt)
            context.Succeed(requirement);
    }
}
