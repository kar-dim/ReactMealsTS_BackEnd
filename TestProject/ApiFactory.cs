using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using ReactMeals_WebApi.Auth;
using ReactMeals_WebApi.Contexts;
using ReactMeals_WebApi.Controllers;
using ReactMeals_WebApi.Models;
using ReactMeals_WebApi.Services.Implementations;
using ReactMeals_WebApi.Services.Interfaces;
using RestSharp;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;

namespace TestProject;

// Runs the real app, but with a temporary SQLite database, a fake Auth0 and test tokens
public sealed class ApiFactory : WebApplicationFactory<DishesController>
{
    private const string Issuer = "https://auth0.invalid/";
    public const string UserAudience = "https://jimmys/api";
    public const string RegistrationAudience = "https://jimmys/registeruser/api";
    public const string RegistrationClientId = "registration-client";
    private static readonly SymmetricSecurityKey SigningKey = new(Encoding.UTF8.GetBytes(new string('k', 64)));

    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("reactmeals-tests-");
    private readonly string _environment;
    private readonly string _ngrokEnabled;

    public FakeAuth0 Auth0 { get; } = new();
    private string ConnectionString => $"Data Source={Path.Combine(_directory.FullName, "test.db")}";
    public bool StartsNgrok { get; private set; }
    public string ImagesPath => Path.Combine(_directory.FullName, "images");

    // You start with two dishes: Sushi (id 1, costs 8.37) and Pastitsio (id 2, costs 10.00)
    // Leave ngrokEnabled empty to use the value from appsettings.json
    public ApiFactory(string environment = "Production", string ngrokEnabled = null)
    {
        _environment = environment;
        _ngrokEnabled = ngrokEnabled;
        using var db = CreateDbContext();
        db.Database.EnsureCreated();
        db.Dishes.AddRange(
            new Dish { DishId = 1, Dish_name = "Sushi", Dish_description = "Best sushi", Price = 8.37m, Dish_url = "sushi.jpg" },
            new Dish { DishId = 2, Dish_name = "Pastitsio", Dish_description = "Greek", Price = 10.00m, Dish_url = "pastitsio.jpg" });
        db.SaveChanges();
    }

    public MainDbContext CreateDbContext() => new((DbContextOptions<MainDbContext>)Configure(new DbContextOptionsBuilder<MainDbContext>()).Options);

    private DbContextOptionsBuilder Configure(DbContextOptionsBuilder options) =>
        options.UseSqlite(ConnectionString);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environment);
        builder.UseSetting("Auth0:M2M_ClientSecret", "test");
        builder.UseSetting("Auth0:Domain", "auth0.invalid");
        builder.UseSetting("Auth0:M2M_Domain", "auth0.invalid");
        builder.UseSetting("Auth0:M2M_RegistrationClientID", RegistrationClientId);
        builder.UseSetting("Images:Directory", ImagesPath);
        if (_ngrokEnabled != null)
            builder.UseSetting("ngrok:enabled", _ngrokEnabled);
        builder.ConfigureLogging(logging => logging.ClearProviders());
        builder.ConfigureTestServices(services =>
        {
            StartsNgrok = services.Any(service => service.ImplementationType == typeof(NgrokTunnelService));
            // Only load the dishes at startup. We don't want real Auth0 calls or ngrok in our tests
            services.RemoveAll<IHostedService>();
            services.AddHostedService(provider => provider.GetRequiredService<DishesCacheService>());
            services.AddSingleton<IJwtRenewalService, StubManagementToken>();
            services.AddSingleton(new RestClient(new HttpClient(Auth0), new RestClientOptions(Issuer)));

            services.RemoveAll<DbContextOptions<MainDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<MainDbContext>>();
            services.AddDbContext<MainDbContext>(options => Configure(options));

            var auth0Metadata = new OpenIdConnectConfiguration { Issuer = Issuer, SigningKeys = { SigningKey } };
            foreach (var scheme in new[] { PolicyNames.DefaultScheme, PolicyNames.RegistrationScheme })
                services.PostConfigure<JwtBearerOptions>(scheme, options =>
                    options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(auth0Metadata));
        });
    }

    public HttpClient CreateUserClient(string userId, DateTime? issuedAt = null) => CreateClient(userId, UserAudience, "spa", [], issuedAt);
    public HttpClient CreateAdminClient(string userId = "auth0|admin") => CreateClient(userId, UserAudience, "spa", ["admin:admin"]);
    public HttpClient CreateRegistrationClient(string clientId = RegistrationClientId) => CreateClient(clientId + "@clients", RegistrationAudience, clientId, []);

    private HttpClient CreateClient(string userId, string audience, string clientId, string[] permissions, DateTime? issuedAt = null)
    {
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = audience,
            IssuedAt = issuedAt ?? DateTime.UtcNow.AddMinutes(-5),
            NotBefore = DateTime.UtcNow.AddHours(-1),
            Expires = DateTime.UtcNow.AddHours(1),
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object> { ["sub"] = userId, ["azp"] = clientId, ["permissions"] = permissions }
        });
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        // .NET calls this twice
        if (!disposing || !Directory.Exists(_directory.FullName))
            return;
        SqliteConnection.ClearPool(new SqliteConnection(ConnectionString));
        _directory.Delete(recursive: true);
    }

    private class StubManagementToken : IJwtRenewalService
    {
        public string ManagementApiToken => "management-token";
    }
}

public static class HttpClientExtensions
{
    public static Task<HttpResponseMessage> OrderAsync(this HttpClient client, int dishId, int quantity, Guid? key = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "api/Dishes/Order")
        {
            Content = JsonContent.Create(new { order = new[] { new { dishid = dishId, dish_counter = quantity } } })
        };
        if (key != null)
            request.Headers.Add("Idempotency-Key", key.ToString());
        return client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
