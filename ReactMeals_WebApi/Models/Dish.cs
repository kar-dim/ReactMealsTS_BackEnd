using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

namespace ReactMeals_WebApi.Models;

[Index(nameof(Dish_name), IsUnique = true)]
public class Dish
{
    public const int MaxNameLength = 200;

    [Key]
    public int DishId { get; set; }
    [MaxLength(MaxNameLength)]
    public string Dish_name { get; set; }
    public string Dish_description { get; set; }
    [Precision(18, 2)]
    public decimal Price { get; set; }
    public string Dish_extended_info { get; set; }
    public string Dish_url { get; set; }
}
