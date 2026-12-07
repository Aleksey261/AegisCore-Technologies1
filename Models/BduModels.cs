namespace AegisCore.Models;

public class AssetRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "software";   // software | host | hardware
    public string Vendor { get; set; } = "";
    public string Product { get; set; } = "";
    public string Version { get; set; } = "";
    public string Host { get; set; } = "";
    public string Criticality { get; set; } = "medium";
    public string Source { get; set; } = "scan";
    public DateTime? LastSeen { get; set; }
}

public class AssetVulnerabilityMatch
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string AssetId { get; set; } = "";
    public string AssetName { get; set; } = "";
    public string BduId { get; set; } = "";
    public string? CveId { get; set; }
    public string Title { get; set; } = "";
    public string Severity { get; set; } = "Средний";
    public double Cvss { get; set; }
    public List<string> Requirements { get; set; } = new();
    public string Remediation { get; set; } = "";
    public string Status { get; set; } = "open";     // open | resolved
    public DateTime DetectedAt { get; set; } = DateTime.Now;
    public DateTime? DueDate { get; set; }
    public DateTime? ResolvedAt { get; set; }
}

public static class BduRequirementMap
{
    public static string ClassifyCategory(Vulnerability v)
    {
        var t = (v.Product + " " + v.Title + " " + v.Description).ToLowerInvariant();
        if (t.Contains("openssl") || t.Contains("crypto") || t.Contains("крипто")) return "crypto";
        if (t.Contains("windows") || t.Contains("linux") || t.Contains("kernel")) return "os";
        if (t.Contains("sql") || t.Contains("postgres") || t.Contains("mysql") || t.Contains("oracle") || t.Contains("субд")) return "database";
        if (t.Contains("apache") || t.Contains("nginx") || t.Contains("iis") || t.Contains("web") || t.Contains("tomcat")) return "web";
        if (t.Contains("cisco") || t.Contains("router") || t.Contains("switch") || t.Contains("сетев")) return "network";
        return "os";
    }

    public static (string[] Requirements, int Days) ForCategory(string category) => category switch
    {
        "os" => (new[] { "ФСТЭК-239 п.15", "ГОСТ Р ИСО/МЭК 27001 A.12.6.1" }, 3),
        "database" => (new[] { "ФСТЭК-239 п.18", "ГОСТ Р ИСО/МЭК 27001 A.12.6.1" }, 2),
        "web" => (new[] { "ФСТЭК-239 п.22", "ГОСТ Р ИСО/МЭК 27001 A.14.2.5" }, 5),
        "network" => (new[] { "ФСТЭК-239 п.25", "ГОСТ Р ИСО/МЭК 27001 A.13.1.1" }, 10),
        "crypto" => (new[] { "ФСТЭК-239 п.28", "ГОСТ Р ИСО/МЭК 27001 A.10.1.1" }, 3),
        _ => (new[] { "ФСТЭК-239 п.15" }, 7)
    };

    public static int DeadlineDays(string severity) => severity switch
    {
        "Критический" => 3,
        "Высокий" => 7,
        "Средний" => 30,
        "Низкий" => 90,
        _ => 30
    };
}