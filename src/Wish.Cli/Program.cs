// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System.Globalization;
using System.Text.Json;
using Wish.Core;

// 无界面核心：WPF 版与 Tauri 版共用。
// 用法：
//   wishcli selftest
//   wishcli accounts [数据目录]
//   wishcli records <uid> [数据目录]
//   wishcli analysis <uid> [数据目录]
//   wishcli gamedata
//   wishcli import <文件> [数据目录]
//   wishcli export <uid> <输出.json> [格式 v4|v2|plain|legacy] [数据目录]
//   wishcli refresh <uid> [数据目录]
//   wishcli stats <uid> [数据目录]

var mode = args.Length > 0 ? args[0] : "selftest";
var defaultDataDir = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "原神抽卡数据导出", "data");
var data = GameData.Load();

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 2;
}

string ArgOr(int index, string fallback) => args.Length > index ? args[index] : fallback;

// 数据目录总是最后一个参数（Tauri 版由 Rust 侧追加，命令行用户可以省略）。
var dataDir = args.Length > 1 && Directory.Exists(args[^1]) && !args[^1].EndsWith(".json", StringComparison.OrdinalIgnoreCase)
    ? args[^1]
    : defaultDataDir;

WishStore Store() => new(dataDir);

switch (mode)
{
    case "selftest":
        return SelfTest.Run();

    case "parsepage":
    {
        // 自测用：直接用一段接口响应验证解析（不联网）。
        if (args.Length < 2) return Fail("用法：wishcli parsepage <json文件>");
        var text = File.ReadAllText(args[1]);
        var records = GachaClient.ParsePage(text, out var retcode, out var message, out var nextEndId);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            retcode,
            message,
            nextEndId,
            count = records.Count,
            first = records.FirstOrDefault() is { } r ? new { r.Id, r.GachaType, r.ItemId, r.Rank, r.Time, r.Name } : null,
        }));
        return 0;
    }
    case "good":
    {
        // 导入 GOOD/Leyline 文件并保存到数据目录，打印评分分布。
        if (args.Length < 2) return Fail("用法：wishcli good <文件> [数据目录]");
        var text = File.ReadAllText(args[1]);
        var good = GoodArtifacts.Parse(text, args[1]);
        var store2 = new ArtifactStore(Path.Combine(dataDir, "good"));
        store2.Save(good.Uid.Length > 0 ? good.Uid : "unknown", text);
        var game = GameData.Load();
        var rows = good.Artifacts.Select(a => (A: a, S: ArtifactScoring.Score(a, ArtifactArchetype.Dps))).ToList();
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            uid = good.Uid,
            count = rows.Count,
            equipped = rows.Count(r => r.A.Location.Length > 0),
            avgPercent = rows.Average(r => r.S.Percent),
            gradeS = rows.Count(r => r.S.Grade == "S"),
            gradeA = rows.Count(r => r.S.Grade == "A"),
            gradeB = rows.Count(r => r.S.Grade == "B"),
            top = rows.OrderByDescending(r => r.S.Percent).Take(3).Select(r => new
            {
                set = r.A.SetKey,
                slot = r.A.SlotKey,
                main = r.A.MainStatKey,
                cv = r.S.CritValue,
                percent = r.S.Percent,
                grade = r.S.Grade,
                character = r.A.Location,
            }),
        }));
        return 0;
    }

    case "hsr-fetch":
    {
        var candidates = HsrWishCache.FindCandidates();
        if (candidates.Count == 0) { Console.WriteLine("no cache"); return 3; }
        Console.WriteLine($"candidates={candidates.Count} file={candidates[0].FilePath} at={candidates[0].Modified}");
        using var client = new HsrGachaClient(candidates[0].Url);
        var got = await client.ReadAsync("11", null, CancellationToken.None);
        Console.WriteLine($"pool11={got.Count} first={got.FirstOrDefault()?.Name} last={got.LastOrDefault()?.Name}");
        return 0;
    }

    case "hsr-data":
    {
        // 解析星铁账号导出（GOOD / HSR-Scanner）并输出统计。
        if (args.Length < 2) return Fail("用法：wishcli hsr-data <文件.json>");
        var text = File.ReadAllText(args[1]);
        var parsed = HsrAccountParser.Parse(text);
        var hsrGame = HsrGameData.Load();
        foreach (var c in parsed.Characters) { c.Name = hsrGame.CharacterName(c.Key); }
        foreach (var lc in parsed.LightCones) { lc.Name = hsrGame.LightConeName(lc.Key); }
        foreach (var relic in parsed.Relics) { relic.SetName = hsrGame.RelicSetName(relic.SetKey); }
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            ok = true,
            uid = parsed.Uid,
            characters = parsed.Characters.Count,
            lightCones = parsed.LightCones.Count,
            relics = parsed.Relics.Count,
            firstCharacter = parsed.Characters.FirstOrDefault()?.Name,
            firstLightCone = parsed.LightCones.FirstOrDefault()?.Name,
            firstRelic = parsed.Relics.FirstOrDefault() is { } r ? $"{r.SetName} {r.SlotName} {r.MainStatKey}" : null,
        }, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }
    case "hsr":
    {
        // 解析星穹铁道导出的跃迁 JSON 并输出每池统计。
        if (args.Length < 2) return Fail("用法：wishcli hsr <gacha-list.json>");
        var account = HsrFiles.Parse(File.ReadAllText(args[1]));
        var stats = HsrAnalysis.Analyze(account.Records);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            ok = true,
            uid = account.Uid,
            region = account.Region,
            records = account.Records.Count,
            pools = stats.Select(p => new
            {
                p.Type,
                p.Name,
                p.Total,
                five = p.FiveCount,
                four = p.FourCount,
                p.Pity,
                p.HardPity,
                average = Math.Round(p.Average, 1),
                fiveStars = p.FiveStars.Select(r => new { r.Name, time = WishAnalyzer.FormatTime(r.Time), pity = 0 }),
            }),
        }, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }
    case "refresh":
    {
        // 从本机缓存取候选 authkey，逐个尝试，直到有一条能用。
        if (args.Length < 2) return Fail("用法：wishcli refresh <uid> [数据目录]");
        var uid = args[1];
        var store = Store();
        var account = store.Load(uid);
        var candidates = WishCache.FindCandidates(null, 4);
        if (candidates.Count == 0)
        {
            Console.WriteLine(JsonSerializer.Serialize(new { ok = false, error = "没找到本机原神的祈愿历史链接，请先在游戏里打开「祈愿 → 历史记录」" }));
            return 3;
        }
        var types = new[] { 301, 400, 302, 500, 200, 100 };
        var knownIds = account?.Records.Select(r => r.Id).ToHashSet() ?? new HashSet<string>();
        var errors = new List<string>();
        foreach (var candidate in candidates)
        {
            var merged = new List<WishRecord>();
            try
            {
                using var client = new GachaClient(candidate.Url);
                foreach (var type in types)
                {
                    var earliest = account?.Records.Where(r => WishFiles.UigfType(r.GachaType) == type)
                        .Select(r => (long?)r.Time).Min();
                    merged.AddRange(await client.ReadBannerAsync(type, earliest, CancellationToken.None));
                    await Task.Delay(900, CancellationToken.None);
                }
            }
            catch (Exception e)
            {
                errors.Add($"{candidate.Modified:MM-dd HH:mm}：{e.Message}");
                if (e.Message.Contains("频繁", StringComparison.Ordinal) || e.Message.Contains("繁忙", StringComparison.Ordinal)) break;
                continue;
            }
            if (merged.Count == 0) { errors.Add("接口没有返回记录"); continue; }
            var result = store.Merge(uid, merged, "官方接口 " + candidate.FilePath, data);
            var saved = store.Load(uid);
            if (saved is not null)
            {
                saved.ReadAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                store.Save(saved);
            }
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                ok = true,
                fetched = merged.Count,
                added = result.Added,
                known = result.Known,
                used = candidate.FilePath,
                modified = candidate.Modified,
            }));
            return 0;
        }
        Console.WriteLine(JsonSerializer.Serialize(new { ok = false, tried = candidates.Count, errors }));
        return 4;
    }
    case "stats":
    {
        if (args.Length < 2) return Fail("用法：wishcli stats <uid> [数据目录]");
        var account = Store().Load(args[1]) ?? throw new InvalidOperationException($"没有 uid {args[1]} 的数据");
        var analysis = WishAnalyzer.Analyze(account.Records, data);
        foreach (var pool in Pools.All)
        {
            var s = analysis[pool];
            Console.WriteLine($"{pool.Zh()}: 共{s.Total}抽 五星{s.Count5} 四星{s.Count4} 平均{s.Average5:F1} 歪{s.Lost5050} 赢{s.Won5050} 明光{s.RadianceWins} 垫{s.Pity} 明光计数{s.Radiance} 大保底{(s.Guaranteed ? "是" : "否")}");
        }
        foreach (var f in analysis.All.Where(r => r.Rarity == 5).OrderByDescending(r => r.Record.Time).Take(10))
        {
            Console.WriteLine($"  {WishFiles.FormatTime(f.Record.Time)} {data.NameOf(f.Record.ItemId, true)} 第{f.Pity}抽 {f.Tag} {f.Banner?.Version} {f.Banner?.Name}");
        }
        return 0;
    }

    default:
        return Fail("未知命令：" + mode);
}

internal static class SelfTest
{
    public static int Run()
    {
        var failures = 0;
        void Check(string name, bool ok, string detail = "")
        {
            if (ok)
            {
                Console.WriteLine($"  ok   {name}");
            }
            else
            {
                failures++;
                Console.WriteLine($"  FAIL {name} {detail}");
            }
        }

        Console.WriteLine("== 游戏数据 ==");
        var data = GameData.Load();
        Check("物品表非空", data.Items.Count > 300, $"items={data.Items.Count}");
        Check("卡池表非空", data.Banners.Count > 200, $"banners={data.Banners.Count}");
        Check("神里绫华在表内", data.IdOf("神里绫华") == 10000002);
        Check("天空之翼在表内", data.IdOf("天空之翼") == 15501);
        Check("常驻含迪卢克", data.Standard.Contains(10000016));

        Console.WriteLine("== UIGF v4 往返 ==");
        var v4 = """
        {
          "info": {"export_timestamp": 1700000000, "export_app": "test", "export_app_version": "1", "version": "v4.0"},
          "hk4e": [{
            "uid": "100000001", "timezone": 8, "lang": "zh-cn",
            "list": [
              {"uigf_gacha_type":"301","gacha_type":"301","item_id":"10000002","count":"1","time":"2021-02-11 15:14:19","name":"神里绫华","item_type":"角色","rank_type":"5","id":"1700000000000000001"},
              {"uigf_gacha_type":"301","gacha_type":"301","item_id":"15501","count":"1","time":"2021-02-12 12:01:24","name":"天空之翼","item_type":"武器","rank_type":"5","id":"1700000000000000002"},
              {"uigf_gacha_type":"302","gacha_type":"302","item_id":"","count":"1","time":"2021-02-12 12:02:24","name":"鸦羽弓","item_type":"武器","rank_type":"3","id":"1700000000000000003"}
            ]
          }]
        }
        """;
        var parsed = WishFiles.Read(v4, data);
        Check("识别为 uigf v4.0", parsed.Format == "uigf" && parsed.Version == "v4.0");
        Check("一个账号", parsed.Accounts.Count == 1);
        Check("三条记录", parsed.Accounts[0].Records.Count == 3);
        Check("名字补全 itemId", parsed.Accounts[0].Records[2].ItemId == 15301, $"id={parsed.Accounts[0].Records[2].ItemId}");
        var roundTrip = WishFiles.ToUigf4("100000001", parsed.Accounts[0].Records, data, true);
        var again = WishFiles.Read(roundTrip, data);
        Check("导出可再导入", again.Accounts[0].Records.Count == 3);
        Check("时间无漂移", again.Accounts[0].Records[0].Time == parsed.Accounts[0].Records[0].Time);
        Check("400 池保留", WishFiles.ToUigf4("1", new[]
        {
            new WishRecord { Id = "1", GachaType = 400, ItemId = 10000002, Rank = 5, Time = 1 },
        }, data, true).Contains("\"gacha_type\": \"400\""));

        Console.WriteLine("== UIGF v2 / 旧格式 ==");
        var v2 = """
        {"info":{"uid":"123","lang":"zh-cn","uigf_version":"v2.0","export_app":"old"},"list":[
          {"uigf_gacha_type":"301","gacha_type":"301","item_id":"10000002","time":"2022-01-01 00:00:00","name":"神里绫华","item_type":"角色","rank_type":"5","id":"100"}
        ]}
        """;
        Check("识别 UIGF v2", WishFiles.Read(v2, data).Version == "v2.0");

        var legacy = """
        {"uid":"100000001","typeMap":[["301","角色活动祈愿"]],"result":[["301",[
          ["2021-02-11 15:14:19","神里绫华","角色",5],
          ["2021-02-12 12:01:24","鸦羽弓","武器",3]
        ]]]}
        """;
        var legacyParsed = WishFiles.Read(legacy, data);
        Check("识别旧版 gacha-list", legacyParsed.Format == "gacha-list" && legacyParsed.Accounts[0].Records.Count == 2);
        Check("旧版按名字补 id", legacyParsed.Accounts[0].Records[0].ItemId == 10000002);

        Console.WriteLine("== 保底 / 50-50 / 捕获明光 ==");
        var records = new List<WishRecord>();
        long t = new DateTimeOffset(2024, 9, 1, 0, 0, 0, TimeSpan.FromHours(8)).ToUnixTimeMilliseconds();
        for (var i = 1; i <= 89; i++)
        {
            records.Add(new WishRecord { Id = (1000000000000000000 + i).ToString(CultureInfo.InvariantCulture), GachaType = 301, ItemId = 15301, Rank = 3, Time = t + i * 1000 });
        }
        records.Add(new WishRecord { Id = "1000000000000000090", GachaType = 301, ItemId = 10000102, Rank = 5, Time = t + 90_000 });
        var character = WishAnalyzer.Analyze(records, data)[PoolKey.Character];
        Check("五星在第 90 抽", character.Fives.Count == 1 && character.Fives[0].Pity == 90, $"pity={character.Fives[0].Pity}");
        Check("UP 五星标记为 Won", character.Fives[0].Tag == FiveTag.Won, $"{character.Fives[0].Tag}");
        Check("当前垫抽 0", character.Pity == 0);
        Check("未大保底", !character.Guaranteed);

        records.Add(new WishRecord { Id = "1000000000000000091", GachaType = 301, ItemId = 10000016, Rank = 5, Time = t + 91_000 });
        var c2 = WishAnalyzer.Analyze(records, data)[PoolKey.Character];
        Check("常驻五星标记为 Lost", c2.Fives[1].Tag == FiveTag.Lost, $"{c2.Fives[1].Tag}");
        Check("歪后进入大保底", c2.Guaranteed);

        Console.WriteLine("== 存储合并 ==");
        var temp = Path.Combine(Path.GetTempPath(), "wish-selftest-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var store = new WishStore(temp);
            var first = store.Merge("100000001", parsed.Accounts[0].Records, "selftest", data);
            Check("首次导入 3 条", first.Added == 3, $"{first.Added}");
            var second = store.Merge("100000001", parsed.Accounts[0].Records, "selftest", data);
            Check("重复导入不重复", second.Added == 0 && second.Known == 3);
            Check("重新读出 3 条", store.Load("100000001") is { Count: 3 });
            Check("备份已生成", Directory.EnumerateFiles(store.BackupDir).Any());
            Check("JSON 视图可序列化", WishReports.Analysis(store, "100000001", data).Length > 100);
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
        }

        Console.WriteLine(failures == 0 ? "\n全部通过" : $"\n{failures} 项失败");
        return failures == 0 ? 0 : 1;
    }
}
