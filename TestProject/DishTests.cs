using Microsoft.EntityFrameworkCore;
using ReactMeals_WebApi.Models;
using System.Net;
using System.Net.Http.Json;

namespace TestProject;

public sealed class DishTests : IDisposable
{
    private readonly ApiFactory _api = new();
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly string Jpg = Convert.ToBase64String([0xFF, 0xD8, 0xFF, .. new byte[61]]);
    public void Dispose() => _api.Dispose();

    private static object Dish(string name, string image, int id = 0, decimal price = 5.50m) =>
        new { dishId = id, dish_name = name, dish_description = "d", price, dish_extended_info = "e", dish_image_base64 = image };

    private async Task<Dish> GetDishAsync(int id) =>
        await _api.CreateClient().GetFromJsonAsync<Dish>($"api/Dishes/GetDish/{id}", Token);

    private string[] SavedImages() => [.. Directory.GetFiles(_api.ImagesPath).Select(Path.GetFileName)];

    [Fact]
    public async Task AddUpdateDelete_KeepDatabaseCacheAndImagesInStep()
    {
        var admin = _api.CreateAdminClient();
        var added = await admin.PostAsJsonAsync("api/Dishes/AddDish", Dish("  Moussaka ", Jpg), Token);
        Assert.Equal(HttpStatusCode.OK, added.StatusCode);
        var id = await added.Content.ReadFromJsonAsync<int>(Token);
        var dish = await GetDishAsync(id);
        Assert.Equal("Moussaka", dish.Dish_name);
        Assert.Equal([dish.Dish_url], SavedImages());
        var image = await _api.CreateClient().GetAsync($"dishimages/{dish.Dish_url}", Token);
        Assert.Equal("image/jpeg", image.Content.Headers.ContentType.MediaType);

        // We don't send an image here. The old one should stay
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("api/Dishes/UpdateDish", Dish("Moussaka", null, id, 6m), Token)).StatusCode);
        var updated = await GetDishAsync(id);
        Assert.Equal((6m, dish.Dish_url), (updated.Price, updated.Dish_url));

        // Now we send a new image. The old file should be gone
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("api/Dishes/UpdateDish", Dish("Moussaka", Jpg, id), Token)).StatusCode);
        updated = await GetDishAsync(id);
        Assert.NotEqual(dish.Dish_url, updated.Dish_url);
        Assert.Equal([updated.Dish_url], SavedImages());

        Assert.Equal(HttpStatusCode.OK, (await admin.DeleteAsync($"api/Dishes/DeleteDish/{id}", Token)).StatusCode);
        Assert.Empty(SavedImages());
        Assert.Equal(HttpStatusCode.NotFound, (await _api.CreateClient().GetAsync($"api/Dishes/GetDish/{id}", Token)).StatusCode);
        using var db = _api.CreateDbContext();
        Assert.False(await db.Dishes.AnyAsync(row => row.DishId == id, Token));
    }

    [Fact]
    public async Task AddDish_SameNameInParallel_IsSavedOnce()
    {
        var admin = _api.CreateAdminClient();
        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => admin.PostAsJsonAsync("api/Dishes/AddDish", Dish("Race", Jpg), Token)));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Equal(19, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        Assert.Single(SavedImages());
    }

    [Theory]
    [InlineData("Sushi")]
    [InlineData("sushi ")]
    public async Task DuplicateNames_AreConflicts(string name)
    {
        var admin = _api.CreateAdminClient();
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("api/Dishes/AddDish", Dish(name, Jpg), Token)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync("api/Dishes/UpdateDish", Dish(name, null, 2), Token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("api/Dishes/UpdateDish", Dish(name, null, 1), Token)).StatusCode);
    }

    [Fact]
    public async Task NameAddedOutsideOfTheApp_IsAConflict_AndLeavesNoImage()
    {
        var admin = _api.CreateAdminClient();
        using (var db = _api.CreateDbContext())
        {
            db.Dishes.Add(new Dish { Dish_name = "External", Price = 1 });
            await db.SaveChangesAsync(Token);
        }
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("api/Dishes/AddDish", Dish("External", Jpg), Token)).StatusCode);
        Assert.Empty(SavedImages());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DishDeletedOutsideOfTheApp_IsNotFound_AndLeavesTheMenu(bool update)
    {
        var admin = _api.CreateAdminClient();
        using (var db = _api.CreateDbContext())
            await db.Dishes.Where(dish => dish.DishId == 1).ExecuteDeleteAsync(Token);

        var response = update
            ? await admin.PutAsJsonAsync("api/Dishes/UpdateDish", Dish("Sushi", null, 1), Token)
            : await admin.DeleteAsync("api/Dishes/DeleteDish/1", Token);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("api/Dishes/GetDish/1", Token)).StatusCode);
    }

    [Fact]
    public async Task DeleteDish_WithOrders_IsAConflict()
    {
        await _api.CreateUserClient("auth0|a").OrderAsync(1, 1);
        Assert.Equal(HttpStatusCode.Conflict, (await _api.CreateAdminClient().DeleteAsync("api/Dishes/DeleteDish/1", Token)).StatusCode);
        Assert.Equal("Sushi", (await GetDishAsync(1)).Dish_name);
    }

    public static TheoryData<string, decimal, string> InvalidDishes => new()
    {
        { " ", 1m, Jpg },
        { new string('x', 201), 1m, Jpg },
        { "New", 0m, Jpg },
        { "New", 256.01m, Jpg },
        { "New", 1.001m, Jpg },
        { "New", 1m, null },
        { "New", 1m, "not base64!" },
        { "New", 1m, Convert.ToBase64String("<script>alert(1)</script> and some more text"u8) },
        { "New", 1m, Convert.ToBase64String([0xFF, 0xD8, 0xFF, .. new byte[5_000_000]]) }
    };

    [Theory]
    [InlineData(1_000, 10_000, HttpStatusCode.OK)]
    [InlineData(1_001, 1, HttpStatusCode.BadRequest)]
    [InlineData(1, 10_001, HttpStatusCode.BadRequest)]
    public async Task DishTexts_HaveASizeLimit(int description, int extendedInfo, HttpStatusCode expected)
    {
        var dish = new { dishId = 1, dish_name = "Sushi", price = 1, dish_description = new string('d', description), dish_extended_info = new string('e', extendedInfo) };
        Assert.Equal(expected, (await _api.CreateAdminClient().PutAsJsonAsync("api/Dishes/UpdateDish", dish, Token)).StatusCode);
    }

    [Theory]
    [MemberData(nameof(InvalidDishes), DisableDiscoveryEnumeration = true)]
    public async Task AddDish_RejectsInvalidData(string name, decimal price, string image)
    {
        var response = await _api.CreateAdminClient().PostAsJsonAsync("api/Dishes/AddDish", Dish(name, image, price: price), Token);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(SavedImages());
    }
}
