using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Diclin.Api.OpenApi;

/// <summary>
/// Adds the XML comments of the DTOs (Diclin.Application project) to the OpenAPI schemas: the type's summary and each
/// property's summary. The versioning OpenAPI integration reads only the API project's own comments, so the DTO
/// descriptions written in Diclin.Application would otherwise be missing from Swagger.
/// Used by: OpenApiSetup.ConfigureDocuments.
/// Reads Diclin.Application.xml next to the running assembly (copied there at build time). Existing descriptions are kept.
/// </summary>
// ───── Value reference ─────
// summariesByMemberId = "T:Diclin.Application.DTOs.QueueTicketDto" / "P:...PeopleAhead" → summary text (loaded once)
// schemaType          = the C# type the schema describes
public class DtoXmlCommentsSchemaTransformer : IOpenApiSchemaTransformer
{
    public Task TransformAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        // Only whole types (not a single property's schema) of the Application project
        var schemaType = context.JsonTypeInfo.Type;
        if (context.JsonPropertyInfo is not null || schemaType.Assembly.GetName().Name != "Diclin.Application")
            return Task.CompletedTask;

        if (string.IsNullOrEmpty(schema.Description) && ApplicationXmlComments.TryGetTypeSummary(schemaType, out var typeSummary))
            schema.Description = typeSummary;

        if (schema.Properties is null)
            return Task.CompletedTask;

        foreach (var jsonProperty in context.JsonTypeInfo.Properties)
        {
            if (jsonProperty.AttributeProvider is not PropertyInfo clrProperty
                || !schema.Properties.TryGetValue(jsonProperty.Name, out var propertySchema)
                || !ApplicationXmlComments.TryGetPropertySummary(clrProperty, out var propertySummary))
                continue;

            switch (propertySchema)
            {
                case OpenApiSchema inlineSchema when string.IsNullOrEmpty(inlineSchema.Description):
                    inlineSchema.Description = propertySummary;
                    break;
                case OpenApiSchemaReference referencedSchema when string.IsNullOrEmpty(referencedSchema.Description):
                    referencedSchema.Description = propertySummary;
                    break;
            }
        }
        return Task.CompletedTask;
    }
}

/// <summary>
/// Summaries of the Diclin.Application XML documentation file (DTOs, paging), loaded once.
/// Used by: DtoXmlCommentsSchemaTransformer (DTO schemas) and QueryParameterDescriptionTransformer (query parameters).
/// </summary>
// ───── Value reference ─────
// summariesByMemberId = "T:Diclin.Application.DTOs.QueueTicketDto" / "P:...PeopleAhead" → summary text
public static class ApplicationXmlComments
{
    private static readonly Lazy<IReadOnlyDictionary<string, string>> SummariesByMemberId = new(LoadSummaries);

    public static bool TryGetTypeSummary(Type type, out string summary)
        => SummariesByMemberId.Value.TryGetValue("T:" + MemberIdName(type), out summary!);

    /// <summary>Summary of a property, looked up on the class that declares it (so inherited PagingParams members work).</summary>
    public static bool TryGetPropertySummary(PropertyInfo property, out string summary)
        => SummariesByMemberId.Value.TryGetValue($"P:{MemberIdName(property.DeclaringType!)}.{property.Name}", out summary!);

    /// <summary>XML documentation ids use '.' for nested types and no generic arity suffix handling is needed for DTOs.</summary>
    private static string MemberIdName(Type type) => (type.FullName ?? type.Name).Replace('+', '.');

    private static IReadOnlyDictionary<string, string> LoadSummaries()
    {
        var xmlPath = Path.Combine(AppContext.BaseDirectory, "Diclin.Application.xml");
        if (!File.Exists(xmlPath))
            return new Dictionary<string, string>();

        return XDocument.Load(xmlPath)
            .Descendants("member")
            .Select(member => (Id: (string?)member.Attribute("name"), Summary: member.Element("summary")))
            .Where(entry => entry.Id is not null && entry.Summary is not null)
            .GroupBy(entry => entry.Id!)
            .ToDictionary(group => group.Key, group => CleanText(group.First().Summary!));
    }

    /// <summary>&lt;see cref="T:X.Y"/&gt; → "Y", line breaks and indentation → single spaces.</summary>
    private static string CleanText(XElement summary)
    {
        foreach (var reference in summary.Descendants().Where(e => e.Name == "see" || e.Name == "paramref").ToList())
        {
            var referenceText = (string?)reference.Attribute("cref") ?? (string?)reference.Attribute("name") ?? string.Empty;
            reference.ReplaceWith(referenceText[(referenceText.LastIndexOf('.') + 1)..]);
        }
        return Regex.Replace(summary.Value, @"\s+", " ").Trim();
    }
}
