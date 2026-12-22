using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using bagischamp.Data;
using bagischamp.Models;

namespace bagischamp.Controllers;

public class HomeController : Controller
{
    private readonly AppDbContext _context;

    public HomeController(AppDbContext context)
    {
        _context = context;
    }

    private User? GetApprovedAuthenticatedUser()
    {
        var userId = HttpContext.Session.GetInt32("UserId");
        var sessionRole = HttpContext.Session.GetString("UserRole");

        if (!userId.HasValue || string.IsNullOrEmpty(sessionRole))
        {
            HttpContext.Session.Clear();
            return null;
        }

        var user = _context.Users
            .AsNoTracking()
            .Include(u => u.Role)
            .FirstOrDefault(u => u.Id == userId.Value);

        if (user == null || !user.IsApproved)
        {
            HttpContext.Session.Clear();
            return null;
        }

        var roleName = user.Role?.RoleName ?? (user.RoleId == 1 ? "Admin" : user.RoleId == 2 ? "Üye" : null);
        if (roleName != "Admin" && roleName != "Üye")
        {
            HttpContext.Session.Clear();
            return null;
        }

        return user;
    }

    public IActionResult Index()
    {
        var user = GetApprovedAuthenticatedUser();
        if (user == null)
            return RedirectToAction("Login", "Account");

        if (user.RoleId == 1 || user.Role?.RoleName == "Admin")
            return RedirectToAction("Index", "Admin");

        return RedirectToAction("Index", "User");
    }

    public IActionResult About()
    {
        if (GetApprovedAuthenticatedUser() == null)
            return RedirectToAction("Login", "Account");

        return View();
    }

    public IActionResult Contact()
    {
        if (GetApprovedAuthenticatedUser() == null)
            return RedirectToAction("Login", "Account");

        return View();
    }

    public IActionResult Privacy()
    {
        if (GetApprovedAuthenticatedUser() == null)
            return RedirectToAction("Login", "Account");

        return View();
    }

    [HttpPost]
    public IActionResult Donate()
    {
        var user = GetApprovedAuthenticatedUser();
        if (user == null)
        {
            TempData["Hata"] = "Misafir bağışı kapalıdır. Bağış yapabilmek için onaylı üye olarak giriş yapmalısınız.";
            return RedirectToAction("Login", "Account");
        }

        return RedirectToAction("Index", "User");
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
