using Microsoft.EntityFrameworkCore;
using Telco.Subscriber.Api;
using Telco.Subscriber.Infrastructure.Persistence; // Ensure this matches your namespace

var builder = WebApplication.CreateBuilder(args);

// 1. Add Services (DI Container)
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// 2. Register the Database Context
// Principal Move: Use the connection string from appsettings.Development.json
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(connectionString, 
        b => b.MigrationsAssembly("Telco.Subscriber.Infrastructure"))); 

var app = builder.Build();

// 3. Middleware Pipeline
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

app.Run();