using Asp.Versioning.ApiExplorer;
using Asp.Versioning.OpenApi;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Diclin.Api.OpenApi;

/// <summary>
/// API documentation: one OpenAPI document per version (/openapi/v1.json) and the Swagger UI page (/swagger).
/// Used by: ApiVersioningSetup (ConfigureDocuments) and Program.cs (UseDiclinSwaggerUi).
/// Rules:
///   - DEVELOPMENT ONLY (decided with the clinic owner): in production neither the document nor the page exists.
///   - The texts come from the XML comments (/// &lt;summary&gt;) of controllers and actions (Api project) and of the DTOs
///     (Application project, added by DtoXmlCommentsSchemaTransformer).
///   - "Authorize" button: paste the accessToken from POST /api/v1/auth/login; every locked endpoint then sends it.
///     Endpoints marked [AllowAnonymous] (login, refresh, public schedule, ...) show no lock.
///   - Enums are documented as text ("Approved"), the way the API sends and receives them.
/// </summary>
// ───── Value reference ─────
// BearerSchemeName = name of the JWT security scheme in the document ("Bearer")
public static class OpenApiSetup
{
    public const string BearerSchemeName = "Bearer";

    /// <summary>Document transformers applied to every version's document.</summary>
    public static void ConfigureDocuments(VersionedOpenApiOptions versionedOptions)
    {
        versionedOptions.Document.AddDocumentTransformer<DiclinDocumentTransformer>();
        versionedOptions.Document.AddOperationTransformer<BearerOperationTransformer>();
        versionedOptions.Document.AddSchemaTransformer<DtoXmlCommentsSchemaTransformer>();
        versionedOptions.Document.AddOperationTransformer<QueryParameterDescriptionTransformer>();
    }

    /// <summary>Swagger UI at /swagger with one entry per API version (development only, see Program.cs).</summary>
    public static WebApplication UseDiclinSwaggerUi(this WebApplication app)
    {
        var versionDescriptions = app.Services.GetRequiredService<IApiVersionDescriptionProvider>().ApiVersionDescriptions;
        app.UseSwaggerUI(swaggerUi =>
        {
            foreach (var versionDescription in versionDescriptions)
                swaggerUi.SwaggerEndpoint($"/openapi/{versionDescription.GroupName}.json", $"Diclin API {versionDescription.GroupName}");
            swaggerUi.RoutePrefix = "swagger";
            swaggerUi.DocumentTitle = "Diclin API";
            swaggerUi.EnablePersistAuthorization();   // the pasted token survives a page refresh
            swaggerUi.DisplayRequestDuration();
        });
        return app;
    }
}

/// <summary>
/// Title and description of the document, and the JWT "Bearer" security scheme behind the "Authorize" button.
/// Used by: OpenApiSetup.ConfigureDocuments.
/// </summary>
public class DiclinDocumentTransformer : IOpenApiDocumentTransformer
{
    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        document.Info.Title = "Diclin API";
        document.Info.Description =
            "Backend of the Diclin dental clinic. Sign in with POST /api/v1/auth/login, then press \"Authorize\" and paste the accessToken. " +
            "Errors always use the same body (ProblemDetails with errorCode and traceId). Lists are paged: pageNumber, pageSize (max 50), sortBy, sortDescending.";

        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[OpenApiSetup.BearerSchemeName] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "Access token from POST /api/v1/auth/login (valid 15 minutes). Paste only the token, without \"Bearer\"."
        };
        return Task.CompletedTask;
    }
}

/// <summary>
/// Puts the lock (JWT required) on every endpoint except the ones marked [AllowAnonymous].
/// Used by: OpenApiSetup.ConfigureDocuments.
/// </summary>
public class BearerOperationTransformer : IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        var isAnonymous = context.Description.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any();
        if (isAnonymous)
            return Task.CompletedTask;

        operation.Security ??= [];
        operation.Security.Add(new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(OpenApiSetup.BearerSchemeName, context.Document)] = []
        });
        return Task.CompletedTask;
    }
}
