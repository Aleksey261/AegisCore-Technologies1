using AegisCore.Models;
using AegisCore.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AegisCore.Controllers;

[Authorize]
[Route("api/assets")]
public class AssetsController : Controller
{
    private readonly AssetService _assets;
    public AssetsController(AssetService assets) => _assets = assets;

    [HttpGet("")]
    public IActionResult List() => Json(_assets.GetAll());

    [HttpPost("sync")]
    public async Task<IActionResult> Sync() => Json(new { added = await _assets.SyncFromScanAsync() });

    [HttpPost("")]
    [Authorize(Roles = RoleNames.Administrator)]
    public IActionResult Add([FromBody] AssetRecord a) => Json(_assets.Add(a));

    [HttpDelete("{id}")]
    [Authorize(Roles = RoleNames.Administrator)]
    public IActionResult Delete(string id) => Json(new { ok = _assets.Delete(id) });
}