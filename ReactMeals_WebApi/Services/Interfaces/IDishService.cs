using ReactMeals_WebApi.Common;
using ReactMeals_WebApi.DTO;
using ReactMeals_WebApi.Models;

namespace ReactMeals_WebApi.Services.Interfaces;

public interface IDishService
{
    public Task<Result<Dish>> AddDishAsync(AddDishDTO dto);
    public Task<Result<Dish>> UpdateDishAsync(AddDishDTOWithId dto);
    public Task<Result<Dish>> DeleteDishAsync(int id);
}
