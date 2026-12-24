using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ReactMeals_WebApi.Auth;
using ReactMeals_WebApi.Common;
using ReactMeals_WebApi.DTO;
using ReactMeals_WebApi.Repositories;

namespace ReactMeals_WebApi.Controllers;

// This has its own controller because Auth0 calls it, not an admin
[Route("api/Users")]
[ApiController]
[Authorize(AuthenticationSchemes = PolicyNames.RegistrationScheme, Policy = PolicyNames.RegistrationClient)]
[RequestSizeLimit(64_000)]
public class RegistrationController(UserRepository userRepository, ILogger<RegistrationController> logger) : ControllerBase
{
    // POST api/Users/CreateUser
    // Auth0 calls this when someone signs up. Calling it twice is fine
    [HttpPost("CreateUser")]
    public async Task<ActionResult<UserDTO>> CreateUser([FromBody] UserDTO user)
    {
        if (string.IsNullOrWhiteSpace(user.UserId) || string.IsNullOrWhiteSpace(user.Email))
            return BadRequest(ErrorMessages.BadUserRequest);
        if (user.IsTooLong)
            return BadRequest(ErrorMessages.UserDetailsTooLong);
        await userRepository.SaveDetailsAsync(user);
        logger.LogInformation("New user registered from Auth0");
        return user;
    }
}
