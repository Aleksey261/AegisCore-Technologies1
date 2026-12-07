using AegisCore.Models;

namespace AegisCore.Services;

public class AssetService
{
    private readonly JsonDataStore _store;
    private readonly ActivityLogService _activity;
    public AssetService(JsonDataStore store, ActivityLogService activity) { _store = store; _activity = activity; }

    public List<AssetRecord> GetAll() => _store.Assets;

    public async Task<int> SyncFromScanAsync()
    {
        var assets = _store.Assets;
        var items = _store.PcScanItems;
        int added = 0;
        var host = Environment.MachineName;

        foreach (var sw in items.Where(i => i.Category == "Software"))
        {
            var product = sw.ItemKey;
            var version = sw.ItemValue ?? "";
            var vendor = sw.Details ?? "";
            if (string.IsNullOrWhiteSpace(product)) continue;
            var exists = assets.Any(a => a.Kind == "software" && a.Product.Equals(product, StringComparison.OrdinalIgnoreCase) && a.Version == version && a.Host == host);
            if (exists) continue;
            assets.Add(new AssetRecord { Kind = "software", Name = product, Product = product, Version = version, Vendor = vendor, Host = host, Source = "scan", LastSeen = DateTime.Now });
            added++;
        }

        foreach (var h in _store.ScanResults.Select(r => r.Host).Distinct())
        {
            if (assets.Any(a => a.Kind == "host" && a.Host == h)) continue;
            assets.Add(new AssetRecord { Kind = "host", Name = h, Host = h, Product = h, Source = "scan", LastSeen = DateTime.Now });
            added++;
        }

        _store.SaveAssets(assets);
        _activity.Log("sync_assets", "assets", $"Добавлено активов: {added}");
        return added;
    }

    public AssetRecord Add(AssetRecord a)
    {
        var assets = _store.Assets;
        a.LastSeen = DateTime.Now;
        assets.Add(a);
        _store.SaveAssets(assets);
        _activity.Log("add_asset", "assets", a.Name);
        return a;
    }

    public bool Delete(string id)
    {
        var assets = _store.Assets;
        var a = assets.FirstOrDefault(x => x.Id == id);
        if (a == null) return false;
        assets.Remove(a);
        _store.SaveAssets(assets);
        _activity.Log("delete_asset", "assets", a.Name);
        return true;
    }
}