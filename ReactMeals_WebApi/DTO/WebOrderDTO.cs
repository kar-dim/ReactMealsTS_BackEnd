using System.Text.Json.Serialization;

namespace ReactMeals_WebApi.DTO;

public record WebOrderItemDTO(int DishId, int Dish_counter);

public record WebOrderDTO([property: JsonPropertyName("order")] List<WebOrderItemDTO> Order);
