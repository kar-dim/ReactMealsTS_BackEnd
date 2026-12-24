using Microsoft.EntityFrameworkCore;
using ReactMeals_WebApi.Models;

namespace ReactMeals_WebApi.Contexts;

public class MainDbContext(DbContextOptions<MainDbContext> options) : DbContext(options)
{
    public DbSet<WebOrderItem> OrderItems { get; set; }
    public DbSet<WebOrder> Orders { get; set; }
    public DbSet<Dish> Dishes { get; set; }
    public DbSet<User> Users { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WebOrderItem>()
            .HasOne(item => item.Dish)
            .WithMany()
            .HasForeignKey(item => item.DishId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
