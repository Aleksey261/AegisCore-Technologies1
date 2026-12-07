using AegisCore.Models;
using AegisCore.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AegisCore.Controllers;

[Authorize]
public class ScannerController : Controller
{
    private readonly JsonDataStore _store;
    private readonly ScannerService _scanner;
    private readonly AssessmentService _assessment;
    private readonly ReportService _report;

    public ScannerController(JsonDataStore store, ScannerService scanner, AssessmentService assessment, ReportService report)
    {
        _store = store;
        _scanner = scanner;
        _assessment = assessment;
        _report = report;
    }

    private void Shell(string section)
    {
        ViewBag.ActiveModule = "scanner";
        ViewBag.ActiveSection = section;
    }

    [HttpGet("/scanner")]
    [HttpGet("/scanner/index")]
    public IActionResult Index()
    {
        Shell("main");
        return View();
    }

    [HttpGet("/scanner/scans")]
    public IActionResult Scans()
    {
        Shell("scans");
        return View(_store.ScanJobs.OrderByDescending(j => j.CreatedAt).ToList());
    }

    [HttpGet("/scanner/vulnerabilities")]
    public IActionResult Vulnerabilities()
    {
        Shell("vulnerabilities");
        return View(_store.Vulnerabilities.OrderByDescending(v => v.Cvss).ThenBy(v => v.Product).ToList());
    }

    [HttpGet("/scanner/bdu")]
    public IActionResult Bdu()
    {
        Shell("bdu");
        return View();
    }

    [HttpGet("/scanner/reports")]
    public IActionResult Reports() => Content(_report.BuildHtmlReport(), "text/html; charset=utf-8");

    [HttpGet("/scanner/report/pdf")]
    public IActionResult ReportPdf(string? scanRunId = null)
        => File(_report.BuildPdfReport(scanRunId), "application/pdf", $"aegis-report-{DateTime.Now:yyyyMMddHHmmss}.pdf");

    [HttpPost("/scanner/start")]
    public async Task<IActionResult> Start(string target = "127.0.0.1", string scanMode = "C1")
    {
        if (string.IsNullOrWhiteSpace(target))
            return BadRequest(new { ok = false, error = "Не указана цель сканирования" });

        var job = await _scanner.StartScanAsync(target.Trim(), scanMode);
        return Json(new { ok = true, job.JobId, job.Status, job.PortsScanned, job.VulnerabilitiesFound });
    }

    [HttpPost("/scanner/assess")]
    public IActionResult Assess()
    {
        var findings = _assessment.AssessLatestScan();
        return Json(new
        {
            ok = true,
            total = findings.Count,
            critical = findings.Count(f => f.Risk == "Критический"),
            high = findings.Count(f => f.Risk == "Высокий")
        });
    }

    // ===== JSON API для консоли сканера =====

    [HttpGet("/api/scanner/jobs")]
    public IActionResult JobsApi()
    {
        var jobs = _store.ScanJobs.OrderByDescending(j => j.CreatedAt ?? DateTime.MinValue).ToList();
        var results = _store.ScanResults;

        var stats = new
        {
            total = jobs.Count,
            completed = jobs.Count(j => string.Equals(j.Status, "COMPLETED", StringComparison.OrdinalIgnoreCase)),
            running = jobs.Count(j => string.Equals(j.Status, "RUNNING", StringComparison.OrdinalIgnoreCase)),
            failed = jobs.Count(j => string.Equals(j.Status, "FAILED", StringComparison.OrdinalIgnoreCase)),
            ports = jobs.Sum(j => j.PortsScanned ?? 0),
            found = jobs.Sum(j => j.VulnerabilitiesFound ?? 0),
            critical = results.Count(r => string.Equals(r.FstecSeverity, "Критический", StringComparison.OrdinalIgnoreCase)),
            high = results.Count(r => string.Equals(r.FstecSeverity, "Высокий", StringComparison.OrdinalIgnoreCase))
        };

        var trend = jobs.OrderBy(j => j.CreatedAt ?? DateTime.MinValue)
                        .TakeLast(12)
                        .Select(j => j.VulnerabilitiesFound ?? 0)
                        .ToList();
        if (trend.Count == 0) trend = new List<int> { 0, 0, 0, 0, 0, 0 };

        return Json(new { items = jobs, total = jobs.Count, stats, trend });
    }

    [HttpGet("/api/scanner/job/{jobId}")]
    public IActionResult JobApi(string jobId)
    {
        var job = _store.ScanJobs.FirstOrDefault(j =>
            string.Equals(j.JobId, jobId, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(j.Id, jobId, StringComparison.OrdinalIgnoreCase));

        if (job == null) return NotFound(new { error = "Сканирование не найдено" });

        var results = _store.ScanResults
            .Where(r => string.Equals(r.ScanJobId, job.JobId, StringComparison.OrdinalIgnoreCase))
            .OrderBy(r => r.Port ?? 0)
            .ToList();

        return Json(new { job, results });
    }

    [HttpGet("/api/scanner/vulnerabilities")]
    public IActionResult VulnerabilitiesApi()
    {
        var items = _store.Vulnerabilities.OrderByDescending(v => v.Cvss).ThenBy(v => v.Product).ToList();
        return Json(new
        {
            items,
            total = items.Count,
            critical = items.Count(v => v.Severity == "Критический"),
            high = items.Count(v => v.Severity == "Высокий"),
            medium = items.Count(v => v.Severity == "Средний"),
            low = items.Count(v => v.Severity == "Низкий")
        });
    }
}