using Microsoft.AspNetCore.Mvc;

// "Area" suffix avoids clashing with the Diclin.Domain.Entities.Dentist class
namespace Diclin.Web.Areas.DentistArea.Controllers;

/// <summary>Dentist portal. URL: /Dentist</summary>
[Area("Dentist")]
// TODO: add [Authorize(Roles = nameof(UserRole.Dentist))] once authentication is added
public class HomeController : Controller
{
    public IActionResult Index() => View();
}
