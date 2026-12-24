using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ReactMeals_WebApi.Auth;
using ReactMeals_WebApi.Common;
using ReactMeals_WebApi.DTO;
using ReactMeals_WebApi.Models;
using ReactMeals_WebApi.Services.Interfaces;
using System.ComponentModel.DataAnnotations;

namespace ReactMeals_WebApi.Controllers;

[Route("api/[controller]")]
[ApiController]
public class DishesController(ILogger<DishesController> logger, IDishesCacheService cache, IDishService dishService, IOrderService orderService) : ControllerBase
{
    private const int MaxDishRequestSize = 8_000_000;

    // GET api/Dishes/GetDish/{id}
    // Anyone can call this
    [AllowAnonymous]
    [HttpGet("GetDish/{id:int}")]
    public ActionResult<Dish> GetDish(int id)
    {
        var dish = cache.GetDishById(id);
        return dish == null ? NotFound(ErrorMessages.DishNotFound) : dish;
    }

    // GET api/Dishes/GetDishes
    // Anyone can call this
    [AllowAnonymous]
    [HttpGet("GetDishes")]
    public ActionResult<IReadOnlyList<Dish>> GetDishes() => Ok(cache.GetDishes());

    // POST api/Dishes/AddDish
    // Admins only. Adds a new dish
    [Authorize(Policy = PolicyNames.Admin)]
    [HttpPost("AddDish")]
    [RequestSizeLimit(MaxDishRequestSize)]
    public async Task<ActionResult<int>> AddDish([FromBody] AddDishDTO dto)
    {
        var result = await dishService.AddDishAsync(dto);
        if (!result.IsSuccess)
            return LogAndRespond(result);
        LogAdminAction("added", result.Value);
        return result.Value.DishId;
    }

    // PUT api/Dishes/UpdateDish
    // Admins only. Changes a dish
    [Authorize(Policy = PolicyNames.Admin)]
    [HttpPut("UpdateDish")]
    [RequestSizeLimit(MaxDishRequestSize)]
    public async Task<IActionResult> UpdateDish([FromBody] AddDishDTOWithId dto)
    {
        var result = await dishService.UpdateDishAsync(dto);
        if (!result.IsSuccess)
            return LogAndRespond(result);
        LogAdminAction("updated", result.Value);
        return Ok();
    }

    // DELETE api/Dishes/DeleteDish/{id}
    // Admins only. Deletes a dish
    [Authorize(Policy = PolicyNames.Admin)]
    [HttpDelete("DeleteDish/{id:int}")]
    public async Task<IActionResult> DeleteDish(int id)
    {
        var result = await dishService.DeleteDishAsync(id);
        if (!result.IsSuccess)
            return LogAndRespond(result);
        LogAdminAction("deleted", result.Value);
        return Ok();
    }

    // POST api/Dishes/Order
    // Body: { "order": [{ "dishid": 1, "dish_counter": 2 }, ...] }
    // The order always belongs to whoever is logged in.
    // Trying again? Send the same Idempotency-Key and we save the order only once.
    [Authorize]
    [HttpPost("Order")]
    [EnableRateLimiting(PolicyNames.OrderRateLimit)]
    [RequestSizeLimit(64_000)]
    public async Task<IActionResult> CreateOrder([FromBody] WebOrderDTO dto, [FromHeader(Name = "Idempotency-Key")] Guid? idempotencyKey)
    {
        var result = await orderService.CreateOrderAsync(dto, User.GetUserId(), idempotencyKey);
        return result.IsSuccess ? Ok() : LogAndRespond(result);
    }

    // GET api/Dishes/GetUserOrders
    // Your own orders, newest first. You get one page at a time, starting from ?page=1
    [Authorize]
    [HttpGet("GetUserOrders")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<UserOrdersDTO>> GetUserOrders([FromQuery, Range(1, 1_000_000)] int page = 1, [FromQuery, Range(1, 100)] int pageSize = 20) =>
        await orderService.GetUserOrdersAsync(User.GetUserId(), page, pageSize);

    private void LogAdminAction(string action, Dish dish) =>
        logger.LogInformation("Admin {AdminId} {Action} dish {DishId} ({DishName})", User.GetUserId(), action, dish.DishId, dish.Dish_name);

    private ActionResult LogAndRespond(Result result)
    {
        logger.LogWarning("{Action} failed: {Error}", ControllerContext.ActionDescriptor.ActionName, result.Error);
        return this.ToErrorResponse(result);
    }
}
