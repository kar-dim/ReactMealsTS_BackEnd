using Microsoft.EntityFrameworkCore;
using ReactMeals_WebApi.Common;
using ReactMeals_WebApi.DTO;
using ReactMeals_WebApi.Models;
using ReactMeals_WebApi.Repositories;
using ReactMeals_WebApi.Services.Interfaces;

namespace ReactMeals_WebApi.Services.Implementations;

public class OrderService(IDishesCacheService cache, OrderRepository orderRepo, UserRepository userRepo) : IOrderService
{
    private const int MaxOrderLines = 100;
    private const int MaxQuantityPerDish = 100;
    // Auth0 ids that end like this belong to apps, not to people
    private const string MachineClientSuffix = "@clients";

    // Saves a new order
    public async Task<Result> CreateOrderAsync(WebOrderDTO dto, string userId, Guid? idempotencyKey)
    {
        if (dto?.Order == null || dto.Order.Count is 0 or > MaxOrderLines || userId.EndsWith(MachineClientSuffix) ||
            dto.Order.Any(item => item == null || item.DishId <= 0 || item.Dish_counter <= 0))
            return Result.Failure(ErrorKind.Validation, ErrorMessages.BadOrderRequest);

        // The same dish can show up more than once. Add them together
        var quantities = dto.Order
            .GroupBy(item => item.DishId)
            .ToDictionary(group => group.Key, group => group.Sum(item => (long)item.Dish_counter));
        if (quantities.Values.Any(quantity => quantity > MaxQuantityPerDish))
            return Result.Failure(ErrorKind.Validation, $"You can order up to {MaxQuantityPerDish} of each dish");

        if (await FindPreviousAttemptAsync(userId, idempotencyKey, quantities) is { } previousResult)
            return previousResult;

        // Always use our own names and prices. Never trust the ones in the request
        List<WebOrderItem> items = [];
        foreach (var (dishId, quantity) in quantities)
        {
            var dish = cache.GetDishById(dishId);
            if (dish == null || dish.Price <= 0)
                return Result.Failure(ErrorKind.Validation, ErrorMessages.OrderDishUnavailable);
            items.Add(new WebOrderItem
            {
                DishId = dishId,
                Dish_counter = (int)quantity,
                Dish_name = dish.Dish_name,
                Dish_description = dish.Dish_description,
                Price = dish.Price
            });
        }

        await userRepo.EnsureExistsAsync(userId);
        try
        {
            await orderRepo.AddAsync(new WebOrder
            {
                UserId = userId,
                IdempotencyKey = idempotencyKey,
                Order = items,
                TotalCost = items.Sum(item => item.Price * item.Dish_counter)
            });
        }
        catch (DbUpdateException)
        {
            // The same order came in twice, and the other one was saved first
            if (await FindPreviousAttemptAsync(userId, idempotencyKey, quantities) is { } parallelResult)
                return parallelResult;
            // Someone just deleted one of the dishes
            if (!await orderRepo.AllDishesExistAsync(quantities.Keys))
                return Result.Failure(ErrorKind.Validation, ErrorMessages.OrderDishUnavailable);
            throw;
        }
        return Result.Success();
    }

    // Gets the user's orders
    public async Task<UserOrdersDTO> GetUserOrdersAsync(string userId, int? page, int pageSize)
    {
        if (page == null)
            return new UserOrdersDTO([.. await orderRepo.GetUserOrdersAsync(userId, 0, int.MaxValue)], false);

        // Ask for one extra order. If we get it, there is another page
        var orders = await orderRepo.GetUserOrdersAsync(userId, (page.Value - 1) * pageSize, pageSize + 1);
        return new UserOrdersDTO([.. orders.Take(pageSize)], orders.Count > pageSize);
    }

    // Did we already save an order with this key? If not, you get null
    private async Task<Result> FindPreviousAttemptAsync(string userId, Guid? idempotencyKey, Dictionary<int, long> quantities)
    {
        if (idempotencyKey == null)
            return null;
        var order = await orderRepo.FindByIdempotencyKeyAsync(userId, idempotencyKey.Value);
        if (order == null)
            return null;
        var isSameOrder = order.Order.Count == quantities.Count &&
            order.Order.All(item => quantities.TryGetValue(item.DishId, out var quantity) && quantity == item.Dish_counter);
        return isSameOrder ? Result.Success() : Result.Failure(ErrorKind.Conflict, ErrorMessages.OrderKeyReused);
    }
}
