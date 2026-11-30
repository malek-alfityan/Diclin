using System.Reflection;
using Diclin.Api.Controllers;
using Diclin.Api.Security;
using Microsoft.AspNetCore.Mvc;

namespace Diclin.Api.Tests.Security;

/// <summary>
/// Security audit of every endpoint (phase 8.2). Fails when someone adds or changes an endpoint so that it becomes
/// public, or relies on "any signed-in user" without that being reviewed here.
///   - Anonymous endpoints must be EXACTLY the reviewed list below.
///   - "Any signed-in user" endpoints (no role policy) must be EXACTLY the reviewed list below: each of them checks
///     ownership inside its service (a patient only sees own/dependents' records), which the e2e tests verify.
///   - Every other endpoint has a role policy, and every policy name used exists in AuthorizationPolicies.
///   - Every controller is versioned.
/// To add an endpoint on purpose to one of the lists: add it here in the same change, so the review is visible.
/// </summary>
public class EndpointAuthorizationTests
{
    /// <summary>Public on purpose: sign-in flow and the public schedule (decided with the clinic owner).</summary>
    private static readonly string[] ReviewedAnonymousEndpoints =
    [
        "GET api/v1/dentists/{dentistId:int}/available-slots",
        "GET api/v1/dentists/{dentistId:int}/working-hours",
        "GET api/v1/schedule",
        "POST api/v1/auth/login",
        "POST api/v1/auth/logout",      // needs the refresh token itself; only revokes that token
        "POST api/v1/auth/refresh",     // needs a valid refresh token
    ];

    /// <summary>Any signed-in user; the service decides per record (owner, guardian, staff, head dentist).</summary>
    private static readonly string[] ReviewedSignedInEndpoints =
    [
        "GET api/v1/appointments/{appointmentId:int}",
        "GET api/v1/auth/me",
        "GET api/v1/dentists",                          // patients need the dentist list to book
        "GET api/v1/invoices/balance",
        "GET api/v1/invoices/{invoiceId:int}",
        "GET api/v1/patients/{patientId:int}",
        "GET api/v1/treatment-plans/{treatmentPlanId:int}",
        "GET api/v1/treatments/{treatmentId:int}",
        "POST api/v1/appointments/{appointmentId:int}/status",   // patients: cancel only (checked in AppointmentService)
        "POST api/v1/auth/change-password",
    ];

    [Fact]
    public void Anonymous_endpoints_are_exactly_the_reviewed_list()
    {
        var anonymous = EndpointCatalog.ReadAll().Where(e => e.Access == EndpointCatalog.Anonymous).Select(e => e.EndpointKey);
        Assert.Equal(ReviewedAnonymousEndpoints.Order(StringComparer.Ordinal), anonymous.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Signed_in_only_endpoints_are_exactly_the_reviewed_list()
    {
        var signedInOnly = EndpointCatalog.ReadAll().Where(e => e.Access == EndpointCatalog.SignedIn).Select(e => e.EndpointKey);
        Assert.Equal(ReviewedSignedInEndpoints.Order(StringComparer.Ordinal), signedInOnly.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Every_policy_used_by_an_endpoint_is_a_registered_policy()
    {
        var registeredPolicies = typeof(AuthorizationPolicies).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).ToHashSet();

        var unknown = EndpointCatalog.ReadAll()
            .Where(e => e.Access != EndpointCatalog.Anonymous && e.Access != EndpointCatalog.SignedIn && !registeredPolicies.Contains(e.Access))
            .Select(e => $"{e.EndpointKey} → {e.Access}");
        Assert.Empty(unknown);
    }

    [Fact]
    public void Every_controller_is_versioned()
    {
        var unversioned = typeof(AuthController).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && typeof(ControllerBase).IsAssignableFrom(t))
            .Where(t => !EndpointCatalog.VersionsOf(t).Any())
            .Select(t => t.Name);
        Assert.Empty(unversioned);
    }

    [Fact]
    public void Endpoints_were_found()
    {
        // Guards the audit itself: if reflection found nothing, the tests above would pass for the wrong reason
        Assert.True(EndpointCatalog.ReadAll().Count > 100);
    }
}
