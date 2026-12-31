using Telco.Subscriber.Infrastructure.Persistence;
using Telco.Subscriber.Core.Repositories;
using Telco.Subscriber.Infrastructure.Services;
using Telco.Subscriber.Infrastructure.Messaging;
using Amazon.SQS;
using Telco.Subscriber.Core.Messaging;
using Telco.Subscriber.Core.Diagnostics;
using Telco.Subscriber.Api.Security;
using Telco.Subscriber.Api.Services;
using Serilog;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using OpenTelemetry.Metrics;

var builder = WebApplication.CreateBuilder(args);

// 1. Add Services
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.AddTelcoSecurity();
builder.Host.UseSerilog((context, services, logger) => logger
    .ReadFrom.Configuration(context.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj} TraceId={TraceId} SpanId={SpanId}{NewLine}{Exception}"));
builder.Services.AddHttpClient<RunbookAssistant>(client => client.Timeout = TimeSpan.FromSeconds(30))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
var otlp = builder.Configuration["Telemetry:OtlpEndpoint"];
builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService(TelcoTelemetry.Name))
    .WithTracing(tracing =>
    {
        tracing.AddSource(TelcoTelemetry.Name).AddAspNetCoreInstrumentation().AddHttpClientInstrumentation();
        if (!string.IsNullOrWhiteSpace(otlp))
            tracing.AddOtlpExporter(options => options.Endpoint = new Uri(otlp));
    })
    .WithMetrics(metrics =>
    {
        metrics.AddMeter(TelcoTelemetry.Name).AddAspNetCoreInstrumentation().AddHttpClientInstrumentation();
        if (!string.IsNullOrWhiteSpace(otlp))
            metrics.AddOtlpExporter(options => options.Endpoint = new Uri(otlp));
    });

// 2. Register Dapper connection string
var connectionString = builder.Configuration.GetConnectionString("TelcoCoreDb")
    ?? throw new InvalidOperationException("Connection string 'TelcoCoreDb connection' not found.");

// 3. Register AuditLogRepository (Dapper - no DbContext needed)
builder.Services.AddSingleton<IAuditLogRepository>(sp =>
    new AuditLogRepository(connectionString));

builder.Services.Configure<AwsOptions>(builder.Configuration.GetSection(AwsOptions.SectionName));

var awsOptions = builder.Configuration.GetSection(AwsOptions.SectionName).Get<AwsOptions>() ?? new AwsOptions();
awsOptions.Validate();


if (awsOptions.SqsEnabled)
{
    builder.Services.AddSingleton<IEdrPublisher, SqsEdrPublisher>();
}
else
{
    builder.Services.AddSingleton<IEdrPublisher, NoOpEdrPublisher>();
}

builder.Services.AddSingleton<IAmazonSQS>(sp =>
{
    var config = new AmazonSQSConfig();
    if (!string.IsNullOrWhiteSpace(awsOptions.ServiceUrl))
    {
        config.ServiceURL = awsOptions.ServiceUrl;
        config.AuthenticationRegion = awsOptions.Region;
    }
    else
    {
        config.RegionEndpoint = Amazon.RegionEndpoint.GetBySystemName(awsOptions.Region);
    }
    return new AmazonSQSClient(config);
});

if (builder.Configuration.GetValue("EdrProcessing:Enabled", true))
    builder.Services.AddHostedService<EdrPollerService>();

if (builder.Configuration.GetValue("Kafka:Enabled", false))
{
    if (string.IsNullOrWhiteSpace(builder.Configuration["Kafka:BootstrapServers"]))
        throw new InvalidOperationException("Kafka:BootstrapServers is required when Kafka is enabled.");
    builder.Services.AddHostedService<KafkaAuditRelay>();
    builder.Services.AddHostedService<KafkaAuditConsumer>();
}

if (awsOptions.SqsEnabled && builder.Configuration.GetValue("EdrProcessing:Enabled", true))
{
    builder.Services.AddSingleton<IHostedService>(sp => new EdrConsumerService(
        sp.GetRequiredService<IAmazonSQS>(),
        sp.GetRequiredService<ILogger<EdrConsumerService>>(),
        connectionString, awsOptions.Queues["DCBS"], "DCBS"));

    builder.Services.AddSingleton<IHostedService>(sp => new EdrConsumerService(
        sp.GetRequiredService<IAmazonSQS>(),
        sp.GetRequiredService<ILogger<EdrConsumerService>>(),
        connectionString, awsOptions.Queues["FraudDetection"], "FraudDetection"));

    builder.Services.AddSingleton<IHostedService>(sp => new EdrConsumerService(
        sp.GetRequiredService<IAmazonSQS>(),
        sp.GetRequiredService<ILogger<EdrConsumerService>>(),
        connectionString, awsOptions.Queues["CRM"], "CRM"));

    builder.Services.AddSingleton<IHostedService>(sp => new EdrConsumerService(
        sp.GetRequiredService<IAmazonSQS>(),
        sp.GetRequiredService<ILogger<EdrConsumerService>>(),
        connectionString, awsOptions.Queues["Analytics"], "Analytics"));
}

var app = builder.Build();
// 4. Middleware Pipeline+
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.OAuthClientId(app.Configuration["Authentication:SwaggerClientId"] ?? "telcocore-swagger");
        options.OAuthUsePkce();
        options.OAuthScopes("openid");
    });
}

if (!app.Environment.IsDevelopment()) app.UseHttpsRedirection();
app.UseSerilogRequestLogging();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapOperations();

app.Run();

public partial class Program { }
