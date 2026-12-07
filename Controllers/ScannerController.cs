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
    private readonly FstecImportService _import;
    private readonly MlClientService _ml;
    private readonly BduMatchService _bdu;
    private readonly ActivityLogService _activity;

    public ScannerController(
        JsonDataStore store,
        ScannerService scanner,
        AssessmentService assessment,
        ReportService report,
        FstecImportService import,
        MlClientService ml,
        BduMatchService bdu,
        ActivityLogService activity)
    {
        _store = store;
        _scanner = scanner;
        _assessment = assessment;
        _report = report;
        _import = import;
        _ml = ml;
        _bdu = bdu;
        _activity = activity;
    }

    private void Shell(string section)
    {
        ViewBag.ActiveModule = "scanner";
        ViewBag.ActiveSection = section;
    }

    // ================= СТРАНИЦЫ МОДУЛЯ =================

    [HttpGet("/scanner")]
    [HttpGet("/scanner/index")]
    public IActionResult Index() { Shell("main"); return View(); }

    [HttpGet("/scanner/scans")]
    public IActionResult Scans()
    {
        Shell("scans");
        return View(_store.ScanJobs.OrderByDescending(j => j.CreatedAt ?? DateTime.MinValue).ToList());
    }

    [HttpGet("/scanner/vulnerabilities")]
    public IActionResult Vulnerabilities()
    {
        Shell("vulnerabilities");
        return View(_store.Vulnerabilities.OrderByDescending(v => v.Cvss).ThenBy(v => v.Product).ToList());
    }

    [HttpGet("/scanner/bdu")]
    public IActionResult Bdu() { Shell("bdu"); return View(); }

    // Бывшая страница модуля ФСТЭК — теперь раздел сканера
    [HttpGet("/scanner/catalogs")]
    public IActionResult Catalogs() { Shell("catalogs"); return View(); }

    [HttpGet("/scanner/reports")]
    public IActionResult Reports() => Content(_report.BuildHtmlReport(), "text/html; charset=utf-8");

    [HttpGet("/scanner/report/pdf")]
    public IActionResult ReportPdf(string? scanRunId = null)
        => File(_report.BuildPdfReport(scanRunId), "application/pdf", $"aegis-report-{DateTime.Now:yyyyMMddHHmmss}.pdf");

    // ================= СКАНИРОВАНИЕ =================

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
            critical = results.Count(r => r.FstecSeverity == "Критический"),
            high = results.Count(r => r.FstecSeverity == "Высокий")
        };

        return Json(new { items = jobs, total = jobs.Count, stats });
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

    // ================= КАТАЛОГИ ФСТЭК (перенесено) =================

    [HttpGet("/api/fstec/vulnerabilities")]
    public IActionResult FstecVulnerabilities() => Json(_store.Vulnerabilities);

    [HttpGet("/api/fstec/threats")]
    public IActionResult FstecThreats() => Json(_store.Threats);

    [HttpGet("/api/fstec/industrial")]
    public IActionResult FstecIndustrial() => Json(_store.IndustrialItems);

    [HttpGet("/api/fstec/export-control")]
    public IActionResult FstecExportControl() => Json(_store.ExportControlItems);

    [HttpPost("/api/fstec/import")]
    [Authorize(Roles = RoleNames.Administrator)]
    public async Task<IActionResult> FstecImport(IFormFile file)
    {
        if (file == null || file.Length == 0) return BadRequest(new { error = "Файл не передан" });
        var result = await _import.ImportVulnerabilitiesAsync(file);
        return Json(result);
    }

    [HttpGet("/api/fstec/stats")]
    public IActionResult FstecStats()
    {
        var v = _store.Vulnerabilities;
        return Json(new
        {
            total = v.Count,
            critical = v.Count(x => x.Severity == "Критический"),
            high = v.Count(x => x.Severity == "Высокий"),
            medium = v.Count(x => x.Severity == "Средний"),
            low = v.Count(x => x.Severity == "Низкий"),
            avgCvss = v.Count > 0 ? Math.Round(v.Average(x => x.Cvss), 2) : 0,
            threats = _store.Threats.Count,
            industrial = _store.IndustrialItems.Count,
            exportControl = _store.ExportControlItems.Count
        });
    }

    [HttpGet("/api/fstec/search")]
    public IActionResult FstecSearch(string? q, string? severity, int page = 1, int limit = 20)
    {
        var query = _store.Vulnerabilities.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(q))
            query = query.Where(v => (v.BduId + v.CveId + v.Title + v.Product + v.Description)
                .Contains(q, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(severity)) query = query.Where(v => v.Severity == severity);
        var total = query.Count();
        var items = query.OrderByDescending(v => v.Cvss).Skip((page - 1) * limit).Take(limit).ToList();
        return Json(new { items, total, page, limit });
    }

    [HttpGet("/api/fstec/categories")]
    public IActionResult FstecCategories() => Json(_store.Vulnerabilities
        .GroupBy(v => v.Category ?? BduRequirementMap.ClassifyCategory(v))
        .Select(g => new { category = g.Key, count = g.Count() }));

    [HttpGet("/api/fstec/export/csv")]
    public IActionResult FstecExportCsv()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("BduId;CveId;Title;Product;Vendor;Version;Severity;Cvss;Remediation");
        foreach (var v in _store.Vulnerabilities)
            sb.AppendLine($"{v.BduId};{v.CveId};{v.Title};{v.Product};{v.Vendor};{v.Version};{v.Severity};{v.Cvss};{v.Remediation}");
        _activity.Log("export_bdu", "fstec", $"Экспортировано {_store.Vulnerabilities.Count}", HttpContext);
        return File(System.Text.Encoding.UTF8.GetBytes(sb.ToString()), "text/csv",
            $"fstec-export-{DateTime.Now:yyyyMMddHHmmss}.csv");
    }

    [HttpPost("/api/fstec/assess")]
    public IActionResult FstecAssess() => Json(new { findings = _assessment.AssessLatestScan() });

    [HttpGet("/api/fstec/report/html")]
    public IActionResult FstecReportHtml() => Content(_report.BuildHtmlReport(), "text/html; charset=utf-8");

    [HttpGet("/api/fstec/report/pdf")]
    public IActionResult FstecReportPdf()
        => File(_report.BuildPdfReport(), "application/pdf", $"fstec-report-{DateTime.Now:yyyyMMddHHmmss}.pdf");

    [HttpPost("/api/fstec/ml/analyze")]
    public async Task<IActionResult> FstecAnalyzeWithMl()
        => Content(await _ml.AnalyzeAsync(new { findings = _store.AssessmentFindings.Take(100) }), "application/json");

    // ---- CRUD: угрозы УБИ ----
    [HttpPost("/api/fstec/threats")]
    [Authorize(Roles = RoleNames.Administrator)]
    public IActionResult AddThreat([FromBody] FstecThreat item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.Name))
            return BadRequest(new { error = "Не указано наименование угрозы" });

        var list = _store.Threats;
        item.Id = Guid.NewGuid().ToString();
        if (string.IsNullOrWhiteSpace(item.Code)) item.Code = $"УБИ.{list.Count + 1:000}";
        if (string.IsNullOrWhiteSpace(item.Severity)) item.Severity = "Средний";
        if (string.IsNullOrWhiteSpace(item.SourceModule)) item.SourceModule = "Вручную";
        list.Add(item);
        _store.SaveThreats(list);
        _activity.Log("add_threat", "fstec", item.Code, HttpContext);
        return Json(new { ok = true, item });
    }

    [HttpDelete("/api/fstec/threats/{id}")]
    [Authorize(Roles = RoleNames.Administrator)]
    public IActionResult DeleteThreat(string id)
    {
        var list = _store.Threats;
        var item = list.FirstOrDefault(x => x.Id == id);
        if (item == null) return NotFound(new { error = "Запись не найдена" });
        list.Remove(item);
        _store.SaveThreats(list);
        _activity.Log("delete_threat", "fstec", item.Code, HttpContext);
        return Json(new { ok = true });
    }

    // ---- CRUD: АСУ ТП ----
    [HttpPost("/api/fstec/industrial")]
    [Authorize(Roles = RoleNames.Administrator)]
    public IActionResult AddIndustrial([FromBody] IndustrialSecurityItem item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.Name))
            return BadRequest(new { error = "Не указано наименование" });

        var list = _store.IndustrialItems;
        item.Id = Guid.NewGuid().ToString();
        if (string.IsNullOrWhiteSpace(item.RiskLevel)) item.RiskLevel = "Средний";
        list.Add(item);
        _store.SaveIndustrialItems(list);
        _activity.Log("add_industrial", "fstec", item.Name, HttpContext);
        return Json(new { ok = true, item });
    }

    [HttpDelete("/api/fstec/industrial/{id}")]
    [Authorize(Roles = RoleNames.Administrator)]
    public IActionResult DeleteIndustrial(string id)
    {
        var list = _store.IndustrialItems;
        var item = list.FirstOrDefault(x => x.Id == id);
        if (item == null) return NotFound(new { error = "Запись не найдена" });
        list.Remove(item);
        _store.SaveIndustrialItems(list);
        _activity.Log("delete_industrial", "fstec", item.Name, HttpContext);
        return Json(new { ok = true });
    }

    // ---- CRUD: экспортный контроль ----
    [HttpPost("/api/fstec/export-control")]
    [Authorize(Roles = RoleNames.Administrator)]
    public IActionResult AddExportControl([FromBody] ExportControlItem item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.Name))
            return BadRequest(new { error = "Не указано наименование" });

        var list = _store.ExportControlItems;
        item.Id = Guid.NewGuid().ToString();
        list.Add(item);
        _store.SaveExportControlItems(list);
        _activity.Log("add_export_control", "fstec", item.Name, HttpContext);
        return Json(new { ok = true, item });
    }

    [HttpDelete("/api/fstec/export-control/{id}")]
    [Authorize(Roles = RoleNames.Administrator)]
    public IActionResult DeleteExportControl(string id)
    {
        var list = _store.ExportControlItems;
        var item = list.FirstOrDefault(x => x.Id == id);
        if (item == null) return NotFound(new { error = "Запись не найдена" });
        list.Remove(item);
        _store.SaveExportControlItems(list);
        _activity.Log("delete_export_control", "fstec", item.Name, HttpContext);
        return Json(new { ok = true });
    }
}