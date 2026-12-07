using System.Security.Claims;
using AegisCore.Models;
using AegisCore.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AegisCore.Controllers;

public class AuthController : Controller
{
    private readonly UserService _users;
    private readonly ActivityLogService _activity;

    public AuthController(UserService users, ActivityLogService activity)
    {
        _users = users;
        _activity = activity;
    }

    [AllowAnonymous]
    [HttpGet("/login")]
    public IActionResult Login() => View();

    [AllowAnonymous]
    [HttpPost("/login")]
    public async Task<IActionResult> LoginPost(string username, string password)
    {
        var user = _users.Validate(username, password);
        if (user == null)
        {
            _activity.Log("login_failed", "auth", $"Неудачная попытка входа: {username}", HttpContext);
            ViewBag.Error = "Неверный логин или пароль";
            return View("Login");
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id),
            new(ClaimTypes.Name, user.UserName),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Role, user.Role),
            new("full_name", user.FullName)
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));

        _users.TouchLogin(user.Id);
        _activity.Log("login", "auth", "Успешный вход в систему", HttpContext);
        return RedirectToAction("Dashboard", "Home");
    }

    [Authorize]
    [HttpPost("/logout")]
    public async Task<IActionResult> Logout()
    {
        _activity.Log("logout", "auth", "Выход из системы", HttpContext);
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Index", "Home");
    }

    [Authorize]
    [HttpGet("/account/password")]
    public IActionResult ChangePassword() => View();

    [Authorize]
    [HttpPost("/account/password")]
    public IActionResult ChangePasswordPost(string currentPassword, string newPassword, string confirmPassword)
    {
        if (newPassword != confirmPassword)
        {
            ViewBag.Error = "Новый пароль и подтверждение не совпадают";
            return View("ChangePassword");
        }
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var (ok, error) = _users.ChangePassword(id, currentPassword, newPassword);
        if (!ok)
        {
            ViewBag.Error = error;
            return View("ChangePassword");
        }
        _activity.Log("change_password", "auth", "Смена пароля", HttpContext);
        ViewBag.Success = "Пароль успешно изменён";
        return View("ChangePassword");
    }
}