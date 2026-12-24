using ReactMeals_WebApi.Common;
using ReactMeals_WebApi.DTO;

namespace ReactMeals_WebApi.Services.Interfaces;

public interface IOrderService
{
    public Task<Result> CreateOrderAsync(WebOrderDTO dto, string userId, Guid? idempotencyKey);
    public Task<UserOrdersDTO> GetUserOrdersAsync(string userId, int page, int pageSize);
}
