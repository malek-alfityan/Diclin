using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Diclin.Api.OpenApi;

/// <summary>
/// Gives each query parameter its own description. Filters arrive as one DTO ([FromQuery] PatientSearchDto) that the
/// API explorer splits into parameters (name, pageSize, ...); without this, every one of them shows the action's summary.
/// Each parameter now shows the XML summary of its DTO property (e.g. PageSize → "Rows per page, between 1 and 50"),
/// or no description when the property has none. Simple parameters (route ids) lose the copied action summary too.
/// Used by: OpenApiSetup.ConfigureDocuments.
/// </summary>
// ───── Value reference ─────
// apiParameter     = how MVC binds the parameter (which DTO property it came from)
// openApiParameter = the same parameter in the OpenAPI document
public class QueryParameterDescriptionTransformer : IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        if (operation.Parameters is null)
            return Task.CompletedTask;

        foreach (var openApiParameter in operation.Parameters.OfType<OpenApiParameter>())
        {
            var apiParameter = context.Description.ParameterDescriptions
                .FirstOrDefault(p => string.Equals(p.Name, openApiParameter.Name, StringComparison.OrdinalIgnoreCase));
            var containerType = apiParameter?.ModelMetadata?.ContainerType;
            var propertyName = apiParameter?.ModelMetadata?.PropertyName;
            if (containerType is null || propertyName is null)
            {
                // A simple parameter (route id, single query value): drop the action's summary copied onto it
                if (openApiParameter.Description == operation.Summary)
                    openApiParameter.Description = null;
                continue;
            }

            var clrProperty = containerType.GetProperty(propertyName);
            openApiParameter.Description = clrProperty is not null && ApplicationXmlComments.TryGetPropertySummary(clrProperty, out var propertySummary)
                ? propertySummary
                : null;
        }
        return Task.CompletedTask;
    }
}
