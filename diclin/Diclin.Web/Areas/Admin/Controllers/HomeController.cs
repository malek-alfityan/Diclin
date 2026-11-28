using Microsoft.AspNetCore.Mvc;

// "Area" suffix keeps the namespace distinct from the role name
namespace Diclin.Web.Areas.AdminArea.Controllers;

/// <summary>Admin portal. URL: /Admin</summary>
[Area("Admin")]
// TODO: add [Authorize(Roles = nameof(UserRole.Admin))] once authentication is added
public class HomeController : Controller
{
    public IActionResult Index() => View();
}
