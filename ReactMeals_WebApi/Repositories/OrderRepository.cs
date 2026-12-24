using Microsoft.EntityFrameworkCore;
using ReactMeals_WebApi.Contexts;
using ReactMeals_WebApi.DTO;
using ReactMeals_WebApi.Models;

namespace ReactMeals_WebApi.Repositories;

public class OrderRepository(MainDbContext context)
{
    public Task AddAsync(WebOrder order)
    {
        context.Orders.Add(order);
        return context.SaveChangesAsync();
    }

    // The order we already saved with this key, or null if there is none
    public Task<WebOrder> FindByIdempotencyKeyAsync(string userId, Guid key) =>
        context.Orders.AsNoTracking()
            .Include(order => order.Order)
            .FirstOrDefaultAsync(order => order.UserId == userId && order.IdempotencyKey == key);

    public async Task<bool> AllDishesExistAsync(ICollection<int> dishIds) =>
        await context.Dishes.CountAsync(dish => dishIds.Contains(dish.DishId)) == dishIds.Count;

    // Newest first
    public Task<List<UserOrder>> GetUserOrdersAsync(string userId, int skip, int take) =>
        context.Orders.AsNoTracking()
            .Where(order => order.UserId == userId)
            .OrderByDescending(order => order.Id)
            .Skip(skip)
            .Take(take)
            .Select(order => new UserOrder(
                order.Id,
                order.Order
                    .OrderBy(item => item.Id)
                    .Select(item => new OrderedDish(item.DishId, item.Dish_name, item.Dish_description, item.Price, item.Dish_counter))
                    .ToArray(),
                order.TotalCost))
            .ToListAsync();
}
