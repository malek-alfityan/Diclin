using Microsoft.AspNetCore.Mvc;

// "Area" suffix avoids clashing with the Diclin.Domain.Entities.Patient class
namespace Diclin.Web.Areas.PatientArea.Controllers;

/// <summary>Patient portal. URL: /Patient</summary>
[Area("Patient")]
// TODO: add [Authorize(Roles = nameof(UserRole.Patient))] once authentication is added
public class HomeController : Controller
{
    public IActionResult Index() => View();
}
