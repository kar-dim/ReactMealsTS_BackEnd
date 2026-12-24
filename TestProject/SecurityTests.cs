using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Net.Http.Json;

namespace TestProject;

public sealed class SecurityTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("GET", "api/Users/GetUsers")]
    [InlineData("PUT", "api/Users/UpdateUser")]
    [InlineData("DELETE", "api/Users/DeleteUser/x")]
    [InlineData("POST", "api/Dishes/AddDish")]
    [InlineData("PUT", "api/Dishes/UpdateDish")]
    [InlineData("DELETE", "api/Dishes/DeleteDish/1")]
    public async Task AdminEndpoints_RejectEveryoneElse(string method, string url)
    {
        using var api = new ApiFactory();
        Task<HttpResponseMessage> Send(HttpClient client) =>
            client.SendAsync(new HttpRequestMessage(new HttpMethod(method), url) { Content = JsonContent.Create(new { }) }, Token);

        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(api.CreateClient())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(api.CreateUserClient("auth0|a"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(api.CreateRegistrationClient())).StatusCode);
    }

    [Fact]
    public async Task CreateUser_AcceptsOnlyTheRegistrationClient()
    {
        using var api = new ApiFactory();
        async Task<HttpStatusCode> Send(HttpClient client) =>
            (await client.PostAsJsonAsync("api/Users/CreateUser", new { user_id = "auth0|a", email = "a@x" }, Token)).StatusCode;

        Assert.Equal(HttpStatusCode.Unauthorized, await Send(api.CreateClient()));
        Assert.Equal(HttpStatusCode.Unauthorized, await Send(api.CreateAdminClient()));
        Assert.Equal(HttpStatusCode.Forbidden, await Send(api.CreateRegistrationClient("other-client")));
        Assert.Equal(HttpStatusCode.OK, await Send(api.CreateRegistrationClient()));
    }

    [Fact]
    public async Task PublicAndUserEndpoints_NeedTheRightLogin()
    {
        using var api = new ApiFactory();
        Assert.Equal(HttpStatusCode.OK, (await api.CreateClient().GetAsync("api/Dishes/GetDishes", Token)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().OrderAsync(1, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().GetAsync("api/Dishes/GetUserOrders", Token)).StatusCode);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    public async Task UnexpectedErrors_HideDetails_AndKeepCorsHeaders(string environment)
    {
        using var api = new ApiFactory(environment);
        var client = api.CreateUserClient("auth0|a");
        using (var db = api.CreateDbContext())
            await db.Database.ExecuteSqlRawAsync("DROP TABLE OrderItems; DROP TABLE Orders;", Token);
        client.DefaultRequestHeaders.Add("Origin", "http://localhost:3000");
        client.DefaultRequestHeaders.Add("Accept", "text/html, application/json");

        var response = await client.GetAsync("api/Dishes/GetUserOrders", Token);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("http://localhost:3000", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
        var body = await response.Content.ReadAsStringAsync(Token);
        Assert.DoesNotContain("Orders", body);
        Assert.DoesNotContain("Exception", body);
    }

    [Fact]
    public async Task EveryoneHasTheirOwnRequestLimit()
    {
        using var api = new ApiFactory();
        async Task<int> CountAccepted(HttpClient client, string url)
        {
            var responses = await Task.WhenAll(Enumerable.Range(0, 130).Select(_ => client.GetAsync(url, Token)));
            Assert.All(responses, response => Assert.Contains(response.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.TooManyRequests }));
            return responses.Count(response => response.StatusCode == HttpStatusCode.OK);
        }

        Assert.Equal(120, await CountAccepted(api.CreateUserClient("auth0|a"), "api/Dishes/GetUserOrders"));
        Assert.Equal(120, await CountAccepted(api.CreateClient(), "api/Dishes/GetDishes"));
        Assert.Equal(HttpStatusCode.OK, (await api.CreateUserClient("auth0|b").GetAsync("api/Dishes/GetUserOrders", Token)).StatusCode);
    }

    [Fact]
    public async Task PrivateData_IsNeverStoredByTheBrowser()
    {
        using var api = new ApiFactory();
        Assert.True((await api.CreateUserClient("auth0|a").GetAsync("api/Dishes/GetUserOrders", Token)).Headers.CacheControl.NoStore);
        Assert.True((await api.CreateAdminClient().GetAsync("api/Users/GetUsers", Token)).Headers.CacheControl.NoStore);
    }

    [Theory]
    [InlineData("http://localhost:3000", true)]
    [InlineData("https://react-meals.example", false)]
    public async Task Cors_TrustsOnlyLocalFrontends(string origin, bool isTrusted)
    {
        using var api = new ApiFactory();
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Add("Origin", origin);
        var response = await client.GetAsync("api/Dishes/GetDishes", Token);
        Assert.Equal(isTrusted, response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    // ngrok makes the API public. It must never start by accident
    [Theory]
    [InlineData("Development", null, false)]
    [InlineData("Development", "true", true)]
    [InlineData("Production", "true", false)]
    public void Ngrok_StaysOffUnlessYouTurnItOn(string environment, string enabled, bool starts)
    {
        using var api = new ApiFactory(environment, enabled);
        api.CreateClient();
        Assert.Equal(starts, api.StartsNgrok);
    }

    [Fact]
    public async Task Cors_AllowsTheIdempotencyKeyHeader()
    {
        using var api = new ApiFactory();
        var request = new HttpRequestMessage(HttpMethod.Options, "api/Dishes/Order");
        request.Headers.Add("Origin", "http://localhost:3000");
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", "authorization,content-type,idempotency-key");
        var response = await api.CreateClient().SendAsync(request, Token);
        Assert.Contains("Idempotency-Key", string.Join(',', response.Headers.GetValues("Access-Control-Allow-Headers")));
    }
}
