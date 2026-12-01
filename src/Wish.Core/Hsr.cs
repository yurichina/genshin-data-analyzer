// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System.Text.Json;
using System.Text.Json.Nodes;

namespace Wish.Core;

/// <summary>星铁卡池定义（只做跃迁记录/分析/历史卡池）。</summary>
public sealed record HsrPool(string Type, string Name, int HardPity);

public static class HsrPools
{
    public static readonly HsrPool[] All =
    {
        new("11", "角色活动跃迁", 90),
        new("12", "光锥活动跃迁", 80),
        new("1", "常驻跃迁", 90),
        new("2", "新手跃迁", 50),
        new("21", "角色联动跃迁", 90),
        new("22", "光锥联动跃迁", 80),
    };

    public static HsrPool? Of(string type) => All.FirstOrDefault(p => p.Type == type);
}

/// <summary>星铁跃迁记录（兼容 StarRailWarpExport 的 gacha-list：result 是 [类型, 记录数组] 分组）。</summary>
public sealed class HsrAccount
{
    public string Uid { get; set; } = "";
    public string Region { get; set; } = "";
    public int RegionTimeZone { get; set; } = 8;
    public string Lang { get; set; } = "zh-cn";
    public List<WishRecord> Records { get; } = new();
}

public static class HsrFiles
{
    /// <summary>星铁数据目录：data\hsr。</summary>
    public static string Folder => Path.Combine(AppPaths.DataDir, "hsr");

    /// <summary>星铁记录文件：data\hsr\warp.json。</summary>
    public static string WarpFile => Path.Combine(Folder, "warp.json");

    /// <summary>读本地记录；没有或解析失败返回 null。</summary>
    public static HsrAccount? TryLoad()
    {
        try
        {
            return File.Exists(WarpFile) ? Parse(File.ReadAllText(WarpFile)) : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>写回本地记录（gacha-list 结构）。</summary>
    public static void Save(HsrAccount account)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(WarpFile, ToGachaList(account));
    }

    public static HsrAccount Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var account = new HsrAccount();
        if (root.ValueKind == JsonValueKind.Array)
        {
            ReadRecords(root, account);
            if (account.Records.Count == 0) throw new WishFiles.WishFileException("没有读到任何跃迁记录，文件已保留。");
            return account;
        }
        if (root.ValueKind != JsonValueKind.Object) throw new WishFiles.WishFileException("不是星铁跃迁记录文件。");

        account.Uid = Str(root, "uid");
        account.Region = Str(root, "region");
        var lang = Str(root, "lang");
        if (lang.Length > 0) account.Lang = lang;
        if (root.TryGetProperty("region_time_zone", out var tz) && tz.TryGetInt32(out var zone)) account.RegionTimeZone = zone;

        // UIGF v4 的星铁格式：{"info":..., "hkrpg":[{"uid":...,"list":[...]}]}
        if (root.TryGetProperty("hkrpg", out var hkrpg) && hkrpg.ValueKind == JsonValueKind.Array)
        {
            foreach (var entry in hkrpg.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object) continue;
                if (string.IsNullOrEmpty(account.Uid)) account.Uid = Str(entry, "uid");
                if (string.IsNullOrEmpty(account.Lang)) account.Lang = Str(entry, "lang");
                if (entry.TryGetProperty("region_time_zone", out var z) && z.TryGetInt32(out var zz)) account.RegionTimeZone = zz;
                if (entry.TryGetProperty("list", out var rows) && rows.ValueKind == JsonValueKind.Array) ReadRecords(rows, account);
            }
            if (account.Records.Count == 0) throw new WishFiles.WishFileException("UIGF 文件里没有星铁跃迁记录（hkrpg.list）。");
            return account;
        }

        if (root.TryGetProperty("result", out var result) && result.ValueKind == JsonValueKind.Array)
        {
            foreach (var group in result.EnumerateArray())
            {
                if (group.ValueKind != JsonValueKind.Array) continue;
                if (group.GetArrayLength() >= 2 && group[1].ValueKind == JsonValueKind.Array)
                {
                    ReadRecords(group[1], account, TryType(group[0]));
                }
                else
                {
                    ReadRecords(group, account);
                }
            }
        }
        else if (root.TryGetProperty("list", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            ReadRecords(list, account);
        }
        else
        {
            throw new WishFiles.WishFileException("这个文件里没有跃迁记录（result / list / hkrpg）。");
        }
        if (account.Records.Count == 0) throw new WishFiles.WishFileException("没有读到任何跃迁记录，文件已保留。");
        return account;
    }

    private static int? TryType(JsonElement e) =>
        int.TryParse(AsString(e), out var t) ? t : null;

    private static void ReadRecords(JsonElement array, HsrAccount account, int? groupType = null)
    {
        var sequence = 0;
        foreach (var e in array.EnumerateArray())
        {
            // 旧版 gacha-list：一行是 [时间, 名字, 类型, 星级] 数组。
            if (e.ValueKind == JsonValueKind.Array)
            {
                if (groupType is null || e.GetArrayLength() < 4) continue;
                var cellTime = AsString(e[0]);
                if (cellTime.Length == 0) continue;
                var cellAt = WishFiles.ParseTime(cellTime);
                sequence++;
                account.Records.Add(new WishRecord
                {
                    Id = (cellAt * 1000 + sequence % 1000).ToString(),
                    GachaType = groupType.Value,
                    ItemId = 0,
                    Name = AsString(e[1]),
                    Rank = int.TryParse(AsString(e[3]), out var cellRank) ? cellRank : 0,
                    Time = cellAt,
                });
                continue;
            }
            if (e.ValueKind != JsonValueKind.Object) continue;
            var timeText = Str(e, "time");
            if (timeText.Length == 0) continue;
            var time = WishFiles.ParseTime(timeText);
            var id = Str(e, "id");
            if (id.Length == 0)
            {
                sequence++;
                id = (time * 1000 + sequence % 1000).ToString();
            }
            var type = int.TryParse(Str(e, "gacha_type"), out var gachaType) ? gachaType : groupType ?? 0;
            if (type == 0) continue;
            account.Records.Add(new WishRecord
            {
                Id = id,
                GachaType = type,
                ItemId = int.TryParse(Str(e, "item_id"), out var item) ? item : 0,
                Name = Str(e, "name"),
                GachaId = Str(e, "gacha_id"),
                Rank = int.TryParse(Str(e, "rank_type"), out var rank) ? rank : 0,
                Time = time,
            });
        }
    }

    /// <summary>写回 StarRailWarpExport 可读的 gacha-list 结构。</summary>
    public static string ToGachaList(HsrAccount account)
    {
        var groups = new JsonArray();
        foreach (var pool in HsrPools.All)
        {
            var list = account.Records
                .Where(r => r.GachaType.ToString() == pool.Type)
                .OrderBy(r => r.Time)
                .Select(r => new JsonObject
                {
                    ["id"] = r.Id,
                    ["item_id"] = r.ItemId.ToString(),
                    ["item_type"] = r.ItemId / 1000 is 20 or 21 or 22 or 23 ? "光锥" : "角色",
                    ["name"] = r.Name,
                    ["rank_type"] = r.Rank.ToString(),
                    ["time"] = DateTimeOffset.FromUnixTimeMilliseconds(r.Time).ToOffset(TimeSpan.FromHours(8))
                        .ToString("yyyy-MM-dd HH:mm:ss"),
                    ["gacha_id"] = r.GachaId,
                    ["gacha_type"] = r.GachaType.ToString(),
                    ["count"] = "1",
                })
                .ToArray();
            if (list.Length > 0) groups.Add(new JsonArray(JsonValue.Create(pool.Type)!, new JsonArray(list)));
        }
        var root = new JsonObject
        {
            ["uid"] = account.Uid,
            ["lang"] = account.Lang,
            ["region"] = account.Region,
            ["region_time_zone"] = account.RegionTimeZone,
            ["typeMap"] = new JsonArray(HsrPools.All.Select(p => (JsonNode)JsonValue.Create(p.Name)!).ToArray()),
            ["result"] = groups,
            ["time"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
    }

    private static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var p) ? AsString(p) : "";

    private static string AsString(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.String => e.GetString() ?? "",
        JsonValueKind.Number => e.ToString(),
        _ => "",
    };
}

public sealed record HsrPoolStats(
    string Type, string Name, int Total, int FiveCount, int FourCount, int Pity, int HardPity, double Average,
    IReadOnlyList<WishRecord> FiveStars);

public static class HsrAnalysis
{
    public static IReadOnlyList<HsrPoolStats> Analyze(IEnumerable<WishRecord> records)
    {
        var list = records.OrderBy(r => r.Time).ToList();
        var result = new List<HsrPoolStats>();
        foreach (var pool in HsrPools.All)
        {
            var pulls = list.Where(r => r.GachaType.ToString() == pool.Type).ToList();
            if (pulls.Count == 0) continue;
            var five = pulls.Where(r => r.Rank == 5).ToList();
            var pity = 0;
            foreach (var r in pulls) pity = r.Rank == 5 ? 0 : pity + 1;
            result.Add(new HsrPoolStats(pool.Type, pool.Name, pulls.Count, five.Count,
                pulls.Count(r => r.Rank == 4), pity, pool.HardPity,
                five.Count == 0 ? pulls.Count : (double)pulls.Count / five.Count, five));
        }
        return result;
    }
}
