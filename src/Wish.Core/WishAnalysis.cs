// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System.Globalization;

namespace Wish.Core;

/// <summary>一条祈愿记录。</summary>
/// <param name="Id">接口的记录 id，十九位，用字符串保存（超出 JS/float 安全整数）。</param>
/// <param name="GachaType">接口的 gacha_type：100/200/301/302/400/500。</param>
/// <param name="ItemId">物品 id；来源没给时为 0，靠名字补。</param>
/// <param name="Rank">星级 3/4/5。</param>
/// <param name="Time">Unix 毫秒（服务器时区换算后）。</param>
/// <param name="Name">来源写下的名字，物品表不认识时照样显示。</param>
public sealed class WishRecord
{
    public required string Id { get; init; }
    public required int GachaType { get; init; }
    public required int ItemId { get; set; }
    public required int Rank { get; init; }
    public required long Time { get; init; }
    public string Name { get; set; } = "";

    /// <summary>星铁卡池 id（原神记录为空）。</summary>
    public string GachaId { get; set; } = "";

    public PoolKey Pool => Pools.OfType(GachaType) ?? PoolKey.Standard;

    /// <summary>按 id 的十进制数值比较（长度优先，再字典序）。</summary>
    public static Comparison<WishRecord> ByIdComparison { get; } = (a, b) =>
    {
        var byLength = a.Id.Length.CompareTo(b.Id.Length);
        return byLength != 0 ? byLength : string.CompareOrdinal(a.Id, b.Id);
    };

    public static int CompareIds(string a, string b)
    {
        var byLength = a.Length.CompareTo(b.Length);
        return byLength != 0 ? byLength : string.CompareOrdinal(a, b);
    }
}

/// <summary>导入/合并的结果。</summary>
public sealed record ImportResult(
    int Added,
    int Known,
    int Skipped,
    int UnknownItems,
    int MovedToSecondBanner);

/// <summary>一条祈愿在池内的位置：第几抽、是否歪了、是否大保底。</summary>
public sealed class PullRow
{
    public required WishRecord Record { get; init; }
    public required PoolKey Pool { get; init; }
    /// <summary>四星/五星：距离该池上一个同星级（含本次）的抽数。</summary>
    public int Pity { get; set; }
    /// <summary>仅在事件池五星上有值。</summary>
    public FiveTag? Tag { get; set; }
    /// <summary>这条记录属于的具体卡池（时间 + 类型判定）。</summary>
    public Banner? Banner { get; set; }
    public string Name => Record.Name;
    public int Rarity => Record.Rank;
}

public enum FiveTag
{
    /// <summary>UP 角色：50/50 赢。</summary>
    Won,
    /// <summary>上一个五星歪了，这次是大保底。</summary>
    Guaranteed,
    /// <summary>50/50 输了：常驻五星。</summary>
    Lost,
    /// <summary>捕获明光：连歪三次后这次必中 UP。</summary>
    Radiance,
}

/// <summary>一个池的统计。</summary>
public sealed class PoolStats
{
    public required PoolKey Pool { get; init; }
    public List<PullRow> Rows { get; } = new();
    public int Total { get; set; }
    public int Count4 { get; set; }
    public int Count5 { get; set; }
    /// <summary>距上一个五星的抽数（新手池：已抽数）。</summary>
    public int Pity { get; set; }
    public int Pity4 { get; set; }
    /// <summary>下一个五星必是 UP（角色活动池的大保底）。</summary>
    public bool Guaranteed { get; set; }
    /// <summary>捕获明光计数：连续歪了几次（角色活动池）。</summary>
    public int Radiance { get; set; }
    public List<PullRow> Fives { get; } = new();
    public List<PullRow> Fours { get; } = new();
    /// <summary>五星平均抽数。</summary>
    public double? Average5 { get; set; }
    /// <summary>每个 UP 五星平均抽数。</summary>
    public double? AverageUp5 { get; set; }
    public int Lost5050 { get; set; }
    public int Won5050 { get; set; }
    public int RadianceWins { get; set; }
    public long? FirstTime { get; set; }
    public long? LastTime { get; set; }

    public double Rate4 => Total == 0 ? 0 : (double)Count4 / Total;
    public double Rate5 => Total == 0 ? 0 : (double)Count5 / Total;
    public int UpCount => Fives.Count(f => f.Tag is FiveTag.Won or FiveTag.Guaranteed or FiveTag.Radiance);
}

/// <summary>一段时间（一个卡池期）里某个池的抽数。</summary>
public sealed record BannerRun(
    Banner Banner,
    PoolKey Pool,
    int Total,
    int Count5,
    int Count4,
    IReadOnlyList<PullRow> Fives);

/// <summary>全部池的分析结果，记录按时间升序。</summary>
public sealed class WishAnalysis
{
    public required IReadOnlyList<PullRow> All { get; init; }
    public required IReadOnlyDictionary<PoolKey, PoolStats> Pools { get; init; }

    public PoolStats this[PoolKey pool] => Pools[pool];

    public bool IsEmpty => All.Count == 0;
    public long? FirstTime => All.Count == 0 ? null : All[0].Record.Time;
    public long? LastTime => All.Count == 0 ? null : All[^1].Record.Time;
}

/// <summary>把记录算成保底、50/50、捕获明光和卡池归属（对应上游项目的 domain/wishes.ts）。</summary>
public static class WishAnalyzer
{
    /// <summary>捕获明光从 5.0 开始（2024-08-28 06:00 +08:00）；更早的记录不计数。</summary>
    public static readonly long RadianceFrom =
        new DateTimeOffset(2024, 8, 28, 6, 0, 0, TimeSpan.FromHours(8)).ToUnixTimeMilliseconds();

    public const int RadianceLimit = 3;

    public static WishAnalysis Analyze(IEnumerable<WishRecord> records, GameData data)
    {
        var ordered = records
            .OrderBy(r => r.Time)
            .ThenBy(r => r.Id, Comparer<string>.Create(WishRecord.CompareIds))
            .ToList();

        var rows = new List<PullRow>(ordered.Count);
        var states = Pools.All.ToDictionary(p => p, p => new State(p));

        foreach (var record in ordered)
        {
            var pool = record.Pool;
            var state = states[pool];
            var row = new PullRow { Record = record, Pool = pool, Banner = data.BannerOf(record) };
            state.Since4++;
            state.Since5++;
            if (record.Rank == 5)
            {
                row.Pity = state.Since5;
                state.Since5 = 0;
                if (pool == PoolKey.Character)
                {
                    row.Tag = TagCharacter(record, row.Banner, data, state);
                }
                else if (pool is PoolKey.Weapon or PoolKey.Chronicled)
                {
                    row.Tag = FiveTag.Won;
                }
            }
            else if (record.Rank == 4)
            {
                row.Pity = state.Since4;
                state.Since4 = 0;
            }

            rows.Add(row);
            state.Rows.Add(row);
        }

        return new WishAnalysis
        {
            All = rows,
            Pools = Pools.All.ToDictionary(p => p, p => Summarize(states[p])),
        };
    }

    private sealed class State(PoolKey pool)
    {
        public PoolKey Pool { get; } = pool;
        public int Since4 { get; set; }
        public int Since5 { get; set; }
        public bool Guaranteed { get; set; }
        public int Radiance { get; set; }
        public int Lost { get; set; }
        public int Won { get; set; }
        public int RadianceWins { get; set; }
        public List<PullRow> Rows { get; } = new();
    }

    private static FiveTag TagCharacter(WishRecord record, Banner? banner, GameData data, State state)
    {
        // 五星是不是某个同时期角色活动池的 UP：只看这一期在开的所有角色池，
        // 这样文件把 301/400 写混了也能正确判断"歪没歪"。
        var featured = data.Banners.Any(b =>
            b.Contains(record.Time) &&
            Pools.OfType(b.Type) == PoolKey.Character &&
            b.Up5.Contains(record.ItemId));
        if (banner is not null && banner.Up5.Contains(record.ItemId)) featured = true;
        // 捕获明光：5.0 后连歪三次，接下来的一次金必是 UP（无论是否大保底）。
        var radianceActive = record.Time >= RadianceFrom && state.Radiance >= RadianceLimit;
        FiveTag tag;
        if (featured)
        {
            if (radianceActive)
            {
                tag = FiveTag.Radiance;
                state.RadianceWins++;
                state.Radiance = 0;
            }
            else if (state.Guaranteed)
            {
                tag = FiveTag.Guaranteed;
                state.Won++;
            }
            else
            {
                tag = FiveTag.Won;
                state.Won++;
            }
            state.Guaranteed = false;
        }
        else
        {
            // 不是 UP：歪了（常驻五星，或物品表没跟上的五星），下一个必是 UP。
            tag = FiveTag.Lost;
            state.Lost++;
            state.Guaranteed = true;
            // 已经连歪三次后不再累计（否则会一直停在判断阈值附近），等必中的那次把计数清零。
            if (state.Radiance < RadianceLimit)
            {
                state.Radiance++;
            }
        }
        return tag;
    }

    private static PoolStats Summarize(State state)
    {
        var stats = new PoolStats
        {
            Pool = state.Pool,
            Total = state.Rows.Count,
            Pity = state.Since5,
            Pity4 = state.Since4,
            Guaranteed = state.Guaranteed,
            Radiance = state.Radiance,
            Lost5050 = state.Lost,
            Won5050 = state.Won,
            RadianceWins = state.RadianceWins,
        };
        foreach (var row in state.Rows)
        {
            stats.Rows.Add(row);
            if (row.Rarity == 5) stats.Fives.Add(row);
            if (row.Rarity == 4) stats.Fours.Add(row);
        }
        stats.Count5 = stats.Fives.Count;
        stats.Count4 = stats.Fours.Count;
        if (stats.Fives.Count > 0)
        {
            stats.Average5 = stats.Fives.Average(f => (double)f.Pity);
            var up = stats.Fives.Count(f => f.Tag is FiveTag.Won or FiveTag.Guaranteed or FiveTag.Radiance);
            if (up > 0) stats.AverageUp5 = stats.Total / (double)up;
        }
        if (stats.Rows.Count > 0)
        {
            stats.FirstTime = stats.Rows[0].Record.Time;
            stats.LastTime = stats.Rows[^1].Record.Time;
        }
        return stats;
    }

    /// <summary>按卡池期分段：同一期（版本+期数+类型+名字）的记录合并。</summary>
    public static IReadOnlyList<BannerRun> Runs(WishAnalysis analysis, PoolKey pool)
    {
        var stats = analysis[pool];
        var byBanner = new Dictionary<string, (Banner Banner, List<PullRow> Rows)>();
        foreach (var row in stats.Rows)
        {
            var banner = row.Banner;
            if (banner is null) continue;
            var key = $"{banner.Version}|{banner.Phase}|{banner.Type}|{banner.Name}";
            if (!byBanner.TryGetValue(key, out var entry))
            {
                entry = (banner, new List<PullRow>());
                byBanner[key] = entry;
            }
            entry.Rows.Add(row);
        }
        return byBanner.Values
            .Select(e => new BannerRun(
                e.Banner,
                pool,
                e.Rows.Count,
                e.Rows.Count(r => r.Rarity == 5),
                e.Rows.Count(r => r.Rarity == 4),
                e.Rows.Where(r => r.Rarity == 5).ToList()))
            .OrderByDescending(r => r.Banner.From)
            .ToList();
    }

    /// <summary>把时间戳写成 "2024-08-28 06:00:00"（+08:00）。</summary>
    public static string FormatTime(long ms) =>
        DateTimeOffset.FromUnixTimeMilliseconds(ms).ToOffset(TimeSpan.FromHours(8))
            .ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
}
