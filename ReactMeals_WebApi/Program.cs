using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using ReactMeals_WebApi.Auth;
using ReactMeals_WebApi.Contexts;
using ReactMeals_WebApi.Repositories;
using ReactMeals_WebApi.Services.Implementations;
using ReactMeals_WebApi.Services.Interfaces;
using RestSharp;
using System.Security.Claims;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// Settings we use in a few places below
var corsPolicyName = "allowFrontendOnly";
var m2mDomain = builder.Configuration["Auth0:M2M_Domain"];
var defaultDomain = builder.Configuration["Auth0:Domain"];
var m2mAudience = builder.Configuration["Auth0:M2M_Audience"];
var defaultAudience = builder.Configuration["Auth0:Audience"];
var registrationClientId = builder.Configuration["Auth0:M2M_RegistrationClientID"] ?? builder.Configuration["Auth0:M2M_ClientID"];
var imagesPath = Path.GetFullPath(builder.Configuration["Images:Directory"] ?? "Images", builder.Environment.ContentRootPath);
// Use the secret from the settings or the environment if there is one.
// If not, read it from the local file. Handy during development!
var secretPath = Path.Combine(builder.Environment.ContentRootPath, "m2m_secret.txt");
var m2mClientSecret = builder.Configuration["Auth0:M2M_ClientSecret"] ??
    (File.Exists(secretPath) ? File.ReadAllText(secretPath).Trim() : null);
if (string.IsNullOrWhiteSpace(m2mClientSecret))
    throw new InvalidOperationException("Auth0:M2M_ClientSecret is required");
builder.Configuration["Auth0:M2M_ClientSecret"] = m2mClientSecret;
string[] allowedCorsOrigins = ["http://localhost:3000", "http://localhost:5173", "http://127.0.0.1:3000"];
string[] allowedCorsHeaders = ["X-Requested-With", "Content-Type", "Authorization", "Idempotency-Key", "ngrok-skip-browser-warning"];

// Database (the connection string is in appsettings)
builder.Services.AddDbContext<MainDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("JimmysFoodzillaConnectionString")));
// Repositories
builder.Services.AddScoped<DishRepository>();
builder.Services.AddScoped<OrderRepository>();
builder.Services.AddScoped<UserRepository>();

// Controllers, plus clean error responses
builder.Services.AddControllers();
builder.Services.AddProblemDetails();

// How many requests we accept per minute
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // 120 of any kind for each user. If you're not logged in, we count by address
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        LimitPerMinute(context.User.GetUserId() ?? context.Connection.RemoteIpAddress?.ToString() ?? string.Empty, 120));
    // 5 orders for each user
    options.AddPolicy(PolicyNames.OrderRateLimit, context => LimitPerMinute(context.User.GetUserId() ?? string.Empty, 5));
});

// Only a frontend running on this computer can call the API from a browser
builder.Services.AddCors(options => options.AddPolicy(name: corsPolicyName, policy =>
    policy.WithOrigins(allowedCorsOrigins).AllowAnyMethod().WithHeaders(allowedCorsHeaders)));

// We accept two kinds of Auth0 tokens: one for our users, one for the sign up action
builder.Services.AddAuthentication(PolicyNames.DefaultScheme)
    .AddJwtBearer(PolicyNames.DefaultScheme, options => ConfigureJwt(options, defaultDomain, defaultAudience))
    .AddJwtBearer(PolicyNames.RegistrationScheme, options => ConfigureJwt(options, m2mDomain, m2mAudience));

// No policy on an endpoint? Then you must be logged in, and your account must not be deleted
builder.Services.AddScoped<IAuthorizationHandler, ActiveUserHandler>();
var userPolicy = new AuthorizationPolicyBuilder(PolicyNames.DefaultScheme)
    .RequireAuthenticatedUser()
    .AddRequirements(new ActiveUserRequirement())
    .Build();
builder.Services.AddAuthorizationBuilder()
    .SetDefaultPolicy(userPolicy)
    .SetFallbackPolicy(userPolicy)
    // Admins have "admin:admin" in the permissions of their token
    .AddPolicy(PolicyNames.Admin, policy => policy.Combine(userPolicy).RequireClaim("permissions", "admin:admin"))
    .AddPolicy(PolicyNames.RegistrationClient, policy => policy.RequireAssertion(context =>
        !string.IsNullOrWhiteSpace(registrationClientId) &&
        context.User.HasClaim(claim => claim.Type is "azp" or "client_id" && claim.Value == registrationClientId)));

// Our own services
// ngrok makes the API public. It stays off unless you set ngrok:enabled to true
if (builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("ngrok:enabled"))
    builder.Services.AddHostedService<NgrokTunnelService>();
// Dishes and orders
builder.Services.AddSingleton(new ImageDirectory(imagesPath));
builder.Services.AddSingleton<IDishImageService, DishImageService>();
builder.Services.AddScoped<IDishService, DishService>();
builder.Services.AddScoped<IOrderService, OrderService>();
// Keeps the dishes in memory
builder.Services.AddSingleton<DishesCacheService>();
builder.Services.AddSingleton<IDishesCacheService>(provider => provider.GetRequiredService<DishesCacheService>());
builder.Services.AddHostedService(provider => provider.GetRequiredService<DishesCacheService>());
// Manages users in Auth0, and keeps the token for it fresh
builder.Services.AddSingleton(_ => new RestClient(new RestClientOptions("https://" + m2mDomain) { Timeout = TimeSpan.FromSeconds(10) }));
builder.Services.AddSingleton<IJwtService, JwtService>();
builder.Services.AddSingleton<JwtRenewalService>();
builder.Services.AddSingleton<IJwtRenewalService>(provider => provider.GetRequiredService<JwtRenewalService>());
builder.Services.AddHostedService(provider => provider.GetRequiredService<JwtRenewalService>());
builder.Services.AddSingleton<IAuth0ManagementClient, Auth0ManagementClient>();

var app = builder.Build();
// Never show error details to the caller. Not even in Development, because ngrok can make it public.
// You can still find them in the log.
app.UseExceptionHandler();
app.UseCors(corsPolicyName);

// Dish images
Directory.CreateDirectory(imagesPath);
var imageContentTypes = new FileExtensionContentTypeProvider(new Dictionary<string, string>
{
    [".jpg"] = "image/jpeg",
    [".png"] = "image/png",
    [".gif"] = "image/gif",
    [".bmp"] = "image/bmp"
});
app.UseStaticFiles(new StaticFileOptions()
{
    FileProvider = new PhysicalFileProvider(imagesPath),
    RequestPath = new PathString("/dishimages"),
    ContentTypeProvider = imageContentTypes,
    OnPrepareResponse = context =>
    {
        context.Context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        context.Context.Response.Headers["Cache-Control"] = "public, max-age=604800, immutable";
    }
});

// We don't redirect http to https. Browsers drop the login token after a redirect like that.
// Call the https address directly instead.
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapControllers();
app.Run();

static RateLimitPartition<string> LimitPerMinute(string key, int limit) =>
    RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(1) });

static void ConfigureJwt(JwtBearerOptions options, string domain, string audience)
{
    options.Authority = $"https://{domain}/";
    options.Audience = audience;
    options.TokenValidationParameters = new() { NameClaimType = ClaimTypes.NameIdentifier };
}
