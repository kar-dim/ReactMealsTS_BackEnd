using ReactMeals_WebApi.Models;

namespace ReactMeals_WebApi.Services.Interfaces;

public interface IDishesCacheService
{
    public Dish GetDishById(int dishId);
    public Dish GetDishByName(string dishName);
    public IReadOnlyList<Dish> GetDishes();
    public void AddCacheEntry(Dish dish);
    public void DeleteCacheEntry(int dishId);
    public void UpdateCacheEntry(Dish dish);
}
