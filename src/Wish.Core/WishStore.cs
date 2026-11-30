// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System.Text.Json;
using System.Text.Json.Nodes;

namespace Wish.Core;

/// <summary>一个账号的本地记录。</summary>
public sealed class AccountData
{
    public required string Uid { get; init; }
    public List<WishRecord> Records { get; } = new();
    /// <summary>上次从官方接口读取的时间（Unix 毫秒）。</summary>
    public long? ReadAt { get; set; }
    /// <summary>记录来自哪些文件/来源，界面上显示。</summary>
    public string Origin { get; set; } = "";

    public int Count => Records.Count;
}

/// <summary>
/// 一个数据目录：<c>accounts/&lt;uid&gt;.json</c> 每账号一个文件，写入前备份到
/// <c>backup/</c>。文件是本工具自己的 JSON（不是 UIGF），保证 64 位时间戳与顺序。
/// </summary>
public sealed class WishStore
{
    private const int MaxBackups = 20;

    public string Root { get; }
    public string AccountsDir => Path.Combine(Root, "accounts");
    public string BackupDir => Path.Combine(Root, "backup");

    public WishStore(string root)
    {
        Root = root;
        Directory.CreateDirectory(AccountsDir);
        Directory.CreateDirectory(BackupDir);
    }

    public IReadOnlyList<string> ListUids()
    {
        if (!Directory.Exists(AccountsDir)) return Array.Empty<string>();
        return Directory.EnumerateFiles(AccountsDir, "*.json")
            .Select(f => Path.GetFileNameWithoutExtension(f))
            .Where(u => u.Length > 0 && u.All(char.IsDigit))
            .OrderByDescending(u => new FileInfo(Path.Combine(AccountsDir, u + ".json")).LastWriteTimeUtc)
            .ToList();
    }

    public AccountData? Load(string uid)
    {
        var path = Path.Combine(AccountsDir, uid + ".json");
        if (!File.Exists(path)) return null;
        using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
        var root = doc.RootElement;
        var account = new AccountData { Uid = uid };
        if (root.TryGetProperty("readAt", out var readAt) && readAt.ValueKind == JsonValueKind.Number)
        {
            account.ReadAt = readAt.GetInt64();
        }
        if (root.TryGetProperty("origin", out var origin) && origin.ValueKind == JsonValueKind.String)
        {
            account.Origin = origin.GetString() ?? "";
        }
        if (root.TryGetProperty("records", out var records) && records.ValueKind == JsonValueKind.Array)
        {
            foreach (var e in records.EnumerateArray())
            {
                var id = e.TryGetProperty("id", out var idp) ? idp.GetString() ?? "" : "";
                if (id.Length == 0) continue;
                var record = new WishRecord
                {
                    Id = id,
                    GachaType = e.TryGetProperty("gachaType", out var gt) ? gt.GetInt32() : 0,
                    ItemId = e.TryGetProperty("itemId", out var ii) ? ii.GetInt32() : 0,
                    Rank = e.TryGetProperty("rank", out var r) ? r.GetInt32() : 0,
                    Time = e.TryGetProperty("time", out var t) ? t.GetInt64() : 0,
                    Name = e.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
                };
                if (record.GachaType == 0 || record.Time == 0) continue;
                account.Records.Add(record);
            }
        }
        Normalize(account);
        return account;
    }

    /// <summary>合并并保存：按 id 去重，<paramref name="incoming"/> 里同 id 的更完整时替换。</summary>
    public ImportResult Merge(string uid, IEnumerable<WishRecord> incoming, string origin, GameData data)
    {
        var account = Load(uid) ?? new AccountData { Uid = uid };
        var before = account.Records.Count;
        var existing = account.Records.ToDictionary(r => r.Id, r => r);
        var added = 0;
        var known = 0;
        var unknown = 0;
        var moved = 0;
        foreach (var record in incoming)
        {
            if (record.ItemId == 0 && record.Name.Length > 0)
            {
                record.ItemId = data.IdOf(record.Name, record.Rank == 5 ? "" : "");
            }
            if (record.ItemId == 0) unknown++;
            if (existing.TryGetValue(record.Id, out var old))
            {
                known++;
                // 同名同时间的旧记录可能缺少 itemId 或用了别的池类型，补全而不重复计数。
                if (old.ItemId == 0 && record.ItemId != 0) old.ItemId = record.ItemId;
                if (old.Name.Length == 0 && record.Name.Length > 0) old.Name = record.Name;
                if (old.GachaType != record.GachaType && old.GachaType == Pools.Character && record.GachaType == Pools.Character2)
                {
                    // 旧文件把两个角色池都写成 301：改回 400 需要更强的证据，这里只记数。
                    moved++;
                }
                continue;
            }
            existing[record.Id] = record;
            account.Records.Add(record);
            added++;
        }
        if (origin.Length > 0) account.Origin = origin;
        Normalize(account);
        var skipped = Math.Max(0, incoming.Count() - added - known);
        Save(account);
        return new ImportResult(added, known, skipped, unknown, moved);
    }

    public void Save(AccountData account)
    {
        Normalize(account);
        Directory.CreateDirectory(AccountsDir);
        var path = Path.Combine(AccountsDir, account.Uid + ".json");
        if (File.Exists(path))
        {
            Backup(path, account.Uid);
        }
        var node = new JsonObject
        {
            ["app"] = WishFiles.AppName,
            ["version"] = WishFiles.AppVersion,
            ["uid"] = account.Uid,
            ["origin"] = account.Origin,
            ["readAt"] = account.ReadAt,
            ["savedAt"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            ["count"] = account.Records.Count,
            ["records"] = new JsonArray(account.Records.Select(r => (JsonNode)new JsonObject
            {
                ["id"] = r.Id,
                ["gachaType"] = r.GachaType,
                ["itemId"] = r.ItemId,
                ["rank"] = r.Rank,
                ["time"] = r.Time,
                ["name"] = r.Name,
            }).ToArray()),
        };
        WriteAtomic(path, node.ToJsonString(new JsonSerializerOptions { WriteIndented = false }));
    }

    public void Delete(string uid)
    {
        var path = Path.Combine(AccountsDir, uid + ".json");
        if (File.Exists(path)) File.Delete(path);
    }

    /// <summary>把记录排好序：时间升序，同一时刻按 id 数值升序。</summary>
    public static void Normalize(AccountData account)
    {
        account.Records.Sort((a, b) =>
        {
            var byTime = a.Time.CompareTo(b.Time);
            if (byTime != 0) return byTime;
            return WishRecord.ByIdComparison(a, b);
        });
        // 同一个 id 只留第一条（导入来源重复时）。
        var seen = new HashSet<string>(StringComparer.Ordinal);
        account.Records.RemoveAll(r => !seen.Add(r.Id));
    }

    private void Backup(string path, string uid)
    {
        try
        {
            Directory.CreateDirectory(BackupDir);
            var target = Path.Combine(BackupDir, $"{uid}-{DateTime.Now:yyyyMMdd-HHmmss}-{Environment.TickCount64 % 1000}.json");
            File.Copy(path, target, overwrite: false);
            var old = new DirectoryInfo(BackupDir).EnumerateFiles($"{uid}-*.json")
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Skip(MaxBackups)
                .ToList();
            foreach (var file in old)
            {
                file.Delete();
            }
        }
        catch
        {
            // 备份失败不阻止保存
        }
    }

    private static void WriteAtomic(string path, string content)
    {
        var temp = path + ".tmp";
        File.WriteAllText(temp, content);
        File.Move(temp, path, overwrite: true);
    }
}
