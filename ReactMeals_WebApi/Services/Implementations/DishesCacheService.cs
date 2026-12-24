using Microsoft.EntityFrameworkCore;
using ReactMeals_WebApi.Contexts;
using ReactMeals_WebApi.Models;
using ReactMeals_WebApi.Services.Interfaces;

namespace ReactMeals_WebApi.Services.Implementations;

// Keeps all the dishes in memory. We load them once, before the app takes any requests.
// DishService updates this after every change. We never edit the list, we swap in a new one.
// That way nobody has to wait to read it.
public class DishesCacheService(IServiceScopeFactory serviceScopeFactory) : IDishesCacheService, IHostedService
{
    private volatile List<Dish> _dishes = [];
    private readonly Lock _writeLock = new();

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = serviceScopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<MainDbContext>();
        _dishes = await dbContext.Dishes.AsNoTracking().OrderBy(dish => dish.DishId).ToListAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Dish GetDishById(int dishId) => _dishes.Find(dish => dish.DishId == dishId);

    public Dish GetDishByName(string dishName) =>
        _dishes.Find(dish => string.Equals(dish.Dish_name, dishName, StringComparison.OrdinalIgnoreCase));

    public IReadOnlyList<Dish> GetDishes() => _dishes;

    public void AddCacheEntry(Dish dish)
    {
        lock (_writeLock)
            _dishes = [.. _dishes, dish];
    }

    public void DeleteCacheEntry(int dishId)
    {
        lock (_writeLock)
            _dishes = [.. _dishes.Where(dish => dish.DishId != dishId)];
    }

    public void UpdateCacheEntry(Dish dish)
    {
        lock (_writeLock)
            _dishes = [.. _dishes.Select(current => current.DishId == dish.DishId ? dish : current)];
    }
}
