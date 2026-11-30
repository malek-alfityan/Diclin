namespace Diclin.Api.Security;

/// <summary>
/// CORS: which web sites (origins) may call the API from a browser — needed when the HTML/CSS/JS front end is served
/// from another address than the API (e.g. VS Code Live Server on http://localhost:5500 while the API is on :5009).
/// Used by: Program.cs (AddDiclinCors / UseCors).
/// Rules:
///   - Only the origins listed in appsettings → "Cors:AllowedOrigins" may call it. Empty list = no cross-site calls
///     (pages served from the API itself, e.g. wwwroot, still work).
///   - "*" (any site) is refused at startup: patient data must not be readable from any web page.
///   - Allowed: GET, POST, PUT, DELETE, any request header (Authorization, Content-Type).
///     The token travels in the Authorization header, so no cookies / credentials are allowed.
///   - The browser may read the api-supported-versions / api-deprecated-versions headers.
/// </summary>
// ───── Value reference ─────
// allowedOrigins = the configured origins, e.g. ["http://localhost:5500"]
public static class CorsSetup
{
    public const string PolicyName = "DiclinFrontEnd";
    public const string SectionName = "Cors:AllowedOrigins";

    public static IServiceCollection AddDiclinCors(this IServiceCollection services, IConfiguration configuration)
    {
        var allowedOrigins = configuration.GetSection(SectionName).Get<string[]>() ?? [];
        foreach (var origin in allowedOrigins)
        {
            if (origin.Contains('*'))
                throw new InvalidOperationException($"{SectionName}: \"{origin}\" is not allowed. List the exact front-end addresses.");
            if (!Uri.TryCreate(origin, UriKind.Absolute, out var originUri) || originUri.Scheme is not ("http" or "https")
                || originUri.AbsolutePath != "/" || origin.EndsWith('/'))
                throw new InvalidOperationException($"{SectionName}: \"{origin}\" must look like http://localhost:5500 (scheme + host + port, no path, no ending slash).");
        }

        services.AddCors(options => options.AddPolicy(PolicyName, policy => policy
            .WithOrigins(allowedOrigins)
            .WithMethods("GET", "POST", "PUT", "DELETE")
            .AllowAnyHeader()
            .WithExposedHeaders("api-supported-versions", "api-deprecated-versions")
            .SetPreflightMaxAge(TimeSpan.FromMinutes(10))));
        return services;
    }
}
