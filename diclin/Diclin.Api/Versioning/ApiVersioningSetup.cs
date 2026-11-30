using Asp.Versioning;
using Diclin.Api.OpenApi;

namespace Diclin.Api.Versioning;

/// <summary>
/// API versions of Diclin. Controllers write [ApiVersion(ApiVersions.V1)] and route "api/v{version:apiVersion}/...".
/// To add version 2 of an endpoint later: add V2 here, mark the new action/controller with [ApiVersion(ApiVersions.V2)],
/// and keep the V1 one, so apps that still call /api/v1/... keep working.
/// </summary>
public static class ApiVersions
{
    public const string V1 = "1.0";
}

/// <summary>
/// API versioning (Asp.Versioning).
/// Used by: Program.cs (AddDiclinApiVersioning).
/// Rules:
///   - The version is part of the URL: /api/v1/patients (UrlSegmentApiVersionReader). The client always says which version.
///   - Every response carries the header "api-supported-versions" (and "api-deprecated-versions" when one is retired).
///   - A version that does not exist (/api/v9/patients) is a path that does not exist: 404 with the standard error body
///     (errorCode "not_found"). Anonymous callers get 401 first (every endpoint needs sign-in), so nothing is revealed.
///   - The API explorer groups endpoints per version ("v1") and writes the real number into the URL, and one OpenAPI
///     document is produced per version (/openapi/v1.json, development only), showing /api/v1/... not /api/v{version}/....
/// </summary>
// ───── Value reference ─────
// defaultVersion = version used when a controller has no [ApiVersion] (1.0)
public static class ApiVersioningSetup
{
    public static IServiceCollection AddDiclinApiVersioning(this IServiceCollection services)
    {
        var defaultVersion = new ApiVersion(1, 0);

        services
            .AddApiVersioning(options =>
            {
                options.DefaultApiVersion = defaultVersion;
                options.AssumeDefaultVersionWhenUnspecified = false;   // the URL always carries the version
                options.ReportApiVersions = true;
                options.ApiVersionReader = new UrlSegmentApiVersionReader();
            })
            .AddMvc()
            .AddApiExplorer(options =>
            {
                options.GroupNameFormat = "'v'VVV";            // "v1"
                options.SubstituteApiVersionInUrl = true;      // documents show /api/v1/... not /api/v{version}/...
            })
            .AddOpenApi(OpenApiSetup.ConfigureDocuments);       // one OpenAPI document per version: /openapi/v1.json

        return services;
    }
}
