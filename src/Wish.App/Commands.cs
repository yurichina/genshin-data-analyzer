// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using Wish.Core;

namespace Wish.App;

/// <summary>窗口能力（文件夹选择、剪贴板等）由主窗口提供。</summary>
public interface IShell
{
    string? PickOpenJson();
    string? PickSaveJson(string suggestedName);
    string? PickFolder(string title);
    void OpenFolder(string path);
    void OpenUrl(string url);
    void Copy(string text);
}

/// <summary>界面命令：导入、导出、从游戏缓存刷新、打开目录。</summary>
public sealed partial class CommandsVm
{
    private readonly MainViewModel _vm;
    private IShell? _shell;

    public CommandsVm(MainViewModel vm)
    {
        _vm = vm;
        ImportFile = new AsyncCommand(ImportFileAsync, () => !_vm.Busy);
        ImportLegacy = new AsyncCommand(ImportLegacyAsync, () => !_vm.Busy);
        ExportFile = new AsyncCommand(ExportFileAsync, () => !_vm.Busy && _vm.Account is not null);
        RefreshFromGame = new AsyncCommand(RefreshAsync, () => !_vm.Busy);
        OpenDataFolder = new RelayCommand(() => Shell?.OpenFolder(_vm.Settings.DataDir));
        ChooseDataFolder = new AsyncCommand(ChooseDataFolderAsync, () => !_vm.Busy);
        OpenUigfSite = new RelayCommand(() => Shell?.OpenUrl("https://uigf.org"));
        CopyStatus = new RelayCommand(() => Shell?.Copy(_vm.Status));
        ClearStatus = new RelayCommand(() => _vm.Status = "就绪");
        InitArtifactCommands();
    }

    public IShell? Shell
    {
        get => _shell;
        set
        {
            _shell = value;
            _vm.ExportFormatIndex = _vm.Settings.ExportFormat;
        }
    }

    public AsyncCommand ImportFile { get; }
    public AsyncCommand ImportLegacy { get; }
    public AsyncCommand ExportFile { get; }
    public AsyncCommand RefreshFromGame { get; }
    public RelayCommand OpenDataFolder { get; }
    public AsyncCommand ChooseDataFolder { get; }
    public RelayCommand OpenUigfSite { get; }
    public RelayCommand CopyStatus { get; }
    public RelayCommand ClearStatus { get; }

    private async Task ImportFileAsync()
    {
        var path = Shell?.PickOpenJson();
        if (path is null) return;
        try
        {
            _vm.SetBusy($"正在读取 {Path.GetFileName(path)}…");
            var text = await File.ReadAllTextAsync(path).ConfigureAwait(true);
            var parsed = WishFiles.Read(text, _vm.Data);
            var origin = Path.GetFileName(path);
            _vm.MergeAccounts(parsed.Accounts, origin);
            _vm.Reload();
            _vm.ClearBusy($"导入完成：{parsed.Format} {parsed.Version}");
        }
        catch (Exception e)
        {
            _vm.ClearBusy();
            MessageBox.Show($"导入失败：{e.Message}", "原神数据分析", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>从旧版工具（genshin-wish-export）的 userData 目录一次性迁移全部 gacha-list 文件。</summary>
    private async Task ImportLegacyAsync()
    {
        var folder = Shell?.PickFolder("选择旧版「原神抽卡数据导出」的 userData 文件夹");
        if (folder is null) return;
        try
        {
            _vm.SetBusy("正在从旧版数据导入…");
            var files = Directory.EnumerateFiles(folder, "gacha-list-*.json").ToList();
            if (files.Count == 0)
            {
                _vm.ClearBusy("这个文件夹里没有 gacha-list-*.json");
                return;
            }
            var total = 0;
            foreach (var file in files)
            {
                var text = await File.ReadAllTextAsync(file).ConfigureAwait(true);
                var parsed = WishFiles.Read(text, _vm.Data);
                foreach (var account in parsed.Accounts)
                {
                    _vm.Store.Merge(account.Uid, account.Records, Path.GetFileName(file), _vm.Data);
                    total += account.Records.Count;
                }
            }
            _vm.Settings.Save();
            _vm.RefreshAccounts();
            _vm.Reload();
            _vm.ClearBusy($"旧版导入完成：{files.Count} 个文件，共 {total} 条");
        }
        catch (Exception e)
        {
            _vm.ClearBusy();
            MessageBox.Show($"旧版导入失败：{e.Message}", "原神数据分析", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async Task ExportFileAsync()
    {
        var account = _vm.Account;
        if (account is null) return;
        var format = _vm.ExportFormatIndex;
        var name = format switch
        {
            0 => $"UIGF_{account.Uid}_{DateTime.Now:yyyyMMdd}.json",
            1 => $"UIGF_v2_{account.Uid}_{DateTime.Now:yyyyMMdd}.json",
            2 => $"祈愿记录_{account.Uid}_{DateTime.Now:yyyyMMdd}.json",
            _ => $"gacha-list-{account.Uid}.json",
        };
        var path = Shell?.PickSaveJson(name);
        if (path is null) return;
        try
        {
            _vm.SetBusy("正在导出…");
            var json = format switch
            {
                0 => WishFiles.ToUigf4(account.Uid, account.Records, _vm.Data, true),
                1 => WishFiles.ToUigf2(account.Uid, account.Records, _vm.Data, true),
                2 => WishFiles.ToPlain(account.Uid, account.Records, _vm.Data, true),
                _ => ToLegacy(account, _vm.Data),
            };
            await File.WriteAllTextAsync(path, json).ConfigureAwait(true);
            _vm.Settings.ExportFormat = format;
            _vm.Settings.Save();
            _vm.ClearBusy($"已导出 {account.Count} 条 → {Path.GetFileName(path)}");
        }
        catch (Exception e)
        {
            _vm.ClearBusy();
            MessageBox.Show($"导出失败：{e.Message}", "原神数据分析", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>旧版 genshin-wish-export 能直接读的 gacha-list 格式（{uid, result:[[类型, [[时间,名字,类型,星级],…]],…]}）。</summary>
    private static string ToLegacy(AccountData account, GameData data)
    {
        var groups = new JsonArray();
        foreach (var type in new[] { 301, 302, 200, 500, 100 })
        {
            var rows = new JsonArray();
            foreach (var r in account.Records.Where(r => WishFiles.UigfType(r.GachaType) == type)
                         .OrderBy(r => r.Time).ThenBy(r => r.Id, Comparer<string>.Create(WishRecord.CompareIds)))
            {
                var item = data.Item(r.ItemId);
                var kind = item is null ? (r.Rank >= 4 ? "角色" : "武器") : item.IsCharacter ? "角色" : "武器";
                rows.Add(new JsonArray
                {
                    WishFiles.FormatTime(r.Time),
                    item?.NameZh ?? r.Name,
                    kind,
                    r.Rank.ToString(),
                    r.GachaType.ToString(),
                    r.Id,
                });
            }
            groups.Add(new JsonArray { type.ToString(), rows });
        }
        var root = new JsonObject
        {
            ["uid"] = account.Uid,
            ["lang"] = "zh-cn",
            ["time"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            ["typeMap"] = new JsonArray
            {
                new JsonArray { "301", "角色活动祈愿" },
                new JsonArray { "302", "武器活动祈愿" },
                new JsonArray { "500", "集录祈愿" },
                new JsonArray { "200", "常驻祈愿" },
                new JsonArray { "100", "新手祈愿" },
            },
            ["result"] = groups,
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
    }

    /// <summary>
    /// 从本机原神的 UI 缓存里找 authkey，然后按池读取官方接口。
    /// 缓存里可能同时留着新旧多条链接：依次尝试，全部过期再让用户刷新缓存或手动粘贴。
    /// </summary>
    private async Task RefreshAsync()
    {
        var account = _vm.Account;
        string? forcedUrl = null;
        for (var attempt = 0; attempt < 10; attempt++)
        {
            List<CacheAuthKey> candidates;
            if (forcedUrl is not null)
            {
                candidates = new List<CacheAuthKey> { new(forcedUrl, "", "手动链接", DateTime.Now) };
                forcedUrl = null;
            }
            else
            {
                _vm.SetBusy("正在查找本机原神的祈愿记录地址…");
                candidates = (await Task.Run(() => WishCache.FindCandidates(null, 4)).ConfigureAwait(true)).ToList();
                if (candidates.Count == 0)
                {
                    _vm.ClearBusy("没找到本机缓存：请先在游戏里打开「祈愿 → 历史记录」");
                    var manual = PromptLink("没找到本机缓存",
                        "没找到原神的网页缓存。请在游戏里打开「祈愿 → 历史记录」停留几秒后再试；\n" +
                        "如果还是找不到，可以把带 authkey 的祈愿历史链接粘贴到这里（留空取消）：");
                    if (manual is null) return;
                    forcedUrl = manual;
                    continue;
                }
            }

            string? lastError = null;
            var sawExpired = false;
            foreach (var candidate in candidates)
            {
                try
                {
                    var source = candidate.FilePath == "手动链接"
                        ? "手动链接"
                        : $"缓存 {candidate.Modified:MM-dd HH:mm}";
                    _vm.SetBusy($"正在读取…（{source}）");
                    var merged = await ReadAllPoolsAsync(candidate.Url, account).ConfigureAwait(true);
                    // 读到 0 条也可能是"已经是最新的"（增量读取在第一条已知记录处就停了）。
                    SaveWishes(account, merged, candidate.Url);
                    return;
                }
                catch (Exception e)
                {
                    lastError = e.Message;
                    if (IsExpired(e.Message)) sawExpired = true;
                    if (IsRateLimited(e.Message))
                    {
                        // 已被限流：继续试只会更糟，直接让用户等。
                        _vm.ClearBusy($"读取被限流：{e.Message}");
                        MessageBox.Show($"接口访问太频繁，请等 10–30 秒再点「读取最新」。\n\n{e.Message}",
                            "原神数据分析", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                }
            }

            _vm.ClearBusy($"读取失败：{lastError}");
            if (!sawExpired && lastError is not null && !lastError.Contains("没有返回记录", StringComparison.Ordinal))
            {
                MessageBox.Show($"读取失败：{lastError}", "原神数据分析", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var newest = candidates[0];
            var choice = MessageBox.Show(
                $"读取失败：{lastError}\n\n" +
                $"缓存里最新的链接：\n{newest.FilePath}\n最后写入：{newest.Modified:yyyy-MM-dd HH:mm:ss}\n\n" +
                "这些链接都已过期（共尝试 " + candidates.Count + " 条）。请回到游戏：打开「祈愿 → 历史记录」，停留几秒，让游戏写入新链接。然后：\n" +
                "· 点【是】重新扫描并读取\n" +
                "· 点【否】粘贴一条新的祈愿历史链接\n" +
                "· 点【取消】放弃",
                "authkey 已过期", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);
            if (choice == MessageBoxResult.Yes) continue;
            if (choice == MessageBoxResult.No)
            {
                var manual = PromptLink("粘贴新的祈愿历史链接", "把新的祈愿历史链接（含 authkey）粘贴到这里：");
                if (manual is null) return;
                forcedUrl = manual;
                continue;
            }
            return;
        }
        _vm.ClearBusy("多次尝试仍然过期。请确认已在游戏里打开过「祈愿 → 历史记录」后再试。");
    }

    private void SaveWishes(AccountData? account, List<WishRecord> merged, string url)
    {
        var uid = account?.Uid;
        if (uid is null)
        {
            uid = InputDialog.Show("这是第一次读取", "请输入这个账号的 UID（游戏内个人资料里可见）：", "");
            if (string.IsNullOrWhiteSpace(uid))
            {
                _vm.ClearBusy("已取消");
                return;
            }
        }
        var result = _vm.Store.Merge(uid, merged, "官方接口 " + shortUrl(url), _vm.Data);
        var saved = _vm.Store.Load(uid);
        if (saved is not null)
        {
            saved.ReadAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            _vm.Store.Save(saved);
        }
        _vm.Settings.LastUid = uid;
        _vm.Settings.Save();
        _vm.RefreshAccounts();
        _vm.Reload();
        _vm.ClearBusy(merged.Count == 0
            ? "读取完成：没有新记录（已经是最新的）"
            : $"读取完成：取回 {merged.Count} 条，新增 {result.Added} 条" +
                       (result.UnknownItems > 0 ? $"，{result.UnknownItems} 条物品无数据" : ""));
    }
    /// <summary>六个池依次读取（301/400 都读，合并时按记录 id 去重）。</summary>
    private async Task<List<WishRecord>> ReadAllPoolsAsync(string url, AccountData? account)
    {
        var types = new[] { 301, 400, 302, 500, 200, 100 };
        var merged = new List<WishRecord>();
        var knownIds = account?.Records.Select(r => r.Id).ToHashSet() ?? new HashSet<string>();
        // 旧版导入的记录没有真实 id（长度不足 19），按时间+名字+星级+池匹配。
        var knownSynthetic = account?.Records
            .Where(r => r.Id.Length < 19)
            .Select(r => $"{r.Time}|{r.Name}|{r.Rank}|{r.GachaType}")
            .ToHashSet() ?? new HashSet<string>();
        bool IsKnown(WishRecord r) => knownIds.Contains(r.Id)
            || (r.Id.Length < 19 && knownSynthetic.Contains($"{r.Time}|{r.Name}|{r.Rank}|{r.GachaType}"));
        using var client = new GachaClient(url);
        foreach (var type in types)
        {
            var earliest = account?.Records.Where(r => WishFiles.UigfType(r.GachaType) == type)
                .Select(r => (long?)r.Time).Min();
            var records = await client.ReadBannerAsync(type, earliest, CancellationToken.None,
                count => _vm.Status = $"正在读取 {Pools.OfType(type)?.Zh()}：已取 {count} 条", IsKnown)
                .ConfigureAwait(true);
            merged.AddRange(records);
            // 官方接口对频率敏感：池与池之间也停一下。
            await Task.Delay(600, CancellationToken.None).ConfigureAwait(true);
        }
        return merged;
    }

    private static bool IsRateLimited(string message) =>
        message.Contains("频繁", StringComparison.Ordinal) ||
        message.Contains("繁忙", StringComparison.Ordinal);

    private static bool IsExpired(string message) =>
        message.Contains("过期", StringComparison.Ordinal) ||
        message.Contains("authkey", StringComparison.OrdinalIgnoreCase);

    private static string? PromptLink(string title, string prompt)
    {
        var manual = InputDialog.Show(title, prompt, "");
        if (string.IsNullOrWhiteSpace(manual)) return null;
        if (!manual.Contains("getGachaLog", StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show("这个链接里没有 getGachaLog，不是祈愿历史链接。", "原神数据分析",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
        return manual.Trim();
    }
    /// <summary>把链接里的 gacha_type 换成指定池（缓存里的链接通常只有 301）。</summary>
    private static string WithType(string url, int type)
    {
        try
        {
            var uri = new Uri(url);
            var query = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Where(p => !p.StartsWith("gacha_type=", StringComparison.OrdinalIgnoreCase))
                .ToList();
            query.Add("gacha_type=" + type);
            var builder = new UriBuilder(uri) { Query = string.Join('&', query) };
            return builder.Uri.AbsoluteUri;
        }
        catch
        {
            return url;
        }
    }

    private static string shortUrl(string url)
    {
        try
        {
            var host = new Uri(url).Host;
            return host.Length > 0 ? host : "链接";
        }
        catch
        {
            return "链接";
        }
    }

    private async Task ChooseDataFolderAsync()
    {
        var folder = Shell?.PickFolder("选择数据目录");
        if (folder is null) return;
        _vm.Settings.DataDir = folder;
        _vm.Settings.Save();
        MessageBox.Show("数据目录已更改。请重启程序以使用新目录（现有数据仍留在原目录，可手动复制过去）。",
            "原神数据分析", MessageBoxButton.OK, MessageBoxImage.Information);
        await Task.CompletedTask;
    }
}
