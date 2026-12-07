using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AegisCore.Models;

namespace AegisCore.Services;

public class FstecImportService
{
    private readonly JsonDataStore _store;
    private readonly ActivityLogService _activity;
    private const long MaxEntryBytes = 50 * 1024 * 1024;

    public FstecImportService(JsonDataStore store, ActivityLogService activity)
    {
        _store = store;
        _activity = activity;
    }

    private class Stats { public int Skipped; public int Errors; }

    public async Task<Dictionary<string, object>> ImportVulnerabilitiesAsync(IFormFile file)
    {
        var imported = new List<Vulnerability>();
        var stats = new Stats();
        var files = new List<string>();
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();

        await using var stream = file.OpenReadStream();
        if (ext == ".zip")
        {
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
            foreach (var entry in zip.Entries)
            {
                var eExt = Path.GetExtension(entry.Name).ToLowerInvariant();
                if (eExt is not (".xml" or ".csv" or ".json")) continue;
                if (entry.Length > MaxEntryBytes) { stats.Skipped++; continue; }
                // защита от zip-slip: используем только имя, не путь
                var safeName = Path.GetFileName(entry.Name);
                using var ms = new MemoryStream();
                await using (var es = entry.Open()) await es.CopyToAsync(ms);
                ms.Position = 0;
                imported.AddRange(ImportStream(ms, eExt, safeName, stats));
                files.Add(safeName);
            }
        }
        else
        {
            imported.AddRange(ImportStream(stream, ext, file.FileName, stats));
            files.Add(file.FileName);
        }

        var all = _store.Vulnerabilities;
        int added = 0, updated = 0;
        foreach (var item in imported)
        {
            var existing = all.FirstOrDefault(v =>
                (!string.IsNullOrWhiteSpace(v.BduId) && v.BduId.Equals(item.BduId, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(v.CveId) && !string.IsNullOrWhiteSpace(item.CveId) && v.CveId.Equals(item.CveId, StringComparison.OrdinalIgnoreCase)));
            if (existing == null) { all.Add(item); added++; }
            else
            {
                existing.CveId = item.CveId ?? existing.CveId;
                existing.Title = item.Title;
                existing.Description = item.Description;
                existing.Product = item.Product;
                existing.Vendor = item.Vendor ?? existing.Vendor;
                existing.Version = item.Version ?? existing.Version;
                existing.Severity = item.Severity;
                existing.Cvss = item.Cvss > 0 ? item.Cvss : existing.Cvss;
                existing.Remediation = item.Remediation ?? existing.Remediation;
                existing.Category = item.Category ?? existing.Category;
                existing.Requirements = item.Requirements ?? existing.Requirements;
                existing.CvssVector = item.CvssVector ?? existing.CvssVector;
                existing.ImportSource = item.ImportSource;
                existing.ImportedAt = DateTime.Now;
                updated++;
            }
        }
        _store.SaveVulnerabilities(all);
        _activity.Log("import_bdu", "fstec", $"Файлы: {string.Join(", ", files)}; добавлено {added}, обновлено {updated}, пропущено {stats.Skipped}, ошибок {stats.Errors}");

        return new Dictionary<string, object>
        {
            ["total"] = imported.Count,
            ["added"] = added,
            ["updated"] = updated,
            ["skipped"] = stats.Skipped,
            ["errors"] = stats.Errors,
            ["files"] = files
        };
    }

    private List<Vulnerability> ImportStream(Stream stream, string ext, string name, Stats stats)
    {
        try
        {
            return ext switch
            {
                ".xml" => ImportXml(stream, name, stats),
                ".csv" => ImportCsv(stream, name, stats),
                ".json" => ImportJson(stream, name, stats),
                _ => SniffAndImport(stream, name, stats)
            };
        }
        catch (Exception ex)
        {
            stats.Errors++;
            _activity.Log("import_bdu_error", "fstec", $"{name}: {ex.Message}");
            return new List<Vulnerability>();
        }
    }

    private List<Vulnerability> SniffAndImport(Stream stream, string name, Stats stats)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, true, 1024, leaveOpen: true);
        var head = reader.ReadToEnd();
        stream.Position = 0;
        var t = head.TrimStart();
        if (t.StartsWith("{") || t.StartsWith("[")) return ImportJson(stream, name, stats);
        if (t.StartsWith("<")) return ImportXml(stream, name, stats);
        return ImportCsv(stream, name, stats);
    }

    // ---------- XML ----------
    private List<Vulnerability> ImportXml(Stream stream, string name, Stats stats)
    {
        var list = new List<Vulnerability>();
        var doc = XDocument.Load(stream);
        var cveRegex = new Regex(@"CVE-\d{4}-\d{4,7}", RegexOptions.IgnoreCase);

        var elements = doc.Descendants().Where(e =>
            e.Name.LocalName.Equals("vulnerability", StringComparison.OrdinalIgnoreCase) ||
            e.Name.LocalName.Equals("item", StringComparison.OrdinalIgnoreCase) ||
            e.Name.LocalName.Equals("row", StringComparison.OrdinalIgnoreCase)).ToList();

        if (elements.Count > 0)
        {
            foreach (var el in elements)
            {
                try
                {
                    string Get(params string[] names) => el.Descendants().FirstOrDefault(d => names.Contains(d.Name.LocalName.ToLowerInvariant()))?.Value?.Trim() ?? "";
                    var bdu = Get("bdu_id", "identifier", "id");
                    var cve = Get("cve", "cve_id");
                    if (string.IsNullOrWhiteSpace(cve)) cve = cveRegex.Match(el.Value).Value.ToUpperInvariant();
                    var title = Get("name", "title");
                    var desc = Get("description", "details");
                    if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(desc)) { stats.Skipped++; continue; }
                    list.Add(new Vulnerability
                    {
                        BduId = string.IsNullOrWhiteSpace(bdu) ? $"XML-{Guid.NewGuid():N}" : bdu,
                        CveId = string.IsNullOrWhiteSpace(cve) ? null : cve.ToUpperInvariant(),
                        Title = title.Length > 180 ? title[..180] : title,
                        Description = desc,
                        Product = Get("product", "software"),
                        Vendor = Get("vendor"),
                        Version = Get("version"),
                        Severity = NormalizeSeverity(Get("severity", "criticality")),
                        Cvss = ParseDouble(Get("cvss", "score")),
                        Remediation = Get("remediation", "solution"),
                        Source = "FSTEC XML",
                        ImportSource = name,
                        ImportedAt = DateTime.Now
                    });
                }
                catch { stats.Errors++; }
            }
        }
        else
        {
            var blocks = doc.Descendants().Where(e => !e.HasElements).Select(e => e.Value).Where(v => !string.IsNullOrWhiteSpace(v)).ToList();
            int i = 1;
            foreach (var value in blocks)
            {
                var cve = cveRegex.Match(value).Value.ToUpperInvariant();
                if (string.IsNullOrWhiteSpace(cve)) continue;
                list.Add(new Vulnerability
                {
                    BduId = $"XML-{i++:000000}",
                    CveId = cve,
                    Title = value.Length > 180 ? value[..180] : value,
                    Description = value,
                    Product = ExtractProduct(value),
                    Severity = GuessSeverity(value),
                    Source = "FSTEC XML",
                    ImportSource = name,
                    ImportedAt = DateTime.Now
                });
            }
        }
        return list.GroupBy(v => v.CveId ?? v.BduId).Select(g => g.First()).ToList();
    }

    // ---------- CSV ----------
    private static readonly Dictionary<string, string> HeaderMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bdu_id"] = "bdu", ["identifier"] = "bdu", ["id"] = "bdu", ["идентификатор"] = "bdu",
        ["cve"] = "cve", ["cve_id"] = "cve",
        ["name"] = "title", ["title"] = "title", ["название"] = "title",
        ["description"] = "desc", ["details"] = "desc", ["описание"] = "desc",
        ["product"] = "product", ["software"] = "product", ["по"] = "product",
        ["vendor"] = "vendor", ["производитель"] = "vendor",
        ["version"] = "version", ["версия"] = "version",
        ["severity"] = "severity", ["criticality"] = "severity", ["критичность"] = "severity",
        ["cvss"] = "cvss", ["score"] = "cvss", ["оценка"] = "cvss",
        ["remediation"] = "remediation", ["solution"] = "remediation", ["решение"] = "remediation"
    };

    private List<Vulnerability> ImportCsv(Stream stream, string name, Stats stats)
    {
        var list = new List<Vulnerability>();
        using var reader = new StreamReader(stream, Encoding.UTF8, true, 1024, leaveOpen: true);
        var headerLine = reader.ReadLine();
        if (headerLine == null) return list;
        var headers = ParseCsvLine(headerLine).Select(h => HeaderMap.TryGetValue(h.Trim(), out var m) ? m : h.Trim().ToLowerInvariant()).ToList();
        string? line;
        int row = 1;
        while ((line = reader.ReadLine()) != null)
        {
            row++;
            if (string.IsNullOrWhiteSpace(line)) continue;
            try
            {
                var parts = ParseCsvLine(line);
                string Get(string key)
                {
                    var idx = headers.IndexOf(key);
                    return idx >= 0 && idx < parts.Count ? parts[idx].Trim() : "";
                }
                var joined = string.Join(" ", parts);
                var bdu = Get("bdu");
                var cve = Get("cve");
                if (string.IsNullOrWhiteSpace(cve)) cve = Regex.Match(joined, @"CVE-\d{4}-\d{4,7}", RegexOptions.IgnoreCase).Value.ToUpperInvariant();
                var title = Get("title");
                if (string.IsNullOrWhiteSpace(title)) title = joined[..Math.Min(joined.Length, 120)];
                list.Add(new Vulnerability
                {
                    BduId = string.IsNullOrWhiteSpace(bdu) ? $"CSV-{row:000000}" : bdu,
                    CveId = string.IsNullOrWhiteSpace(cve) ? null : cve,
                    Title = title,
                    Description = Get("desc") is { Length: > 0 } d ? d : joined,
                    Product = Get("product") is { Length: > 0 } p ? p : ExtractProduct(joined),
                    Vendor = Get("vendor"),
                    Version = Get("version"),
                    Severity = NormalizeSeverity(Get("severity")) is { Length: > 0 } s ? s : GuessSeverity(joined),
                    Cvss = ParseDouble(Get("cvss")),
                    Remediation = Get("remediation"),
                    Source = "FSTEC CSV",
                    ImportSource = name,
                    ImportedAt = DateTime.Now
                });
            }
            catch { stats.Errors++; }
        }
        return list;
    }

    private static List<string> ParseCsvLine(string line)
    {
        var result = new List<string>();
        var cur = new StringBuilder();
        bool inQuotes = false;
        char delim = line.Count(c => c == ';') > line.Count(c => c == ',') ? ';' : ',';
        foreach (var c in line)
        {
            if (c == '"') inQuotes = !inQuotes;
            else if (c == delim && !inQuotes) { result.Add(cur.ToString()); cur.Clear(); }
            else cur.Append(c);
        }
        result.Add(cur.ToString());
        return result;
    }

    // ---------- JSON ----------
    private List<Vulnerability> ImportJson(Stream stream, string name, Stats stats)
    {
        var list = new List<Vulnerability>();
        using var doc = JsonDocument.Parse(stream);
        JsonElement arr = doc.RootElement;
        if (arr.ValueKind == JsonValueKind.Object)
        {
            if (arr.TryGetProperty("vulnerabilities", out var v)) arr = v;
            else if (arr.TryGetProperty("items", out var i)) arr = i;
            else if (arr.TryGetProperty("records", out var r)) arr = r;
        }
        if (arr.ValueKind != JsonValueKind.Array) return list;
        int i2 = 1;
        foreach (var el in arr.EnumerateArray())
        {
            try
            {
                string Get(params string[] names)
                {
                    foreach (var n in names)
                        if (el.TryGetProperty(n, out var p) && p.ValueKind == JsonValueKind.String) return p.GetString() ?? "";
                    return "";
                }
                var bdu = Get("bdu_id", "id", "identifier");
                var cve = Get("cve_id", "cve");
                var title = Get("title", "name");
                var desc = Get("description", "details");
                if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(desc)) { stats.Skipped++; continue; }
                list.Add(new Vulnerability
                {
                    BduId = string.IsNullOrWhiteSpace(bdu) ? $"JSON-{i2++:000000}" : bdu,
                    CveId = string.IsNullOrWhiteSpace(cve) ? null : cve.ToUpperInvariant(),
                    Title = title,
                    Description = desc,
                    Product = Get("product", "software"),
                    Vendor = Get("vendor"),
                    Version = Get("version"),
                    Severity = NormalizeSeverity(Get("severity")),
                    Cvss = el.TryGetProperty("cvss_score", out var cv) && cv.ValueKind == JsonValueKind.Number ? cv.GetDouble() : ParseDouble(Get("cvss", "score")),
                    Remediation = Get("remediation", "solution"),
                    Source = "FSTEC JSON",
                    ImportSource = name,
                    ImportedAt = DateTime.Now
                });
            }
            catch { stats.Errors++; }
        }
        return list;
    }

    // ---------- helpers ----------
    private static double ParseDouble(string s) => double.TryParse(s, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;

    private static string NormalizeSeverity(string s)
    {
        var l = s.ToLowerInvariant();
        if (l.Contains("critical") || l.Contains("критич")) return "Критический";
        if (l.Contains("high") || l.Contains("высок")) return "Высокий";
        if (l.Contains("low") || l.Contains("низк")) return "Низкий";
        if (l.Contains("medium") || l.Contains("средн")) return "Средний";
        return "";
    }

    private static string ExtractProduct(string text)
    {
        var lower = text.ToLowerInvariant();
        if (lower.Contains("office")) return "Microsoft Office";
        if (lower.Contains("outlook")) return "Microsoft Outlook";
        if (lower.Contains("excel")) return "Microsoft Excel";
        if (lower.Contains("word")) return "Microsoft Word";
        if (lower.Contains("adobe")) return "Adobe Reader";
        if (lower.Contains("windows")) return "Microsoft Windows";
        if (lower.Contains("openssh")) return "OpenSSH";
        return "Unknown product";
    }

    private static string GuessSeverity(string text)
    {
        var lower = text.ToLowerInvariant();
        if (lower.Contains("critical") || lower.Contains("критич")) return "Критический";
        if (lower.Contains("high") || lower.Contains("высок")) return "Высокий";
        if (lower.Contains("low") || lower.Contains("низк")) return "Низкий";
        return "Средний";
    }
}