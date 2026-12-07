using System.Security.Claims;
using AegisCore.Models;

namespace AegisCore.Services;

public class ActivityLogService
{
    private readonly JsonDataStore _store;
    public ActivityLogService(JsonDataStore store) => _store = store;

    public void Log(string action, string module, string? details, HttpContext? http = null)
    {
        var entry = new ActivityLogEntry
        {
            Action = action,
            Module = module,
            Details = details,
            UserId = http?.User?.FindFirstValue(ClaimTypes.NameIdentifier),
            UserName = http?.User?.Identity?.Name,
            IpAddress = http?.Connection?.RemoteIpAddress?.ToString()
        };
        var list = _store.ActivityLog;
        list.Add(entry);
        // ограничиваем журнал 5000 записями
        if (list.Count > 5000) list = list.Skip(list.Count - 5000).ToList();
        _store.SaveActivityLog(list);
    }

    public (List<ActivityLogEntry> items, int total) Query(
        DateTime? from = null, DateTime? to = null, string? user = null,
        string? action = null, string? module = null, int page = 1, int pageSize = 50)
    {
        var q = _store.ActivityLog.AsEnumerable();
        if (from.HasValue) q = q.Where(e => e.Timestamp >= from.Value);
        if (to.HasValue) q = q.Where(e => e.Timestamp <= to.Value);
        if (!string.IsNullOrWhiteSpace(user)) q = q.Where(e => (e.UserName ?? "").Contains(user, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(action)) q = q.Where(e => e.Action == action);
        if (!string.IsNullOrWhiteSpace(module)) q = q.Where(e => e.Module == module);
        var ordered = q.OrderByDescending(e => e.Timestamp).ToList();
        var total = ordered.Count;
        var items = ordered.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return (items, total);
    }
}