using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using ReactMeals_WebApi.Contexts;
using ReactMeals_WebApi.Services.Implementations;
using ReactMeals_WebApi.Services.Interfaces;
using RestSharp;
using System.Net;
using System.Text;

namespace TestProject;

public sealed class ServiceTests
{
    [Fact]
    public async Task TokenRenewal_PublishesTheToken_AndStopsWithTheApplication()
    {
        var jwtService = new StubJwtService();
        using var renewal = new JwtRenewalService(jwtService, NullLogger<JwtRenewalService>.Instance);
        await renewal.StartAsync(TestContext.Current.CancellationToken);
        await jwtService.FirstCall.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await renewal.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal("token", renewal.ManagementApiToken);
        Assert.True(renewal.ExecuteTask.IsCompleted);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, """{"access_token":"abc","expires_in":86400,"scope":"read:users","token_type":"Bearer"}""", "abc")]
    [InlineData(HttpStatusCode.OK, """{"access_token":"abc","expires_in":86400,"token_type":"Bearer"}""", null)]
    [InlineData(HttpStatusCode.OK, """{"access_token":"","expires_in":86400,"scope":"x","token_type":"Bearer"}""", null)]
    [InlineData(HttpStatusCode.OK, "not json", null)]
    [InlineData(HttpStatusCode.Unauthorized, """{"error":"access_denied"}""", null)]
    public async Task TokenRequest_AcceptsOnlyUsableTokens(HttpStatusCode status, string body, string expectedToken)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string>
        {
            ["Auth0:M2M_ClientID"] = "id", ["Auth0:M2M_ClientSecret"] = "secret", ["Auth0:M2M_Domain"] = "auth0.invalid"
        }).Build();
        var handler = new StubHandler(status, body);
        var service = new JwtService(NullLogger<JwtService>.Instance, configuration, new RestClient(new HttpClient(handler), new RestClientOptions("https://auth0.invalid")));

        var token = await service.RenewTokenAsync(TestContext.Current.CancellationToken);

        Assert.Equal(expectedToken, token?.Value);
        if (expectedToken != null)
            Assert.Equal(TimeSpan.FromDays(1), token.Lifetime);
        Assert.Equal("""POST /oauth/token {"client_id":"id","client_secret":"secret","audience":"https://auth0.invalid/api/v2/","grant_type":"client_credentials"}""", handler.Request);
    }

    [Theory]
    [InlineData("../outside.jpg")]
    [InlineData("sub/file.jpg")]
    [InlineData("")]
    public void Images_StayInsideTheirDirectory(string fileName)
    {
        var service = new DishImageService(NullLogger<DishImageService>.Instance, new ImageDirectory(Path.GetTempPath()));
        Assert.Throws<ArgumentException>(() => service.SaveImage(fileName, [1]));
        service.DeleteImage(fileName); // Does nothing
    }

    // Changed a model? This fails until you add a migration for it
    [Fact]
    public void Migrations_MatchTheModel()
    {
        using var db = new MainDbContext(new DbContextOptionsBuilder<MainDbContext>().UseSqlServer("Server=unused").Options);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    private class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public string Request { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = $"{request.Method} {request.RequestUri.AbsolutePath} {await request.Content.ReadAsStringAsync(cancellationToken)}";
            return new HttpResponseMessage(status) { RequestMessage = request, Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private class StubJwtService : IJwtService
    {
        private readonly TaskCompletionSource _firstCall = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task FirstCall => _firstCall.Task;

        public Task<ManagementToken> RenewTokenAsync(CancellationToken cancellationToken)
        {
            _firstCall.TrySetResult();
            return Task.FromResult(new ManagementToken("token", TimeSpan.FromHours(1)));
        }
    }
}
