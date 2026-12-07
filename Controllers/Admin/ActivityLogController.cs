using AegisCore.Models;
using AegisCore.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AegisCore.Controllers.Admin;

[Authorize(Roles = RoleNames.Administrator)]
[Route("admin/activity")]
public class ActivityLogController : Controller
{
    private readonly ActivityLogService _activity;
    public ActivityLogController(ActivityLogService activity) => _activity = activity;

    [HttpGet("")]
    public IActionResult Index(DateTime? from, DateTime? to, string? user, string? action, string? module, int page = 1)
    {
        const int pageSize = 50;
        var (items, total) = _activity.Query(from, to, user, action, module, page, pageSize);
        ViewBag.From = from; ViewBag.To = to; ViewBag.User = user; ViewBag.Action = action; ViewBag.Module = module;
        ViewBag.Page = page; ViewBag.TotalPages = (int)Math.Ceiling(total / (double)pageSize); ViewBag.Total = total;
        return View(items);
    }
}