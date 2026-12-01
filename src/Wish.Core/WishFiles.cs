// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Wish.Core;

/// <summary>
/// 抽卡记录文件的读写：UIGF v4（默认导出）、UIGF v1–v3、旧版 genshin-wish-export 的
/// gacha-list JSON、以及只有时间/名字/星级的最简 JSON。导入时自动识别。
/// </summary>
public static class WishFiles
{
    public const string AppName = "原神数据分析";
    public const string AppVersion = "0.2.0";
    public const int ChinaTzMinutes = 480;

    /// <summary>一个账号的记录集合（一个文件只写一个 uid）。</summary>
    public sealed record AccountWishes(string Uid, List<WishRecord> Records, string Language = "zh-cn", string App = "");

    /// <summary>从一个文件读出的全部账号。</summary>
    public sealed record ParsedFile(string Format, string Version, List<AccountWishes> Accounts);

    public sealed class WishFileException(string message) : Exception(message);

    // ---------- 时间 ----------

    /// <summary>把 "2021-02-11 15:14:19" 按 +08:00 解释成 Unix 毫秒；也接受 ISO 8601 带时区。</summary>
    public static long ParseTime(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new WishFileException("记录缺少时间");
        var s = text.Trim();
        if (DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var iso) &&
            (s.Contains('T') || s.Contains('+') || s.EndsWith('Z')))
        {
            return iso.ToUnixTimeMilliseconds();
        }
        if (DateTime.TryParseExact(s, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var exact))
        {
            return new DateTimeOffset(exact, TimeSpan.FromMinutes(ChinaTzMinutes)).ToUnixTimeMilliseconds();
        }
        if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var loose))
        {
            return new DateTimeOffset(loose, TimeSpan.FromMinutes(ChinaTzMinutes)).ToUnixTimeMilliseconds();
        }
        throw new WishFileException($"无法识别的时间：{text}");
    }

    public static string FormatTime(long ms) =>
        DateTimeOffset.FromUnixTimeMilliseconds(ms).ToOffset(TimeSpan.FromMinutes(ChinaTzMinutes))
            .ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    // ---------- 导入 ----------

    /// <summary>识别并解析一个 JSON 文件。物品 id 缺了就用名字补（需要 <paramref name="data"/>）。</summary>
    public static ParsedFile Read(string json, GameData data)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(json);
        }
        catch (JsonException e)
        {
            throw new WishFileException($"不是合法的 JSON：{e.Message}");
        }
        if (root is null) throw new WishFileException("文件是空的");

        var parsed = root switch
        {
            JsonObject obj when obj["hk4e"] is JsonArray => ReadUigf4(obj),
            JsonObject obj when obj["info"] is JsonObject && obj["list"] is JsonArray => ReadUigfOld(obj),
            JsonObject obj when obj["result"] is JsonArray => ReadGachaList(obj),
            JsonObject obj when obj["records"] is JsonArray => ReadPlain(obj),
            JsonArray arr => ReadPlainArray(arr),
            _ => throw new WishFileException("认不出这个文件：既不是 UIGF，也不是本工具或旧版工具的导出"),
        };

        foreach (var account in parsed.Accounts)
        {
            foreach (var record in account.Records)
            {
                if (record.ItemId == 0 && record.Name.Length > 0)
                {
                    record.ItemId = data.IdOf(record.Name);
                }
            }
        }
        return parsed;
    }

    private static ParsedFile ReadUigf4(JsonObject obj)
    {
        var info = obj["info"] as JsonObject;
        var version = info?["version"]?.GetValue<string>() ?? "v4.0";
        if (!version.StartsWith("v4", StringComparison.OrdinalIgnoreCase))
        {
            throw new WishFileException($"暂不支持 UIGF {version}");
        }
        var accounts = new List<AccountWishes>();
        foreach (var node in (JsonArray)obj["hk4e"]!)
        {
            if (node is not JsonObject account) continue;
            var uid = account["uid"]?.ToString() ?? "";
            if (uid.Length == 0) continue;
            var lang = account["lang"]?.GetValue<string>() ?? "zh-cn";
            accounts.Add(new AccountWishes(uid, ReadList(account["list"] as JsonArray), lang,
                info?["export_app"]?.GetValue<string>() ?? ""));
        }
        if (accounts.Count == 0) throw new WishFileException("文件里没有原神的祈愿记录");
        return new ParsedFile("uigf", version, accounts);
    }

    private static ParsedFile ReadUigfOld(JsonObject obj)
    {
        var info = obj["info"] as JsonObject;
        var version = info?["uigf_version"]?.GetValue<string>() ?? "v2.0";
        if (version.StartsWith("v1", StringComparison.OrdinalIgnoreCase))
        {
            version = "v1.0";
        }
        var uid = info?["uid"]?.ToString() ?? "";
        var lang = info?["lang"]?.GetValue<string>() ?? "zh-cn";
        var account = new AccountWishes(uid, ReadList(obj["list"] as JsonArray), lang,
            info?["export_app"]?.GetValue<string>() ?? "");
        if (account.Records.Count == 0) throw new WishFileException("文件里没有祈愿记录");
        return new ParsedFile("uigf", version, new List<AccountWishes> { account });
    }

    /// <summary>UIGF v4 的 list：uigf_gacha_type 决定计数池，gacha_type 是接口类型（保留 400）。</summary>
    private static List<WishRecord> ReadList(JsonArray? list)
    {
        var records = new List<WishRecord>();
        if (list is null) return records;
        foreach (var node in list)
        {
            if (node is not JsonObject e) continue;
            try
            {
                var id = e["id"]?.ToString() ?? "";
                if (id.Length == 0) continue;
                var gachaType = Int(e["gacha_type"]) is var g && g != 0 ? g : Int(e["uigf_gacha_type"]);
                if (gachaType == 0) continue;
                records.Add(new WishRecord
                {
                    Id = id,
                    GachaType = gachaType,
                    ItemId = Int(e["item_id"]),
                    Rank = Int(e["rank_type"]),
                    Time = ParseTime(e["time"]?.ToString() ?? ""),
                    Name = e["name"]?.ToString() ?? "",
                });
            }
            catch (WishFileException)
            {
                // 单条坏记录跳过，不拖垮整个文件。
            }
        }
        return records;
    }

    /// <summary>旧版 genshin-wish-export 的 gacha-list-*.json：result 是 [类型, [[时间, 名字, 类型名, 星级], ...]]。</summary>
    private static ParsedFile ReadGachaList(JsonObject obj)
    {
        var uid = obj["uid"]?.ToString() ?? "";
        var records = new List<WishRecord>();
        var sequence = 0;
        foreach (var group in (JsonArray)obj["result"]!)
        {
            if (group is not JsonArray pair || pair.Count < 2) continue;
            var gachaType = Int(pair[0]);
            if (pair[1] is not JsonArray rows) continue;
            foreach (var row in rows)
            {
                if (row is not JsonArray cells || cells.Count < 4) continue;
                var time = ParseTime(cells[0]?.ToString() ?? "");
                var name = cells[1]?.ToString() ?? "";
                var kind = cells[2]?.ToString() ?? "";
                var rank = Int(cells[3]);
                // 没有记录 id：用时间和序号造一个稳定的，按毫秒排序仍正确。
                sequence++;
                var id = (time * 1000 + sequence % 1000).ToString(CultureInfo.InvariantCulture);
                records.Add(new WishRecord
                {
                    Id = id,
                    GachaType = gachaType,
                    ItemId = 0,
                    Rank = rank,
                    Time = time,
                    Name = name,
                });
            }
        }
        if (records.Count == 0) throw new WishFileException("旧版文件里没有祈愿记录");
        return new ParsedFile("gacha-list", "legacy", new List<AccountWishes> { new(uid, records) });
    }

    /// <summary>本工具的简洁格式及其变体：顶层 records 数组。</summary>
    private static ParsedFile ReadPlain(JsonObject obj)
    {
        var uid = obj["uid"]?.ToString() ?? "";
        var records = new List<WishRecord>();
        foreach (var node in (JsonArray)obj["records"]!)
        {
            if (node is not JsonObject e) continue;
            try
            {
                var id = e["id"]?.ToString() ?? "";
                var time = e["time"] is { } timeNode
                    ? (timeNode.GetValueKind() == JsonValueKind.Number ? timeNode.GetValue<long>() : ParseTime(timeNode.ToString()))
                    : 0;
                if (time == 0) continue;
                var gachaType = Int(e["gachaType"] ?? e["gacha_type"]);
                if (gachaType == 0) continue;
                if (id.Length == 0) id = (time * 1000).ToString(CultureInfo.InvariantCulture);
                records.Add(new WishRecord
                {
                    Id = id,
                    GachaType = gachaType,
                    ItemId = Int(e["itemId"] ?? e["item_id"]),
                    Rank = Int(e["rank"] ?? e["rank_type"]),
                    Time = time,
                    Name = e["name"]?.ToString() ?? "",
                });
            }
            catch
            {
                // 跳过坏记录
            }
        }
        if (records.Count == 0) throw new WishFileException("文件里没有祈愿记录");
        return new ParsedFile("plain", "1", new List<AccountWishes> { new(uid, records) });
    }

    private static ParsedFile ReadPlainArray(JsonArray arr)
    {
        var records = new List<WishRecord>();
        foreach (var node in arr)
        {
            if (node is not JsonObject e) continue;
            try
            {
                var time = e["time"]?.GetValue<long?>() ?? 0;
                if (time == 0) continue;
                var gachaType = Int(e["gachaType"] ?? e["gacha_type"]);
                if (gachaType == 0) continue;
                var id = e["id"]?.ToString();
                if (string.IsNullOrEmpty(id)) id = (time * 1000).ToString(CultureInfo.InvariantCulture);
                records.Add(new WishRecord
                {
                    Id = id,
                    GachaType = gachaType,
                    ItemId = Int(e["itemId"] ?? e["item_id"]),
                    Rank = Int(e["rank"] ?? e["rank_type"]),
                    Time = time,
                    Name = e["name"]?.ToString() ?? "",
                });
            }
            catch
            {
                // 跳过坏记录
            }
        }
        if (records.Count == 0) throw new WishFileException("文件里没有祈愿记录");
        return new ParsedFile("plain", "1", new List<AccountWishes> { new("", records) });
    }

    private static int Int(JsonNode? node)
    {
        if (node is null) return 0;
        var s = node.ToString();
        return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
    }

    // ---------- 导出 ----------

    /// <summary>UIGF v4.0。物品名按 <paramref name="chinese"/> 写；<paramref name="items"/> 提供名字与类型。</summary>
    public static string ToUigf4(string uid, IEnumerable<WishRecord> records, GameData data, bool chinese)
    {
        var list = new JsonArray();
        foreach (var r in records.OrderBy(r => r.Time).ThenBy(r => r.Id, IdComparer.Instance))
        {
            var item = data.Item(r.ItemId);
            var name = item?.DisplayName(chinese) is { Length: > 0 } n ? n : r.Name;
            var type = item is null ? "" : item.IsCharacter ? (chinese ? "角色" : "Character") : (chinese ? "武器" : "Weapon");
            list.Add(new JsonObject
            {
                ["uigf_gacha_type"] = UigfType(r.GachaType).ToString(CultureInfo.InvariantCulture),
                ["gacha_type"] = r.GachaType.ToString(CultureInfo.InvariantCulture),
                ["item_id"] = r.ItemId == 0 ? "" : r.ItemId.ToString(CultureInfo.InvariantCulture),
                ["count"] = "1",
                ["time"] = FormatTime(r.Time),
                ["name"] = name,
                ["item_type"] = type,
                ["rank_type"] = r.Rank.ToString(CultureInfo.InvariantCulture),
                ["id"] = r.Id,
            });
        }
        var root = new JsonObject
        {
            ["info"] = new JsonObject
            {
                ["export_timestamp"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                ["export_app"] = AppName,
                ["export_app_version"] = AppVersion,
                ["version"] = "v4.0",
            },
            ["hk4e"] = new JsonArray
            {
                new JsonObject
                {
                    ["uid"] = uid,
                    ["timezone"] = ChinaTzMinutes,
                    ["lang"] = chinese ? "zh-cn" : "en-us",
                    ["list"] = list,
                },
            },
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>UIGF v2.0（老工具与部分社区工具仍只认这个）。</summary>
    public static string ToUigf2(string uid, IEnumerable<WishRecord> records, GameData data, bool chinese)
    {
        var list = new JsonArray();
        foreach (var r in records.OrderBy(r => r.Time).ThenBy(r => r.Id, IdComparer.Instance))
        {
            var item = data.Item(r.ItemId);
            var name = item?.DisplayName(chinese) is { Length: > 0 } n ? n : r.Name;
            list.Add(new JsonObject
            {
                ["uigf_gacha_type"] = UigfType(r.GachaType).ToString(CultureInfo.InvariantCulture),
                ["gacha_type"] = r.GachaType.ToString(CultureInfo.InvariantCulture),
                ["item_id"] = r.ItemId == 0 ? "" : r.ItemId.ToString(CultureInfo.InvariantCulture),
                ["count"] = "1",
                ["time"] = FormatTime(r.Time),
                ["name"] = name,
                ["item_type"] = item is null ? "" : item.IsCharacter ? (chinese ? "角色" : "Character") : (chinese ? "武器" : "Weapon"),
                ["rank_type"] = r.Rank.ToString(CultureInfo.InvariantCulture),
                ["id"] = r.Id,
            });
        }
        var root = new JsonObject
        {
            ["info"] = new JsonObject
            {
                ["uid"] = uid,
                ["lang"] = chinese ? "zh-cn" : "en-us",
                ["export_time"] = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromMinutes(ChinaTzMinutes)).ToString("yyyy-MM-dd HH:mm:ss"),
                ["export_app"] = AppName,
                ["export_app_version"] = AppVersion,
                ["uigf_version"] = "v2.0",
                ["region_time_zone"] = 8,
            },
            ["list"] = list,
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>本工具的简洁 JSON：保留 64 位时间戳，便于脚本处理。</summary>
    public static string ToPlain(string uid, IEnumerable<WishRecord> records, GameData data, bool chinese)
    {
        var array = new JsonArray();
        foreach (var r in records.OrderBy(r => r.Time).ThenBy(r => r.Id, IdComparer.Instance))
        {
            array.Add(new JsonObject
            {
                ["id"] = r.Id,
                ["uid"] = uid,
                ["gachaType"] = r.GachaType,
                ["pool"] = Pools.OfType(r.GachaType)?.ToString() ?? "",
                ["itemId"] = r.ItemId,
                ["name"] = data.NameOf(r.ItemId, chinese) is { Length: > 0 } n ? n : r.Name,
                ["kind"] = data.Item(r.ItemId)?.Kind ?? "",
                ["rank"] = r.Rank,
                ["time"] = r.Time,
                ["timeText"] = FormatTime(r.Time),
            });
        }
        var root = new JsonObject
        {
            ["app"] = AppName,
            ["version"] = AppVersion,
            ["exportedAt"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            ["uid"] = uid,
            ["records"] = array,
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>UIGF 的计数池：400 记成 301。</summary>
    public static int UigfType(int gachaType) => gachaType == 400 ? 301 : gachaType;

    private sealed class IdComparer : IComparer<string>
    {
        public static readonly IdComparer Instance = new();
        public int Compare(string? a, string? b)
        {
            a ??= "";
            b ??= "";
            var byLength = a.Length.CompareTo(b.Length);
            return byLength != 0 ? byLength : string.CompareOrdinal(a, b);
        }
    }
}
