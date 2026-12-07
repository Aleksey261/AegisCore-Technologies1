using AegisCore.Models;

namespace AegisCore.Services;

public class BduMatchService
{
    private readonly JsonDataStore _store;
    private readonly ActivityLogService _activity;
    public BduMatchService(JsonDataStore store, ActivityLogService activity) { _store = store; _activity = activity; }

    public async Task<Dictionary<string, object>> MatchAsync()
    {
        var assets = _store.Assets.Where(a => a.Kind == "software").ToList();
        var vulns = _store.Vulnerabilities;
        var matches = _store.Matches;
        int created = 0;

        foreach (var asset in assets)
        {
            foreach (var v in vulns)
            {
                if (!IsMatch(asset, v)) continue;
                var exists = matches.Any(m => m.AssetId == asset.Id && m.BduId == v.BduId && m.Status == "open");
                if (exists) continue;
                var category = string.IsNullOrWhiteSpace(v.Category) ? BduRequirementMap.ClassifyCategory(v) : v.Category!;
                var (reqs, days) = BduRequirementMap.ForCategory(category);
                matches.Add(new AssetVulnerabilityMatch
                {
                    AssetId = asset.Id,
                    AssetName = asset.Name,
                    BduId = v.BduId,
                    CveId = v.CveId,
                    Title = v.Title,
                    Severity = v.Severity,
                    Cvss = v.Cvss,
                    Requirements = reqs.ToList(),
                    Remediation = v.Remediation ?? "Обновить ПО / применить патч.",
                    Status = "open",
                    DetectedAt = DateTime.Now,
                    DueDate = DateTime.Now.AddDays(Math.Min(days, BduRequirementMap.DeadlineDays(v.Severity)))
                });
                created++;
            }
        }
        _store.SaveMatches(matches);
        _activity.Log("bdu_match", "fstec", $"Создано сопоставлений: {created}");
        return new Dictionary<string, object> { ["created"] = created, ["totalOpen"] = matches.Count(m => m.Status == "open") };
    }

    private static bool IsMatch(AssetRecord a, Vulnerability v)
    {
        if (string.IsNullOrWhiteSpace(v.Product)) return false;
        var ap = a.Product.ToLowerInvariant();
        var vp = v.Product.ToLowerInvariant();
        bool productMatch = ap.Contains(vp) || vp.Contains(ap);
        if (!productMatch) return false;
        if (!string.IsNullOrWhiteSpace(a.Vendor) && !string.IsNullOrWhiteSpace(v.Vendor) &&
            !a.Vendor.Equals(v.Vendor, StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.IsNullOrWhiteSpace(v.Version) && !string.IsNullOrWhiteSpace(a.Version) &&
            !a.Version.StartsWith(v.Version, StringComparison.OrdinalIgnoreCase) &&
            !v.Version.Equals(a.Version, StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    public List<AssetVulnerabilityMatch> GetOpen() => _store.Matches.Where(m => m.Status == "open").OrderByDescending(m => m.Cvss).ToList();

    public bool Resolve(string id)
    {
        var matches = _store.Matches;
        var m = matches.FirstOrDefault(x => x.Id == id);
        if (m == null) return false;
        m.Status = "resolved";
        m.ResolvedAt = DateTime.Now;
        _store.SaveMatches(matches);
        _activity.Log("resolve_match", "fstec", m.BduId);
        return true;
    }

    public object Stats()
    {
        var m = _store.Matches;
        return new
        {
            total = m.Count,
            open = m.Count(x => x.Status == "open"),
            resolved = m.Count(x => x.Status == "resolved"),
            critical = m.Count(x => x.Status == "open" && x.Severity == "Критический"),
            high = m.Count(x => x.Status == "open" && x.Severity == "Высокий")
        };
    }

    public object Recommendations() => GetOpen().Select(m => new
    {
        m.Id, m.AssetName, m.BduId, m.CveId, m.Title, m.Severity, m.Cvss,
        m.Requirements, m.Remediation, m.DueDate,
        priority = m.Cvss >= 9 ? "critical" : m.Cvss >= 7 ? "high" : m.Cvss >= 4 ? "medium" : "low"
    });
}