namespace ReactMeals_WebApi.DTO;

// What GetUserOrders gives back
public record OrderedDish(int DishId, string Dish_name, string Dish_description, decimal Price, int Dish_counter);

public record UserOrder(int Id, OrderedDish[] Dishes, decimal TotalCost);

public record UserOrdersDTO(UserOrder[] Orders, bool HasMore);
