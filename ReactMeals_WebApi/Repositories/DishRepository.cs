using Microsoft.EntityFrameworkCore;
using ReactMeals_WebApi.Contexts;
using ReactMeals_WebApi.Models;

namespace ReactMeals_WebApi.Repositories;

public class DishRepository(MainDbContext context)
{
    public Task<bool> HasOrdersAsync(int dishId) =>
        context.OrderItems.AnyAsync(item => item.DishId == dishId);

    public Task<bool> IsImageUsedAsync(string fileName) =>
        context.Dishes.AnyAsync(dish => dish.Dish_url == fileName);

    public Task<bool> IsNameTakenAsync(string name, int exceptDishId) =>
        context.Dishes.AnyAsync(dish => dish.Dish_name == name && dish.DishId != exceptDishId);

    public Task AddAsync(Dish dish)
    {
        context.Dishes.Add(dish);
        return context.SaveChangesAsync();
    }

    public Task UpdateAsync(Dish dish)
    {
        context.Dishes.Update(dish);
        return context.SaveChangesAsync();
    }

    public Task RemoveAsync(Dish dish)
    {
        context.Dishes.Remove(dish);
        return context.SaveChangesAsync();
    }
}
