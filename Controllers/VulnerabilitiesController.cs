using AegisCore.Models;
using AegisCore.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AegisCore.Controllers;

[Authorize]
[Route("api/vulnerabilities")]
public class VulnerabilitiesController : Controller
{
    private readonly BduMatchService _bdu;
    public VulnerabilitiesController(BduMatchService bdu) => _bdu = bdu;

    [HttpGet("")]
    public IActionResult List() => Json(_bdu.GetOpen());

    [HttpPost("match")]
    public async Task<IActionResult> Match() => Json(await _bdu.MatchAsync());

    [HttpPost("resolve/{id}")]
    public IActionResult Resolve(string id) => Json(new { ok = _bdu.Resolve(id) });

    [HttpGet("stats")]
    public IActionResult Stats() => Json(_bdu.Stats());

    [HttpGet("recommendations")]
    public IActionResult Recommendations() => Json(_bdu.Recommendations());
}