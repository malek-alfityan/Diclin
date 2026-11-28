using Microsoft.Extensions.DependencyInjection;

namespace Diclin.Application;

/// <summary>
/// Single entry point for registering the Application layer.
/// Used by: Diclin.Api and Diclin.Web (Program.cs).
/// Used for: Registering services and AutoMapper profiles as they are added (phases 5 and 6).
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        return services;
    }
}
