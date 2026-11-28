using Diclin.Domain.Enums;

namespace Diclin.Api.Security;

/// <summary>
/// Names of the authorization policies used on controllers: [Authorize(Policy = AuthorizationPolicies.StaffOnly)].
/// Used by: Every API controller.
/// Used for: One readable list of who may call what. Each policy = a set of roles.
/// Default rule (fallback policy): EVERY endpoint needs a signed-in user unless it has [AllowAnonymous]
/// (only login, refresh, the public appointment schedule and health checks are anonymous).
/// </summary>
public static class AuthorizationPolicies
{
    /// <summary>Admin only: users, services, rooms, head-dentist role, reports.</summary>
    public const string AdminOnly = nameof(AdminOnly);

    /// <summary>Dentist only: own schedule, working hours, visits, treatment plans.</summary>
    public const string DentistOnly = nameof(DentistOnly);

    /// <summary>Secretary or Admin: reception, invoices, payments, inventory.</summary>
    public const string SecretaryOrAdmin = nameof(SecretaryOrAdmin);

    /// <summary>Dentist or Secretary: patient lists and files, appointments, queue.</summary>
    public const string DentistOrSecretary = nameof(DentistOrSecretary);

    /// <summary>Any clinic staff member: Admin, Dentist or Secretary.</summary>
    public const string StaffOnly = nameof(StaffOnly);

    /// <summary>Patient only: own appointments, invoices, queue status.</summary>
    public const string PatientOnly = nameof(PatientOnly);

    /// <summary>Registers every policy above and the "signed-in by default" fallback policy.</summary>
    public static IServiceCollection AddDiclinAuthorization(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build())
            .AddPolicy(AdminOnly, policy => policy.RequireRole(nameof(UserRole.Admin)))
            .AddPolicy(DentistOnly, policy => policy.RequireRole(nameof(UserRole.Dentist)))
            .AddPolicy(SecretaryOrAdmin, policy => policy.RequireRole(nameof(UserRole.Secretary), nameof(UserRole.Admin)))
            .AddPolicy(DentistOrSecretary, policy => policy.RequireRole(nameof(UserRole.Dentist), nameof(UserRole.Secretary)))
            .AddPolicy(StaffOnly, policy => policy.RequireRole(nameof(UserRole.Admin), nameof(UserRole.Dentist), nameof(UserRole.Secretary)))
            .AddPolicy(PatientOnly, policy => policy.RequireRole(nameof(UserRole.Patient)));

        return services;
    }
}
