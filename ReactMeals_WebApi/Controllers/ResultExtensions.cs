using Microsoft.AspNetCore.Mvc;
using ReactMeals_WebApi.Common;

namespace ReactMeals_WebApi.Controllers;

public static class ResultExtensions
{
    // Turns a failed result into the right HTTP error
    public static ActionResult ToErrorResponse(this ControllerBase controller, Result result) => result.Kind switch
    {
        ErrorKind.Validation => controller.BadRequest(result.Error),
        ErrorKind.NotFound => controller.NotFound(result.Error),
        ErrorKind.Conflict => controller.Conflict(result.Error),
        _ => controller.Problem(result.Error)
    };
}
