using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Telco.Subscriber.Api.Services;
using Telco.Subscriber.Core.Entities;
using Xunit;

namespace TelcoCore.Tests;

public sealed class OperationsTests : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly SymmetricSecurityKey TestKey = new(RandomNumberGenerator.GetBytes(32));
    private readonly WebApplicationFactory<Program> app;

    public OperationsTests(WebApplicationFactory<Program> factory)
    {
        app = factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["EdrProcessing:Enabled"] = "false",
                ["Aws:SqsEnabled"] = "false",
                ["Kafka:Enabled"] = "false",
                ["Authentication:Authority"] = ""
            }));
            builder.ConfigureServices(services => services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                options.TokenValidationParameters.ValidIssuer = "test-issuer";
                options.TokenValidationParameters.IssuerSigningKey = TestKey;
            }));
        });
    }

    private static string MakeToken(string role, string audience = "telcocore-api", bool expired = false)
    {
        var now = DateTime.UtcNow;
        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken("test-issuer", audience,
            new[] { new Claim("roles", role) }, now.AddMinutes(-10), expired ? now.AddMinutes(-5) : now.AddMinutes(5),
            new SigningCredentials(TestKey, SecurityAlgorithms.HmacSha256)));
    }

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("viewer", HttpStatusCode.Forbidden)]
    [InlineData("operator", HttpStatusCode.BadRequest)]
    [InlineData("admin", HttpStatusCode.BadRequest)]
    public async Task AssistRequiresOperatorRole(string? role, HttpStatusCode expected)
    {
        using var client = app.CreateClient();
        if (role != null) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MakeToken(role));
        using var response = await client.PostAsJsonAsync("/api/operations/assist", new { question = "" });
        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData("wrong-audience", false)]
    [InlineData("telcocore-api", true)]
    public async Task InvalidAudienceOrExpiredTokenIsRejected(string audience, bool expired)
    {
        using var client = app.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", MakeToken("operator", audience, expired));
        using var response = await client.PostAsJsonAsync("/api/operations/assist", new { question = "" });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task LivenessIsPublic()
    {
        using var client = app.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
    }

    [Fact]
    public void RetrievalReturnsRelevantSourcesAndAbstainsForUnknownQuestion()
    {
        RunbookSource[] docs = [new("kafka", "Kafka audit broker retry"), new("sqs", "SQS dead letter queue")];
        Assert.Equal("kafka", Assert.Single(RunbookAssistant.Retrieve("Kafka broker", docs)).Id);
        Assert.Empty(RunbookAssistant.Retrieve("unrelated", docs));
    }

    [Fact]
    public void DeliveredDestinationsAreIdentifiedSeparately()
    {
        var record = new EdrStagingRecord { DcbsDelivered = true, CrmDelivered = true };
        Assert.True(record.IsDelivered("DCBS"));
        Assert.True(record.IsDelivered("CRM"));
        Assert.False(record.IsDelivered("FraudDetection"));
        Assert.False(record.IsDelivered("Analytics"));
    }
}
