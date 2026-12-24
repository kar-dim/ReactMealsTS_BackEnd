using Microsoft.EntityFrameworkCore;
using ReactMeals_WebApi.DTO;
using ReactMeals_WebApi.Models;
using System.Net;
using System.Net.Http.Json;

namespace TestProject;

public sealed class OrderTests : IDisposable
{
    private readonly ApiFactory _api = new();
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    public void Dispose() => _api.Dispose();

    [Fact]
    public async Task Order_AddsUpDuplicateLines_AndUsesOurPrices()
    {
        var body = new { order = new object[] { new { dishid = 1, dish_counter = 2, price = 0.01 }, new { dishid = 1, dish_counter = 3 }, new { dishid = 2, dish_counter = 1 } } };
        var response = await _api.CreateUserClient("auth0|a").PostAsJsonAsync("api/Dishes/Order", body, Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var db = _api.CreateDbContext();
        var order = await db.Orders.Include(order => order.Order).SingleAsync(Token);
        Assert.Equal(51.85m, order.TotalCost);
        Assert.Equal([(1, 5, "Sushi", 8.37m), (2, 1, "Pastitsio", 10.00m)],
            order.Order.OrderBy(item => item.DishId).Select(item => (item.DishId, item.Dish_counter, item.Dish_name, item.Price)));
    }

    [Fact]
    public async Task Order_RateLimitIsPerUser()
    {
        var first = _api.CreateUserClient("auth0|a");
        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.OK, (await first.OrderAsync(1, 1)).StatusCode);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await first.OrderAsync(1, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _api.CreateUserClient("auth0|b").OrderAsync(1, 1)).StatusCode);
    }

    [Fact]
    public async Task Order_CreatesTheMissingLocalUser()
    {
        Assert.Equal(HttpStatusCode.OK, (await _api.CreateUserClient("auth0|not-synced").OrderAsync(1, 1)).StatusCode);

        using var db = _api.CreateDbContext();
        Assert.True(await db.Users.AnyAsync(user => user.User_Id == "auth0|not-synced", Token));
    }

    [Fact]
    public async Task Order_ParallelFirstOrdersOfAMissingUser_AllSucceed()
    {
        var client = _api.CreateUserClient("auth0|new");
        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => client.OrderAsync(1, 1)));
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
    }

    [Theory]
    [InlineData(1, 100, HttpStatusCode.OK)]
    [InlineData(1, 101, HttpStatusCode.BadRequest)]
    [InlineData(1, int.MaxValue, HttpStatusCode.BadRequest)]
    [InlineData(1, 0, HttpStatusCode.BadRequest)]
    [InlineData(1, -1, HttpStatusCode.BadRequest)]
    [InlineData(999, 1, HttpStatusCode.BadRequest)]
    public async Task Order_ValidatesDishAndQuantity(int dishId, int quantity, HttpStatusCode expected) =>
        Assert.Equal(expected, (await _api.CreateUserClient("auth0|a").OrderAsync(dishId, quantity)).StatusCode);

    [Theory]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("""{"order":[]}""")]
    [InlineData("""{"order":[null]}""")]
    [InlineData("""{"order":[{"dishid":1,"dish_counter":60},{"dishid":1,"dish_counter":60}]}""")]
    [InlineData("""{"order":[{"dishid":1,"dish_counter":2147483647},{"dishid":1,"dish_counter":2147483647}]}""")]
    public async Task Order_RejectsBadBodies(string json)
    {
        var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await _api.CreateUserClient("auth0|a").PostAsync("api/Dishes/Order", content, Token);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Order_RepeatedWithTheSameKey_IsSavedOnce()
    {
        var key = Guid.NewGuid();
        var client = _api.CreateUserClient("auth0|a");
        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => client.OrderAsync(1, 2, key)));
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));

        // Same key but a different cart? We must say no, not quietly ignore the new cart
        Assert.Equal(HttpStatusCode.Conflict, (await client.OrderAsync(1, 3, key)).StatusCode);
        // Another user can use the same key
        Assert.Equal(HttpStatusCode.OK, (await _api.CreateUserClient("auth0|b").OrderAsync(1, 2, key)).StatusCode);

        using var db = _api.CreateDbContext();
        Assert.Equal(1, await db.Orders.CountAsync(order => order.UserId == "auth0|a", Token));
        Assert.Equal(1, await db.Orders.CountAsync(order => order.UserId == "auth0|b", Token));
    }

    [Fact]
    public async Task Order_WithoutKey_IsSavedEveryTime()
    {
        var client = _api.CreateUserClient("auth0|a");
        await client.OrderAsync(1, 1);
        await client.OrderAsync(1, 1);
        using var db = _api.CreateDbContext();
        Assert.Equal(2, await db.Orders.CountAsync(Token));
    }

    [Fact]
    public async Task Order_InvalidKey_IsRejected()
    {
        var client = _api.CreateUserClient("auth0|a");
        client.DefaultRequestHeaders.Add("Idempotency-Key", "not-a-guid");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.OrderAsync(1, 1)).StatusCode);
    }

    [Fact]
    public async Task GetUserOrders_ReturnsOwnOrdersNewestFirst_PageByPage()
    {
        var client = _api.CreateUserClient("auth0|a");
        for (var quantity = 1; quantity <= 3; quantity++)
            await client.OrderAsync(1, quantity);
        await _api.CreateUserClient("auth0|b").OrderAsync(1, 50);

        var all = await client.GetFromJsonAsync<UserOrdersDTO>("api/Dishes/GetUserOrders", Token);
        Assert.Equal([3, 2, 1], all.Orders.Select(order => order.Dishes.Single().Dish_counter));
        Assert.False(all.HasMore);

        var first = await client.GetFromJsonAsync<UserOrdersDTO>("api/Dishes/GetUserOrders?page=1&pageSize=2", Token);
        Assert.Equal([3, 2], first.Orders.Select(order => order.Dishes.Single().Dish_counter));
        Assert.True(first.HasMore);

        var second = await client.GetFromJsonAsync<UserOrdersDTO>("api/Dishes/GetUserOrders?page=2&pageSize=2", Token);
        Assert.Equal([1], second.Orders.Select(order => order.Dishes.Single().Dish_counter));
        Assert.False(second.HasMore);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("api/Dishes/GetUserOrders?page=0", Token)).StatusCode);
    }

    [Fact]
    public async Task GetUserOrders_NeverReturnsEverythingAtOnce()
    {
        using (var db = _api.CreateDbContext())
        {
            db.Users.Add(new User { User_Id = "auth0|a" });
            db.Orders.AddRange(Enumerable.Range(0, 25).Select(_ => new WebOrder { UserId = "auth0|a", Order = [new WebOrderItem { DishId = 1, Dish_counter = 1 }] }));
            await db.SaveChangesAsync(Token);
        }
        var orders = await _api.CreateUserClient("auth0|a").GetFromJsonAsync<UserOrdersDTO>("api/Dishes/GetUserOrders", Token);
        Assert.Equal(20, orders.Orders.Length);
        Assert.True(orders.HasMore);
    }

    // The frontend needs these exact names
    [Fact]
    public async Task GetUserOrders_KeepsTheJsonContract()
    {
        var client = _api.CreateUserClient("auth0|a");
        await client.OrderAsync(1, 2);
        var json = await client.GetStringAsync("api/Dishes/GetUserOrders", Token);
        Assert.Equal("""{"orders":[{"id":1,"dishes":[{"dishId":1,"dish_name":"Sushi","dish_description":"Best sushi","price":8.37,"dish_counter":2}],"totalCost":16.74}],"hasMore":false}""", json);
    }
}
