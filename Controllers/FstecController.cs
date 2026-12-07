using AegisCore.Models;
using AegisCore.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AegisCore.Controllers;

[Authorize]
public class FstecController : Controller
{
    private readonly JsonDataStore _store;
    private readonly FstecImportService _import;
    private readonly AssessmentService _assessment;
    private readonly ReportService _report;
    private readonly MlClientService _ml;
    private readonly BduMatchService _bdu;
    private readonly ActivityLogService _activity;

    public FstecController(JsonDataStore store, FstecImportService import, AssessmentService assessment, ReportService report, MlClientService ml, BduMatchService bdu, ActivityLogService activity)
    {
        _store = store; _import = import; _assessment = assessment; _report = report; _ml = ml; _bdu = bdu; _activity = activity;
    }

    [HttpGet("/fstec")]
    [HttpGet("/fstec/index")]
    public IActionResult Index() => View();

    [HttpGet("/api/fstec/vulnerabilities")]
    public IActionResult Vulnerabilities() => Json(_store.Vulnerabilities);

    [HttpGet("/api/fstec/threats")]
    public IActionResult Threats() => Json(_store.Threats);

    [HttpGet("/api/fstec/industrial")]
    public IActionResult Industrial() => Json(_store.IndustrialItems);

    [HttpGet("/api/fstec/export-control")]
    public IActionResult ExportControl() => Json(_store.ExportControlItems);

    [HttpPost("/api/fstec/import")]
    [Authorize(Roles = RoleNames.Administrator)]
    public async Task<IActionResult> Import(IFormFile file)
    {
        if (file == null || file.Length == 0) return BadRequest(new { error = "Файл не передан" });
        var result = await _import.ImportVulnerabilitiesAsync(file);
        return Json(result);
    }

    [HttpGet("/api/fstec/stats")]
    public IActionResult Stats()
    {
        var v = _store.Vulnerabilities;
        return Json(new
        {
            total = v.Count,
            critical = v.Count(x => x.Severity == "Критический"),
            high = v.Count(x => x.Severity == "Высокий"),
            medium = v.Count(x => x.Severity == "Средний"),
            low = v.Count(x => x.Severity == "Низкий"),
            avgCvss = v.Count > 0 ? Math.Round(v.Average(x => x.Cvss), 2) : 0
        });
    }

    [HttpGet("/api/fstec/search")]
    public IActionResult Search(string? q, string? severity, int page = 1, int limit = 20)
    {
        var query = _store.Vulnerabilities.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(q))
            query = query.Where(v => (v.BduId + v.CveId + v.Title + v.Product + v.Description).Contains(q, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(severity)) query = query.Where(v => v.Severity == severity);
        var total = query.Count();
        var items = query.OrderByDescending(v => v.Cvss).Skip((page - 1) * limit).Take(limit).ToList();
        return Json(new { items, total, page, limit });
    }

    [HttpGet("/api/fstec/categories")]
    public IActionResult Categories() => Json(_store.Vulnerabilities.GroupBy(v => v.Category ?? BduRequirementMap.ClassifyCategory(v)).Select(g => new { category = g.Key, count = g.Count() }));

    [HttpGet("/api/fstec/export/csv")]
    public IActionResult ExportCsv()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("BduId;CveId;Title;Product;Vendor;Version;Severity;Cvss;Remediation");
        foreach (var v in _store.Vulnerabilities)
            sb.AppendLine($"{v.BduId};{v.CveId};{v.Title};{v.Product};{v.Vendor};{v.Version};{v.Severity};{v.Cvss};{v.Remediation}");
        _activity.Log("export_bdu", "fstec", $"Экспортировано {_store.Vulnerabilities.Count}");
        return File(System.Text.Encoding.UTF8.GetBytes(sb.ToString()), "text/csv", $"fstec-export-{DateTime.Now:yyyyMMddHHmmss}.csv");
    }

    [HttpPost("/api/fstec/assess")]
    public IActionResult Assess() => Json(new { findings = _assessment.AssessLatestScan() });

    [HttpGet("/api/fstec/report/html")]
    public IActionResult ReportHtml() => Content(_report.BuildHtmlReport(), "text/html; charset=utf-8");

    [HttpGet("/api/fstec/report/pdf")]
    public IActionResult ReportPdf() => File(_report.BuildPdfReport(), "application/pdf", $"fstec-report-{DateTime.Now:yyyyMMddHHmmss}.pdf");

    [HttpPost("/api/fstec/ml/analyze")]
    public async Task<IActionResult> AnalyzeWithMl() => Content(await _ml.AnalyzeAsync(new { findings = _store.AssessmentFindings.Take(100) }), "application/json");
}