using Microsoft.AspNetCore.Mvc;

// "Area" suffix avoids clashing with the Diclin.Domain.Entities.Secretary class
namespace Diclin.Web.Areas.SecretaryArea.Controllers;

/// <summary>Secretary portal. URL: /Secretary</summary>
[Area("Secretary")]
// TODO: add [Authorize(Roles = nameof(UserRole.Secretary))] once authentication is added
public class HomeController : Controller
{
    public IActionResult Index() => View();
}
