using Telco.Subscriber.Infrastructure.Persistence;
using Telco.Subscriber.Core.Repositories;
using Telco.Subscriber.Infrastructure.Services;
using Telco.Subscriber.Infrastructure.Messaging;
using Amazon.SQS;
using Telco.Subscriber.Core.Messaging;

var builder = WebApplication.CreateBuilder(args);

// 1. Add Services
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// 2. Register Dapper connection string
var connectionString = builder.Configuration.GetConnectionString("TelcoCoreDb")
    ?? throw new InvalidOperationException("Connection string 'TelcoCoreDb connection' not found.");

// 3. Register AuditLogRepository (Dapper - no DbContext needed)
builder.Services.AddSingleton<IAuditLogRepository>(sp =>
    new AuditLogRepository(connectionString));

builder.Services.Configure<AwsOptions>(builder.Configuration.GetSection(AwsOptions.SectionName));

var awsOptions = builder.Configuration.GetSection(AwsOptions.SectionName).Get<AwsOptions>() ?? new AwsOptions();
awsOptions.Validate();
Console.WriteLine($"[DEBUG] SqsEnabled={awsOptions.SqsEnabled}, ServiceUrl={awsOptions.ServiceUrl}, QueueCount={awsOptions.Queues.Count}");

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
    }
    else
    {
        config.RegionEndpoint = Amazon.RegionEndpoint.GetBySystemName(awsOptions.Region);
    }
    return new AmazonSQSClient(config);
});

builder.Services.AddHostedService<EdrPollerService>();

if (awsOptions.SqsEnabled)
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

Console.WriteLine("[DEBUG] About to call builder.Build()");
var app = builder.Build();
Console.WriteLine("[DEBUG] Build() succeeded, about to call app.Run()");
// 4. Middleware Pipeline+
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

app.Run();


 
