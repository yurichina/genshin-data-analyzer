// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System.Linq;
using System.Text.Json;

namespace Wish.Core;

/// <summary>给界面层用的 JSON 视图（Tauri 版通过 wishcli 子进程读取这些）。</summary>
public static class WishReports
{
    private static readonly JsonSerializerOptions Compact = new() { WriteIndented = false };

    /// <summary>账号列表：`[{uid,count,firstTime,lastTime,readAt}]`。</summary>
    public static string Accounts(WishStore store)
    {
        var list = new List<object>();
        foreach (var uid in store.ListUids())
        {
            var account = store.Load(uid);
            if (account is null) continue;
            list.Add(new
            {
                uid,
                count = account.Count,
                firstTime = account.Count > 0 ? account.Records[0].Time : 0,
                lastTime = account.Count > 0 ? account.Records[^1].Time : 0,
                readAt = account.ReadAt,
                origin = account.Origin,
            });
        }
        return JsonSerializer.Serialize(list, Compact);
    }

    /// <summary>一个账号的全部记录（时间升序）。</summary>
    public static string Records(WishStore store, string uid, GameData data)
    {
        var account = store.Load(uid) ?? throw new InvalidOperationException($"没有 uid {uid} 的数据");
        var analysis = WishAnalyzer.Analyze(account.Records, data);
        var byId = analysis.All.ToDictionary(row => row.Record.Id, row => row);
        var rows = account.Records.Select(r =>
        {
            var row = byId.GetValueOrDefault(r.Id);
            return new
            {
                id = r.Id,
                gachaType = r.GachaType,
                pool = r.Pool.ToString(),
                itemId = r.ItemId,
                name = data.NameOf(r.ItemId, true) is { Length: > 0 } n ? n : r.Name,
                kind = data.Item(r.ItemId)?.Kind ?? "",
                icon = data.Item(r.ItemId)?.Icon ?? "",
                rank = r.Rank,
                time = r.Time,
                timeText = WishFiles.FormatTime(r.Time),
                pity = row?.Pity ?? 0,
                tag = row?.Tag?.ToString().ToLowerInvariant(),
                banner = row?.Banner?.Name ?? "",
                bannerVersion = row?.Banner?.Version ?? "",
            };
        });
        return JsonSerializer.Serialize(new { uid, count = account.Count, records = rows }, Compact);
    }

    /// <summary>一个账号的池子统计、五星列表与卡池历史。</summary>
    public static string Analysis(WishStore store, string uid, GameData data)
    {
        var account = store.Load(uid) ?? throw new InvalidOperationException($"没有 uid {uid} 的数据");
        var analysis = WishAnalyzer.Analyze(account.Records, data);
        var pools = Pools.All.Select(pool =>
        {
            var s = analysis[pool];
            return new
            {
                pool = pool.ToString(),
                poolZh = pool.Zh(),
                total = s.Total,
                count5 = s.Count5,
                count4 = s.Count4,
                rate5 = s.Rate5,
                rate4 = s.Rate4,
                average5 = s.Average5,
                averageUp = s.AverageUp5,
                pity = s.Pity,
                pity4 = s.Pity4,
                hardPity = pool.HardPity(),
                pityRatio = pool.HardPity() == 0 ? 0 : (double)s.Pity / pool.HardPity(),
                guaranteed = s.Guaranteed,
                radiance = s.Radiance,
                radianceLimit = WishAnalyzer.RadianceLimit,
                lost = s.Lost5050,
                won = s.Won5050,
                radianceWins = s.RadianceWins,
                upCount = s.UpCount,
                firstTime = s.FirstTime,
                lastTime = s.LastTime,
                fives = s.Fives.OrderByDescending(f => f.Record.Time).Select(f => new
                {
                    id = f.Record.Id,
                    itemId = f.Record.ItemId,
                    name = data.NameOf(f.Record.ItemId, true) is { Length: > 0 } n ? n : f.Record.Name,
                    icon = data.Item(f.Record.ItemId)?.Icon ?? "",
                    rank = f.Record.Rank,
                    time = f.Record.Time,
                    timeText = WishFiles.FormatTime(f.Record.Time),
                    pity = f.Pity,
                    tag = f.Tag?.ToString().ToLowerInvariant(),
                    banner = f.Banner?.Name ?? "",
                    bannerVersion = f.Banner?.Version ?? "",
                }).ToList(),
                banners = WishAnalyzer.Runs(analysis, pool).Select(r => new
                {
                    name = r.Banner.Name,
                    nameEn = r.Banner.NameEn,
                    version = r.Banner.Version,
                    phase = r.Banner.Phase,
                    type = r.Banner.Type,
                    from = r.Banner.From,
                    to = r.Banner.To,
                    total = r.Total,
                    count5 = r.Count5,
                    count4 = r.Count4,
                    up = r.Banner.Up5.Select(id => data.NameOf(id, true)).Where(n => n.Length > 0).ToList(),
                    fives = r.Fives.Select(f => new
                    {
                        id = f.Record.Id,
                        itemId = f.Record.ItemId,
                        name = data.NameOf(f.Record.ItemId, true) is { Length: > 0 } n ? n : f.Record.Name,
                        icon = data.Item(f.Record.ItemId)?.Icon ?? "",
                        pity = f.Pity,
                        tag = f.Tag?.ToString().ToLowerInvariant(),
                        timeText = WishFiles.FormatTime(f.Record.Time),
                    }).ToList(),
                }).ToList(),
            };
        }).ToList();

        return JsonSerializer.Serialize(new
        {
            uid,
            count = account.Count,
            readAt = account.ReadAt,
            generatedFrom = data.Source,
            pools,
        }, Compact);
    }

    /// <summary>游戏数据：物品表与卡池（前端用来显示名字、图标）。</summary>
    public static string GameDataJson(GameData data)
    {
        return JsonSerializer.Serialize(new
        {
            source = data.Source,
            items = data.Items.Values.Select(i => new
            {
                id = i.Id,
                name = i.Name,
                nameZh = i.NameZh,
                kind = i.Kind,
                rarity = i.Rarity,
                icon = i.Icon,
            }).ToList(),
            standard = data.Standard,
            pools = Pools.All.Select(p => new { pool = p.ToString(), zh = p.Zh(), hardPity = p.HardPity() }).ToList(),
        }, Compact);
    }
}
