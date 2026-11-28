using Diclin.Application;
using Diclin.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// REST controllers (added per module in phase 6)
builder.Services.AddControllers();

// Application layer: services and mapping (filled in phases 5-6)
builder.Services.AddApplication();

// Infrastructure layer: database, repositories (connection string: appsettings.json → ConnectionStrings:ClinicDb)
builder.Services.AddInfrastructure(builder.Configuration);

// Phase 7 replaces this with Swagger + API versioning
builder.Services.AddOpenApi();

var app = builder.Build();

// Development only: bring the database up to date and create the first admin.
await app.InitializeDatabaseAsync();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();
