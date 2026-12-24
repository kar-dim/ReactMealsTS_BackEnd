using Microsoft.EntityFrameworkCore;

namespace ReactMeals_WebApi.Models;

public class WebOrderItem
{
    public int Id { get; set; }
    // The dish they ordered
    public int DishId { get; set; }
    public Dish Dish { get; set; } // Used by EF
    // The order this belongs to (EF finds the link by its name)
    public int WebOrderId { get; set; }
    public WebOrder WebOrder { get; set; } // Used by EF
    public int Dish_counter { get; set; }
    // What the dish looked like when they ordered it
    public string Dish_name { get; set; }
    public string Dish_description { get; set; }
    [Precision(18, 2)]
    public decimal Price { get; set; }
}

// The second index skips orders without a key. That's why UserId also has its own index
[Index(nameof(UserId))]
[Index(nameof(UserId), nameof(IdempotencyKey), IsUnique = true)]
public class WebOrder
{
    public int Id { get; set; }
    [Precision(18, 2)]
    public decimal TotalCost { get; set; }
    public ICollection<WebOrderItem> Order { get; set; }
    public User User { get; set; } // Used by EF
    public string UserId { get; set; } // Who ordered it (EF finds the link by its name)
    // The client picks this key. If it tries again with the same one, we don't save the order twice
    public Guid? IdempotencyKey { get; set; }
}
