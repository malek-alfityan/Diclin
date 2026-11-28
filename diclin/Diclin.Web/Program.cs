using Diclin.Application;
using Diclin.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// MVC with views (role portals)
builder.Services.AddControllersWithViews();

// Application layer: services and mapping (filled in phases 5-6)
builder.Services.AddApplication();

// Infrastructure layer: database, repositories (connection string: appsettings.json → ConnectionStrings:ClinicDb)
builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

// Development only: bring the database up to date and create the first admin (SeedAdmin settings).
await app.InitializeDatabaseAsync();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthorization();

app.MapStaticAssets();

// Role portals: /Admin, /Dentist, /Secretary, /Patient (must come before the default route)
app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

// Shared controllers (Controllers/)
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();


app.Run();
