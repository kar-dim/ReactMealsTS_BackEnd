using System.Text.Json.Serialization;

namespace ReactMeals_WebApi.DTO;

public record AddDishDTO(
    [property: JsonPropertyName("dish_name")] string DishName,
    [property: JsonPropertyName("dish_description")] string DishDescription,
    [property: JsonPropertyName("price")] decimal Price,
    [property: JsonPropertyName("dish_extended_info")] string DishExtendedInfo,
    [property: JsonPropertyName("dish_image_base64")] string DishImageBase64);

public record AddDishDTOWithId(int DishId, string DishName, string DishDescription, decimal Price, string DishExtendedInfo, string DishImageBase64)
    : AddDishDTO(DishName, DishDescription, Price, DishExtendedInfo, DishImageBase64);
