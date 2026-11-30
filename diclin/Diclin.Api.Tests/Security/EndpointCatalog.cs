using System.Reflection;
using Asp.Versioning;
using Diclin.Api.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;

namespace Diclin.Api.Tests.Security;

/// <summary>
/// Reads every controller action of Diclin.Api by reflection (no server needed) and tells who may call it.
/// Used by: EndpointAuthorizationTests.
/// Access is decided like ASP.NET Core does: [AllowAnonymous] (action or controller) wins; otherwise the action's
/// [Authorize(Policy = ...)] or the controller's; with no policy at all the global fallback policy applies
/// ("any signed-in user").
/// </summary>
// ───── Value reference ─────
// EndpointKey = "VERB api/v1/route" (route template with {version:apiVersion} replaced by 1)
// Access      = "Anonymous" | "SignedIn" (fallback policy) | the policy name (AdminOnly, StaffOnly, ...)
public static class EndpointCatalog
{
    public const string Anonymous = "Anonymous";
    public const string SignedIn = "SignedIn";

    public record Endpoint(string EndpointKey, string Access, string Controller, string Action);

    public static IReadOnlyList<Endpoint> ReadAll()
    {
        var controllerTypes = typeof(AuthController).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && typeof(ControllerBase).IsAssignableFrom(t));

        var endpoints = new List<Endpoint>();
        foreach (var controllerType in controllerTypes)
        {
            var controllerRoute = controllerType.GetCustomAttribute<RouteAttribute>()?.Template ?? string.Empty;
            var controllerAnonymous = controllerType.IsDefined(typeof(AllowAnonymousAttribute), inherit: true);
            var controllerPolicy = controllerType.GetCustomAttributes<AuthorizeAttribute>(inherit: true).Select(a => a.Policy).FirstOrDefault(p => p is not null);

            foreach (var action in controllerType.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                foreach (var httpMethod in action.GetCustomAttributes<HttpMethodAttribute>())
                {
                    var route = string.IsNullOrEmpty(httpMethod.Template) ? controllerRoute : $"{controllerRoute}/{httpMethod.Template}";
                    route = route.Replace("v{version:apiVersion}", "v1");
                    var endpointKey = $"{httpMethod.HttpMethods.First()} {route}";

                    string access;
                    if (controllerAnonymous || action.IsDefined(typeof(AllowAnonymousAttribute), inherit: true))
                        access = Anonymous;
                    else
                        access = action.GetCustomAttributes<AuthorizeAttribute>(inherit: true).Select(a => a.Policy).FirstOrDefault(p => p is not null)
                                 ?? controllerPolicy
                                 ?? SignedIn;

                    endpoints.Add(new Endpoint(endpointKey, access, controllerType.Name, action.Name));
                }
            }
        }
        return endpoints.OrderBy(e => e.EndpointKey, StringComparer.Ordinal).ToList();
    }

    /// <summary>Versions declared on a controller ([ApiVersion]).</summary>
    public static IEnumerable<string> VersionsOf(Type controllerType)
        => controllerType.GetCustomAttributes<ApiVersionAttribute>().SelectMany(a => a.Versions).Select(v => v.ToString());
}
