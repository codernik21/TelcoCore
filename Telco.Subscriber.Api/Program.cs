using Telco.Subscriber.Infrastructure.Persistence;
using Telco.Subscriber.Core.Repositories;
using Telco.Subscriber.Infrastructure.Services;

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


builder.Services.AddHostedService<EdrPollerService>();

var app = builder.Build();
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