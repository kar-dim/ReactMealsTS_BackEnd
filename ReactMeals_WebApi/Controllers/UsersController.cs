using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ReactMeals_WebApi.Auth;
using ReactMeals_WebApi.Common;
using ReactMeals_WebApi.DTO;
using ReactMeals_WebApi.Repositories;
using ReactMeals_WebApi.Services.Interfaces;
using System.ComponentModel.DataAnnotations;

namespace ReactMeals_WebApi.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize(Policy = PolicyNames.Admin)]
[RequestSizeLimit(64_000)]
public class UsersController(UserRepository userRepository, IAuth0ManagementClient auth0, ILogger<UsersController> logger) : ControllerBase
{
    // GET api/Users/GetUsers
    // Admins only. Lists the users
    [HttpGet("GetUsers")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<List<UserDTO>>> GetUsers(CancellationToken cancellationToken)
    {
        var result = await auth0.GetUsersAsync(cancellationToken);
        return result.IsSuccess ? result.Value : this.ToErrorResponse(result);
    }

    // PUT api/Users/UpdateUser
    // Admins only. Changes a user's details
    [HttpPut("UpdateUser")]
    public async Task<IActionResult> UpdateUser([FromBody] UserDTO dto)
    {
        var user = dto.Trimmed();
        if (!user.IsComplete)
            return BadRequest(ErrorMessages.BadUserRequest);
        if (user.IsTooLong)
            return BadRequest(ErrorMessages.UserDetailsTooLong);

        var result = await auth0.UpdateUserAsync(user);
        if (!result.IsSuccess)
            return this.ToErrorResponse(result);
        await userRepository.SaveDetailsAsync(user);
        logger.LogInformation("Admin {AdminId} updated user {UserId}", User.GetUserId(), user.UserId);
        return Ok();
    }

    // DELETE api/Users/DeleteUser/{userId}
    // Admins only. Removes the user from Auth0 and clears their details here. Their orders stay
    [HttpDelete("DeleteUser/{userId}")]
    public async Task<IActionResult> DeleteUser([MaxLength(UserDTO.MaxFieldLength)] string userId)
    {
        userId = userId.Trim();
        // Admins can't lock themselves out by mistake
        if (string.Equals(userId, User.GetUserId(), StringComparison.OrdinalIgnoreCase))
            return BadRequest(ErrorMessages.CannotDeleteYourself);

        var result = await auth0.DeleteUserAsync(userId);
        if (!result.IsSuccess)
            return this.ToErrorResponse(result);
        await userRepository.AnonymizeAsync(userId);
        logger.LogInformation("Admin {AdminId} deleted user {UserId}", User.GetUserId(), userId);
        return Ok();
    }
}
