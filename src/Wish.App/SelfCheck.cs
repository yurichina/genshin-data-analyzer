// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Wish.Core;

namespace Wish.App;

/// <summary>无界面自检：验证打包进去的数据与核心逻辑（--selftest 运行）。</summary>
public static class SelfCheck
{
    private static int _failures;

    public static bool Run()
    {
        var stopwatch = Stopwatch.StartNew();
        Console.WriteLine("原神抽卡数据导出 自检");
        var data = GameData.Load();
        Check("物品表已加载", data.Items.Count > 300, $"{data.Items.Count} 项");
        Check("卡池表已加载", data.Banners.Count > 200, $"{data.Banners.Count} 期");
        Check("神里绫华", data.IdOf("神里绫华") == 10000002);
        Check("天空之翼", data.IdOf("天空之翼") == 15501);

        // 星铁卡池表
        Check("星铁卡池表已加载", HsrBanners.Phases.Count >= 60, $"{HsrBanners.Phases.Count} 期");
        var seele = HsrBanners.ById("2003");
        Check("星铁按 gacha_id 查池", seele is { Name: "蝶立锋锷" } && seele.Up5.Contains("希儿"));
        var v45 = HsrBanners.PhaseAt(11, WishFiles.ParseTime("2026-08-30 12:00:00"));
        Check("星铁按时间归期", v45 is { Version: "4.5", Name: "晴音和鸣" },
            v45 is null ? "null" : $"{v45.Version} {v45.Name}");
        var collab = HsrBanners.ById("5001");
        Check("星铁联动池 UP", collab is not null && collab.Up5.Contains("Saber"));
        Check("星铁常驻池", HsrBanners.FixedPoolName(1) == "群星跃迁");

        // 星铁导入：UIGF v4 / 旧版数组 gacha-list
        var hsrUigf = """
        {"info":{"version":"v4.0"},"hkrpg":[{"uid":"101498771","lang":"zh-cn","region_time_zone":8,
          "list":[{"id":"1","gacha_type":"11","item_id":"1102","name":"希儿","rank_type":"5",
                   "gacha_id":"2003","time":"2023-04-26 10:00:00"}]}]}
        """;
        var hsrParsed = HsrFiles.Parse(hsrUigf);
        Check("星铁 UIGF v4 导入", hsrParsed.Uid == "101498771" && hsrParsed.Records is [{ GachaId: "2003" }]);
        var legacyHsr = """{"uid":"101498771","result":[["11",[["2023-04-26 10:00:00","希儿","角色","5"]]]]}""";
        var legacyParsed = HsrFiles.Parse(legacyHsr);
        Check("星铁旧版 gacha-list 导入",
            legacyParsed.Records is [{ GachaType: 11, Rank: 5 }]);

        // UIGF v4 往返
        var json = """
        {"info":{"version":"v4.0","export_app":"selftest","export_app_version":"1","export_timestamp":1},
         "hk4e":[{"uid":"100000001","timezone":8,"lang":"zh-cn","list":[
           {"uigf_gacha_type":"301","gacha_type":"301","item_id":"10000102","count":"1","time":"2024-09-01 10:00:00","name":"玛拉妮","item_type":"角色","rank_type":"5","id":"1000000000000000001"}]}]}
        """;
        var parsed = WishFiles.Read(json, data);
        Check("UIGF v4 解析", parsed.Format == "uigf" && parsed.Accounts[0].Records.Count == 1);
        var roundTrip = WishFiles.ToUigf4("100000001", parsed.Accounts[0].Records, data, true);
        Check("UIGF v4 往返", WishFiles.Read(roundTrip, data).Accounts[0].Records[0].Time == parsed.Accounts[0].Records[0].Time);

        // 保底与 UP 判定
        var records = new System.Collections.Generic.List<WishRecord>();
        for (var i = 1; i <= 89; i++)
        {
            records.Add(new WishRecord { Id = (1_000_000_000_000_000_000L + i).ToString(), GachaType = 301, ItemId = 15301, Rank = 3, Time = 1_725_000_000_000 + i * 1000 });
        }
        records.Add(new WishRecord { Id = "1000000000000000090", GachaType = 301, ItemId = 10000102, Rank = 5, Time = 1_725_000_090_000 });
        var stats = WishAnalyzer.Analyze(records, data)[PoolKey.Character];
        Check("第 90 抽出五星", stats.Fives.Count == 1 && stats.Fives[0].Pity == 90);
        Check("UP 判定", stats.Fives[0].Tag == FiveTag.Won);

        // 存储
        var temp = Path.Combine(Path.GetTempPath(), "wish-selftest-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var store = new WishStore(temp);
            var first = store.Merge("100000001", parsed.Accounts[0].Records, "selftest", data);
            var second = store.Merge("100000001", parsed.Accounts[0].Records, "selftest", data);
            Check("存储合并去重", first.Added == 1 && second.Added == 0);
            Check("重新读取", store.Load("100000001") is { Count: 1 });
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
        }

        var cacheDirs = WishCache.LogDirectories();
        Console.WriteLine($"  info 本机原神缓存目录：{(cacheDirs.Count == 0 ? "未找到" : string.Join("; ", cacheDirs.Take(3)))}");

        stopwatch.Stop();
        Console.WriteLine(_failures == 0
            ? $"全部通过（{stopwatch.ElapsedMilliseconds} ms）"
            : $"{_failures} 项失败");
        return _failures == 0;
    }

    private static void Check(string name, bool ok, string detail = "")
    {
        if (ok)
        {
            Console.WriteLine($"  ok   {name}");
        }
        else
        {
            _failures++;
            Console.WriteLine($"  FAIL {name} {detail}");
        }
    }
}
