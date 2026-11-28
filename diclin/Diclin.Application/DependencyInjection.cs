using Diclin.Application.Services.Auth;
using Microsoft.Extensions.DependencyInjection;

namespace Diclin.Application;

/// <summary>
/// Single entry point for registering the Application layer.
/// Used by: Diclin.Api and Diclin.Web (Program.cs).
/// Used for: Registering services and AutoMapper profiles as they are added (phases 5 and 6).
/// </summary>
public static class DependencyInjection
{
    /// <summary>Services shared by the API and the MVC portals.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        return services;
    }

    /// <summary>
    /// JWT sign-in service. Called only by Diclin.Api, together with Infrastructure's AddJwtTokens
    /// (the MVC portals will use cookie sign-in and do not register the JWT services).
    /// </summary>
    public static IServiceCollection AddJwtAuthService(this IServiceCollection services)
    {
        services.AddScoped<IAuthService, AuthService>();
        return services;
    }
}
