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
        return result.IsSuccess ? Ok(result.Value.DishId) : LogAndRespond(result);
    }

    // PUT api/Dishes/UpdateDish
    // Admins only. Changes a dish
    [Authorize(Policy = PolicyNames.Admin)]
    [HttpPut("UpdateDish")]
    [RequestSizeLimit(MaxDishRequestSize)]
    public async Task<IActionResult> UpdateDish([FromBody] AddDishDTOWithId dto)
    {
        var result = await dishService.UpdateDishAsync(dto);
        return result.IsSuccess ? Ok() : LogAndRespond(result);
    }

    // DELETE api/Dishes/DeleteDish/{id}
    // Admins only. Deletes a dish
    [Authorize(Policy = PolicyNames.Admin)]
    [HttpDelete("DeleteDish/{id:int}")]
    public async Task<IActionResult> DeleteDish(int id)
    {
        var result = await dishService.DeleteDishAsync(id);
        return result.IsSuccess ? Ok() : LogAndRespond(result);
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
    // Your own orders. Add ?page=1 to get them page by page
    [Authorize]
    [HttpGet("GetUserOrders")]
    public async Task<ActionResult<UserOrdersDTO>> GetUserOrders([FromQuery, Range(1, 1_000_000)] int? page, [FromQuery, Range(1, 100)] int pageSize = 20) =>
        await orderService.GetUserOrdersAsync(User.GetUserId(), page, pageSize);

    private ActionResult LogAndRespond(Result result)
    {
        logger.LogWarning("{Action} failed: {Error}", ControllerContext.ActionDescriptor.ActionName, result.Error);
        return this.ToErrorResponse(result);
    }
}
