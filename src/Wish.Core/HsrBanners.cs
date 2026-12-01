// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System.Text.Json;

namespace Wish.Core;

/// <summary>一个具体的跃迁池子（gacha_id）对应的名字与 UP 五星。</summary>
public sealed record HsrBannerInfo(string GachaId, string Name, int GachaType, IReadOnlyList<string> Up5);

/// <summary>一个版本半场（一期卡池）的时间窗口与 UP 名单。</summary>
public sealed record HsrBannerPhase(
    string Key,
    string Version,
    string Half,
    int Type,
    string Name,
    long From,
    long To,
    IReadOnlyList<string> Char5,
    IReadOnlyList<string> Weapon5)
{
    /// <summary>"4.5 上半 · 晴音和鸣"。</summary>
    public string Title => string.IsNullOrEmpty(Half) ? $"{Version} · {Name}" : $"{Version} {Half} · {Name}";

    /// <summary>"4.5 上半"。</summary>
    public string VersionTitle => string.IsNullOrEmpty(Half) ? Version : $"{Version} {Half}";

    public bool IsCollab => Type is 21 or 22;

    public bool Contains(long time) => From <= time && time <= To;
}

/// <summary>
/// 内嵌的星铁卡池表（由 tools/gen_hsr_banners.py 生成）：
/// 按 gacha_id 查具体池名/UP，以及按时间窗口把没有 gacha_id 的旧记录归到某一期。
/// </summary>
public static class HsrBanners
{
    private sealed class Data
    {
        public List<HsrBannerPhase> Phases { get; } = new();
        public Dictionary<string, HsrBannerInfo> ById { get; } = new(StringComparer.Ordinal);
    }

    private static readonly Lazy<Data> Cache = new(Load);

    public static IReadOnlyList<HsrBannerPhase> Phases => Cache.Value.Phases;

    /// <summary>按 gacha_id 查卡池；查不到返回 null。</summary>
    public static HsrBannerInfo? ById(string? gachaId)
    {
        if (string.IsNullOrWhiteSpace(gachaId)) return null;
        return Cache.Value.ById.GetValueOrDefault(gachaId!.Trim());
    }

    /// <summary>
    /// 按时间找当期卡池：普通池匹配非联动条目，联动池（21/22）匹配同类型条目；
    /// 时间重叠时取开始得最晚的一期（联动池会长期挂着）。
    /// </summary>
    public static HsrBannerPhase? PhaseAt(int gachaType, long time)
    {
        if (gachaType is 1 or 2) return null;   // 常驻/新手池长期开放，没有"期"
        var collab = gachaType is 21 or 22;
        HsrBannerPhase? best = null;
        foreach (var phase in Phases)
        {
            if (collab ? phase.Type != gachaType : phase.Type != 0) continue;
            if (!phase.Contains(time)) continue;
            if (best is null || phase.From > best.From) best = phase;
        }
        return best;
    }

    /// <summary>常驻/新手池没有"期"的概念，返回固定名字。</summary>
    public static string? FixedPoolName(int gachaType) => gachaType switch
    {
        1 => "群星跃迁",
        2 => "始发跃迁",
        _ => null,
    };

    private static Data Load()
    {
        var data = new Data();
        using var stream = typeof(HsrBanners).Assembly.GetManifestResourceStream("Wish.Core.hsr-banners.json")
            ?? throw new InvalidOperationException("内嵌的 hsr-banners.json 缺失");
        using var doc = JsonDocument.Parse(stream);
        var root = doc.RootElement;

        foreach (var e in root.GetProperty("phases").EnumerateArray())
        {
            data.Phases.Add(new HsrBannerPhase(
                e.GetProperty("key").GetString() ?? "",
                e.GetProperty("version").GetString() ?? "",
                e.GetProperty("half").GetString() ?? "",
                e.TryGetProperty("type", out var t) ? t.GetInt32() : 0,
                e.GetProperty("name").GetString() ?? "",
                e.GetProperty("from").GetInt64(),
                e.GetProperty("to").GetInt64(),
                ReadStrings(e, "char5"),
                ReadStrings(e, "weapon5")));
        }
        data.Phases.Sort((a, b) => a.From.CompareTo(b.From));

        foreach (var prop in root.GetProperty("banners").EnumerateObject())
        {
            var e = prop.Value;
            data.ById[prop.Name] = new HsrBannerInfo(
                prop.Name,
                e.GetProperty("name").GetString() ?? "",
                e.TryGetProperty("type", out var t) ? t.GetInt32() : 0,
                ReadStrings(e, "up"));
        }
        return data;
    }

    private static IReadOnlyList<string> ReadStrings(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var array) || array.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<string>();
        }
        return array.EnumerateArray()
            .Select(x => x.GetString() ?? "")
            .Where(x => x.Length > 0)
            .ToList();
    }
}
