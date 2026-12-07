using System.Security.Claims;
using AegisCore.Models;
using AegisCore.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AegisCore.Controllers.Admin;

[Authorize(Roles = RoleNames.Administrator)]
[Route("admin/users")]
public class UsersController : Controller
{
    private readonly UserService _users;
    private readonly ActivityLogService _activity;
    public UsersController(UserService users, ActivityLogService activity) { _users = users; _activity = activity; }

    private string CurrentId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet("")]
    public IActionResult Index(string? q, string? role, bool? active, int page = 1)
    {
        const int pageSize = 20;
        var all = _users.GetAll(q, role, null, active);
        var total = all.Count;
        var items = all.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        ViewBag.Q = q; ViewBag.Role = role; ViewBag.Active = active;
        ViewBag.Page = page; ViewBag.TotalPages = (int)Math.Ceiling(total / (double)pageSize);
        ViewBag.Roles = RoleNames.All;
        return View(items);
    }

    [HttpGet("create")]
    public IActionResult Create() { ViewBag.Roles = RoleNames.All; return View(); }

    [HttpPost("create")]
    public IActionResult CreatePost(string userName, string email, string password,
        string fullName, string role, string? department, bool isActive = true)
    {
        var (ok, error) = _users.Create(userName, email, password, fullName, role, department, isActive);
        if (!ok) { ViewBag.Error = error; ViewBag.Roles = RoleNames.All; return View("Create"); }
        _activity.Log("create_user", "users", $"Создан пользователь {userName}", HttpContext);
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("edit/{id}")]
    public IActionResult Edit(string id)
    {
        var u = _users.GetById(id);
        if (u == null) return NotFound();
        ViewBag.Roles = RoleNames.All;
        return View(u);
    }

    [HttpPost("edit/{id}")]
    public IActionResult EditPost(string id, string fullName, string email, string role, string? department, bool isActive)
    {
        var (ok, error) = _users.Update(id, fullName, email, role, department, isActive, CurrentId);
        if (!ok)
        {
            ViewBag.Error = error; ViewBag.Roles = RoleNames.All;
            return View("Edit", _users.GetById(id));
        }
        _activity.Log("update_user", "users", $"Обновлён пользователь {id}", HttpContext);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("delete/{id}")]
    public IActionResult Delete(string id)
    {
        var (ok, error) = _users.Delete(id, CurrentId);
        TempData["Msg"] = ok ? "Пользователь деактивирован" : error;
        _activity.Log(ok ? "deactivate_user" : "deactivate_user_failed", "users", $"{id}: {error ?? "ok"}", HttpContext);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("reset-password/{id}")]
    public IActionResult ResetPassword(string id, string newPassword)
    {
        var (ok, error) = _users.ResetPassword(id, newPassword);
        TempData["Msg"] = ok ? "Пароль сброшен" : error;
        _activity.Log("reset_password", "users", $"{id}: {error ?? "ok"}", HttpContext);
        return RedirectToAction(nameof(Index));
    }
}