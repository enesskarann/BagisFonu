using bagischamp.Data;
using bagischamp.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace bagischamp.Controllers;

public class AccountController : Controller
{
    private readonly AppDbContext _context;

    public AccountController(AppDbContext context)
    {
        _context = context;
    }

    public IActionResult Login()
    {
        var userId = HttpContext.Session.GetInt32("UserId");
        var role = HttpContext.Session.GetString("UserRole");
        if (userId.HasValue && !string.IsNullOrEmpty(role))
        {
            return RedirectByRole(role);
        }

        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Login(string username, string password)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            ViewBag.Hata = "Kullanıcı adı ve şifre alanları zorunludur.";
            return View();
        }

        var trimmedUsername = username.Trim();
        var user = _context.Users
            .Include(u => u.Role)
            .FirstOrDefault(u => u.Username == trimmedUsername && u.Password == password);

        if (user == null)
        {
            ViewBag.Hata = "Kullanıcı adı veya şifre hatalı!";
            return View();
        }

        if (!user.IsApproved)
        {
            ViewBag.Uyari = "Admin onayı bekleniyor.";
            return View();
        }

        var roleName = user.Role?.RoleName ?? (user.RoleId == 1 ? "Admin" : "Üye");
        HttpContext.Session.SetInt32("UserId", user.Id);
        HttpContext.Session.SetInt32("RoleId", user.RoleId);
        HttpContext.Session.SetString("UserRole", roleName);
        HttpContext.Session.SetString("UserName", user.FullName);

        return RedirectByRole(roleName);
    }

    public IActionResult Register()
    {
        var userId = HttpContext.Session.GetInt32("UserId");
        var role = HttpContext.Session.GetString("UserRole");
        if (userId.HasValue && !string.IsNullOrEmpty(role))
        {
            return RedirectByRole(role);
        }

        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Register(string fullName, string username, string password, string confirmPassword)
    {
        ViewBag.FullName = fullName;
        ViewBag.Username = username;

        if (string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            ViewBag.Hata = "Lütfen tüm alanları doldurun.";
            return View();
        }

        if (password != confirmPassword)
        {
            ViewBag.Hata = "Şifreler eşleşmiyor.";
            return View();
        }

        var trimmedUsername = username.Trim();
        if (_context.Users.Any(u => u.Username == trimmedUsername))
        {
            ViewBag.Hata = "Bu kullanıcı adı zaten kullanılıyor.";
            return View();
        }

        var newUser = new User
        {
            FullName = fullName.Trim(),
            Username = trimmedUsername,
            Password = password,
            RoleId = 2,
            IsApproved = true
        };

        _context.Users.Add(newUser);
        _context.SaveChanges();

        TempData["Basarili"] = "Kayıt işleminiz başarılı! Şimdi giriş yapabilirsiniz.";
        return RedirectToAction("Login");
    }

    public IActionResult Logout()
    {
        HttpContext.Session.Clear();
        return RedirectToAction("Login");
    }

    private IActionResult RedirectByRole(string roleName)
    {
        if (roleName == "Admin")
            return RedirectToAction("Index", "Admin");

        return RedirectToAction("Index", "User");
    }
}
