using Microsoft.EntityFrameworkCore;
using ReactMeals_WebApi.DTO;
using ReactMeals_WebApi.Models;
using System.Net;
using System.Net.Http.Json;

namespace TestProject;

public sealed class UserTests : IDisposable
{
    private readonly ApiFactory _api = new();
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly object Metadata = new { name = "Maria", last_name = "P", address = "Athens" };
    public void Dispose() => _api.Dispose();

    private async Task<User> FindUserAsync(string id)
    {
        using var db = _api.CreateDbContext();
        return await db.Users.SingleOrDefaultAsync(user => user.User_Id == id, Token);
    }

    private static object Details(string id, string email = "a@x", string name = "New") =>
        new { user_id = id, email, name, lastName = "Last", address = "Patra" };

    [Fact]
    public async Task GetUsers_ReturnsEveryPage_IncludingIncompleteUsers()
    {
        for (var i = 0; i < 250; i++)
            _api.Auth0.AddUser($"auth0|{i}", $"{i}@x", Metadata);
        _api.Auth0.AddUser("google-oauth2|1", "g@x");
        _api.Auth0.AddUser("auth0|odd", null, new { name = 5, last_name = new { }, address = "Volos" });

        var users = await _api.CreateAdminClient().GetFromJsonAsync<List<UserDTO>>("api/Users/GetUsers", Token);

        Assert.Equal(252, users.Count);
        Assert.Contains(new UserDTO("auth0|249", "249@x", "Maria", "P", "Athens"), users);
        Assert.Contains(new UserDTO("google-oauth2|1", "g@x", "", "", ""), users);
        Assert.Contains(new UserDTO("auth0|odd", "", "", "", "Volos"), users);
    }

    [Fact]
    public async Task UpdateUser_ChangesAuth0AndTheDatabase_EvenWithoutALocalRow()
    {
        _api.Auth0.AddUser("auth0|a", "a@x", Metadata);
        var response = await _api.CreateAdminClient().PutAsJsonAsync("api/Users/UpdateUser", Details("auth0|a", name: " New "), Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // The email is the same. We should not send it
        Assert.Equal("""{"user_metadata":{"name":"New","last_name":"Last","address":"Patra"}}""", Assert.Single(_api.Auth0.Patches).ToJsonString());
        Assert.Equal("New", (await FindUserAsync("auth0|a")).Name);
    }

    // The real Auth0 is pickier than our fake one.
    // Check exactly what we send, even the "|" in the user ids.
    [Fact]
    public async Task Auth0Requests_AreWellFormed()
    {
        _api.Auth0.AddUser("auth0|a", "a@x", Metadata);
        var admin = _api.CreateAdminClient();
        await admin.GetAsync("api/Users/GetUsers", Token);
        await admin.PutAsJsonAsync("api/Users/UpdateUser", Details("auth0|a"), Token);
        await admin.DeleteAsync("api/Users/DeleteUser/auth0%7Ca", Token);

        Assert.Equal(
        [
            "GET /api/v2/users?page=0&per_page=100&sort=created_at%3a1&fields=user_id%2cemail%2cuser_metadata",
            "GET /api/v2/users/auth0%7Ca?fields=user_id%2cemail%2cuser_metadata",
            "PATCH /api/v2/users/auth0%7Ca",
            "DELETE /api/v2/users/auth0%7Ca"
        ], _api.Auth0.Requests);
    }

    [Fact]
    public async Task UpdateUser_SendsAChangedEmail()
    {
        _api.Auth0.AddUser("auth0|a", "a@x", Metadata);
        await _api.CreateAdminClient().PutAsJsonAsync("api/Users/UpdateUser", Details("auth0|a", "new@x"), Token);
        Assert.Equal("new@x", (string)Assert.Single(_api.Auth0.Patches)["email"]);
    }

    [Fact]
    public async Task UpdateUser_RejectsBlankFieldsAndUnknownUsers()
    {
        _api.Auth0.AddUser("auth0|a", "a@x", Metadata);
        var admin = _api.CreateAdminClient();
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync("api/Users/UpdateUser", Details("auth0|a", name: " "), Token)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync("api/Users/UpdateUser", new { user_id = "auth0|a" }, Token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync("api/Users/UpdateUser", Details("auth0|unknown"), Token)).StatusCode);
        Assert.Empty(_api.Auth0.Patches);
    }

    [Fact]
    public async Task DeleteUser_AnonymizesTheRow_KeepsOrders_AndRejectsTheOldToken()
    {
        await _api.CreateRegistrationClient().PostAsJsonAsync("api/Users/CreateUser", Details("auth0|a"), Token);
        _api.Auth0.AddUser("auth0|a", "a@x", Metadata);
        var user = _api.CreateUserClient("auth0|a");
        await user.OrderAsync(1, 1);

        Assert.Equal(HttpStatusCode.OK, (await _api.CreateAdminClient().DeleteAsync("api/Users/DeleteUser/auth0%7Ca", Token)).StatusCode);

        Assert.Empty(_api.Auth0.Users);
        var row = await FindUserAsync("auth0|a");
        Assert.NotNull(row.DeletedAt);
        Assert.Equal([null, null, null, null], [row.Email, row.Name, row.LastName, row.Address]);
        using (var db = _api.CreateDbContext())
            Assert.Equal(1, await db.Orders.CountAsync(Token));
        Assert.Equal(HttpStatusCode.Forbidden, (await user.OrderAsync(1, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync("api/Dishes/GetUserOrders", Token)).StatusCode);
    }

    [Fact]
    public async Task DeletedUserWithoutALocalRow_IsRejected_ButCanSignUpAgain()
    {
        await _api.CreateAdminClient().DeleteAsync("api/Users/DeleteUser/google-oauth2%7C1", Token);
        Assert.Equal(HttpStatusCode.Forbidden, (await _api.CreateUserClient("google-oauth2|1").OrderAsync(1, 1)).StatusCode);

        // Social logins keep the same id. A newer token means they signed up again
        var again = _api.CreateUserClient("google-oauth2|1", DateTime.UtcNow.AddMinutes(1));
        Assert.Equal(HttpStatusCode.OK, (await again.OrderAsync(1, 1)).StatusCode);
        Assert.Null((await FindUserAsync("google-oauth2|1")).DeletedAt);
    }

    [Fact]
    public async Task DeletedAdmin_LosesAdminAccess()
    {
        var admin = _api.CreateAdminClient();
        Assert.Equal(HttpStatusCode.OK, (await _api.CreateAdminClient("auth0|boss").DeleteAsync("api/Users/DeleteUser/auth0%7Cadmin", Token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("api/Users/GetUsers", Token)).StatusCode);
    }

    [Theory]
    [InlineData("auth0%7Cadmin")]
    [InlineData("%20AUTH0%7Cadmin%20")]
    public async Task Admins_CannotDeleteThemselves(string ownId)
    {
        var admin = _api.CreateAdminClient();
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.DeleteAsync($"api/Users/DeleteUser/{ownId}", Token)).StatusCode);
        Assert.Empty(_api.Auth0.Requests);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("api/Users/GetUsers", Token)).StatusCode);
    }

    [Fact]
    public async Task UserDetails_HaveASizeLimit()
    {
        _api.Auth0.AddUser("auth0|a", "a@x", Metadata);
        var tooLong = Details("auth0|a", name: new string('n', 451));
        Assert.Equal(HttpStatusCode.BadRequest, (await _api.CreateAdminClient().PutAsJsonAsync("api/Users/UpdateUser", tooLong, Token)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _api.CreateRegistrationClient().PostAsJsonAsync("api/Users/CreateUser", tooLong, Token)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _api.CreateAdminClient().DeleteAsync("api/Users/DeleteUser/" + new string('n', 451), Token)).StatusCode);
        Assert.Empty(_api.Auth0.Requests);
    }

    [Fact]
    public async Task CreateUser_CanBeRepeated()
    {
        var client = _api.CreateRegistrationClient();
        for (var i = 0; i < 2; i++)
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("api/Users/CreateUser", Details("auth0|a"), Token)).StatusCode);
        Assert.Equal("a@x", (await FindUserAsync("auth0|a")).Email);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("api/Users/CreateUser", new { email = "a@x" }, Token)).StatusCode);
    }

    [Fact]
    public async Task Auth0Failures_DoNotChangeTheDatabase()
    {
        await _api.CreateRegistrationClient().PostAsJsonAsync("api/Users/CreateUser", Details("auth0|a"), Token);
        _api.Auth0.IsDown = true;
        var admin = _api.CreateAdminClient();
        Assert.Equal(HttpStatusCode.InternalServerError, (await admin.GetAsync("api/Users/GetUsers", Token)).StatusCode);
        Assert.Equal(HttpStatusCode.InternalServerError, (await admin.PutAsJsonAsync("api/Users/UpdateUser", Details("auth0|a", name: "Other"), Token)).StatusCode);
        Assert.Equal(HttpStatusCode.InternalServerError, (await admin.DeleteAsync("api/Users/DeleteUser/auth0%7Ca", Token)).StatusCode);
        var row = await FindUserAsync("auth0|a");
        Assert.Equal("New", row.Name);
        Assert.Null(row.DeletedAt);
    }
}
