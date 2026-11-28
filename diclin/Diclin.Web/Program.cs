using Diclin.Application;
using Diclin.Infrastructure;
using Serilog;

// Temporary logger so that errors during startup (bad config, database down) are also written to the console.
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // Logging: Serilog reads its settings from appsettings.json → "Serilog" (console + daily file in Logs/)
    builder.Host.UseSerilog((context, services, loggerConfiguration) => loggerConfiguration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services));

    // MVC with views (role portals)
    builder.Services.AddControllersWithViews();

    // Application layer: AutoMapper profiles + business services
    builder.Services.AddApplication(builder.Configuration[Diclin.Application.DependencyInjection.AutoMapperLicenseKeySetting]);

    // Infrastructure layer: database, repositories (connection string: appsettings.json → ConnectionStrings:ClinicDb)
    builder.Services.AddInfrastructure(builder.Configuration);

    var app = builder.Build();

    // Central error handling for the portals:
    // unexpected errors are logged (with details) and the user sees /Home/Error with only a reference number.
    // In Development the detailed error page is shown instead, to help debugging.
    if (!app.Environment.IsDevelopment())
    {
        app.UseExceptionHandler("/Home/Error");
        // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
        app.UseHsts();
    }

    // Empty error statuses (404 unknown page, 403...) show the same friendly error page
    app.UseStatusCodePagesWithReExecute("/Home/Error", "?statusCode={0}");

    // One log line per request: method, path, status code, duration
    app.UseSerilogRequestLogging();

    // Development only: bring the database up to date and create the first admin (SeedAdmin settings).
    await app.InitializeDatabaseAsync();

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
}
catch (Exception exception) when (exception is not HostAbortedException)
{
    // HostAbortedException is thrown on purpose by "dotnet ef" tools; anything else here means the app could not start
    Log.Fatal(exception, "Diclin.Web failed to start");
}
finally
{
    Log.CloseAndFlush();
}
