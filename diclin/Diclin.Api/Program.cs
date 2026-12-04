using System.Text.Json.Serialization;
using Diclin.Api.ErrorHandling;
using Diclin.Api.FrontEnd;
using Diclin.Api.HealthChecks;
using Diclin.Api.OpenApi;
using Diclin.Api.Security;
using Diclin.Api.Versioning;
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

    // Central error handling: one error shape (ProblemDetails) for every failure
    builder.Services.AddDiclinErrorHandling();

    // REST controllers (added per module in phase 6)
    // Enums are sent and received as text ("Admin", "Pending"), the same way they are stored in the database
    builder.Services.AddControllers()
        .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
    // Same rule for the OpenAPI document, so enums are documented as text too
    builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

    // Application layer: AutoMapper profiles + business services
    builder.Services.AddApplication(builder.Configuration[Diclin.Application.DependencyInjection.AutoMapperLicenseKeySetting]);

    // Infrastructure layer: database, repositories (connection string: appsettings.json → ConnectionStrings:ClinicDb)
    builder.Services.AddInfrastructure(builder.Configuration);

    // Security: JWT sign-in (15 min access token + 1 hour rotating refresh token), role policies, login rate limit.
    // Every endpoint requires a signed-in user unless marked [AllowAnonymous].
    builder.Services.AddJwtTokens(builder.Configuration);
    builder.Services.AddJwtAuthService();
    builder.Services.AddDiclinJwtAuthentication(builder.Configuration);
    builder.Services.AddDiclinAuthorization();

    // Background sending of reminders and SMS (API only)
    builder.Services.AddNotificationWorker(builder.Configuration);

    // Health checks: database (ready) + notification worker; endpoints mapped below
    builder.Services.AddDiclinHealthChecks();

    // CORS: the HTML/JS front end may call the API from the origins in appsettings → Cors:AllowedOrigins
    builder.Services.AddDiclinCors(builder.Configuration);

    // No "Server: Kestrel" header (do not advertise the server software)
    builder.WebHost.ConfigureKestrel(kestrel => kestrel.AddServerHeader = false);

    // API versioning: the version is in the URL (/api/v1/...); responses report the supported versions.
    // It also registers one OpenAPI document per version (Swagger UI comes in phase 7.2).
    builder.Services.AddDiclinApiVersioning();

    var app = builder.Build();

    // Must be first: catches exceptions from every middleware and controller below
    app.UseDiclinErrorHandling();

    // nosniff, no framing, no referrer, CSP, no-store on /api — also on error responses
    app.UseDiclinSecurityHeaders();

    // One log line per request: method, path, status code, duration
    app.UseSerilogRequestLogging();

    // Development only: bring the database up to date and create the first admin.
    await app.InitializeDatabaseAsync();

    if (app.Environment.IsDevelopment())
    {
        // API documentation, development only: /openapi/v1.json and the Swagger UI page at /swagger
        app.MapOpenApi().WithDocumentPerVersion().AllowAnonymous();
        app.UseDiclinSwaggerUi();
    }

    // Production: browsers must use HTTPS for this site (HSTS); every environment redirects http → https when HTTPS is set up
    if (!app.Environment.IsDevelopment())
        app.UseHsts();
    app.UseHttpsRedirection();

    // The HTML/CSS/JS front end on the same address as the API (http://localhost:5009/); public files, before authentication
    app.UseDiclinFrontEnd();

    // CORS before authentication, so browser preflight (OPTIONS) requests are answered without a token
    app.UseCors(CorsSetup.PolicyName);

    // Who is calling (JWT) → may they call this endpoint (policies) → are they calling too often (login limit)
    app.UseAuthentication();
    app.UseAuthorization();
    app.UseRateLimiter();

    app.MapControllers();

    // /health/live and /health/ready (anonymous, status only) + /health/details (admin)
    app.MapDiclinHealthChecks();

    app.Run();
}
catch (Exception exception) when (exception is not HostAbortedException)
{
    // HostAbortedException is thrown on purpose by "dotnet ef" tools; anything else here means the app could not start
    Log.Fatal(exception, "Diclin.Api failed to start");
}
finally
{
    Log.CloseAndFlush();
}
