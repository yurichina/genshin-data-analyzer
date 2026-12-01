// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using Wish.Core;

namespace Wish.App;

public sealed class RelayCommand : ICommand
{
    private readonly Action _execute;
    private readonly Func<bool>? _canExecute;

    public RelayCommand(Action execute, Func<bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public bool CanExecute(object? parameter) => _canExecute?.Invoke() ?? true;
    public void Execute(object? parameter) => _execute();
    public event EventHandler? CanExecuteChanged;
    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

public sealed class AsyncCommand : ICommand
{
    private readonly Func<Task> _execute;
    private readonly Func<bool>? _canExecute;
    private bool _running;

    public AsyncCommand(Func<Task> execute, Func<bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public bool CanExecute(object? parameter) => !_running && (_canExecute?.Invoke() ?? true);

    public async void Execute(object? parameter)
    {
        if (_running) return;
        _running = true;
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        try
        {
            await _execute();
        }
        finally
        {
            _running = false;
            CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? CanExecuteChanged;
}

/// <summary>一条记录在界面上的样子。</summary>
public sealed class PullVm
{
    public PullVm(PullRow row, GameData data)
    {
        Row = row;
        var item = data.Item(row.Record.ItemId);
        Name = !string.IsNullOrEmpty(item?.NameZh) ? item.NameZh : row.Record.Name;
        IconName = item?.Icon ?? "";
        Rarity = row.Rarity;
        Time = WishFiles.FormatTime(row.Record.Time);
        Pity = row.Pity;
        Tag = row.Tag;
        var banner = row.Banner;
        BannerText = banner is null ? "" : $"{banner.Version} {banner.Name}";
        PoolText = Pools.OfType(row.Record.GachaType)?.Zh() ?? "";
        IsFour = row.Rarity == 4;
        IsFive = row.Rarity == 5;
        ItemType = item is null ? "" : item.IsCharacter ? "角色" : "武器";
    }

    public PullRow Row { get; }
    public string Name { get; }
    public string IconName { get; }
    public int Rarity { get; }
    public string Time { get; }
    public int Pity { get; }
    public FiveTag? Tag { get; }
    public string BannerText { get; }
    public string PoolText { get; }
    public string ItemType { get; }
    public bool IsFour { get; }
    public bool IsFive { get; }
    public string Stars => new string('★', Math.Clamp(Rarity, 0, 5));
    public string TagText => Tag switch
    {
        FiveTag.Won => "UP",
        FiveTag.Guaranteed => "大保底",
        FiveTag.Lost => "歪了",
        FiveTag.Radiance => "明光",
        _ => "",
    };
    public string PityText => Rarity >= 4 ? Pity.ToString() : "";
}

/// <summary>五星出货分布在"第几抽"的柱状图数据。</summary>
public sealed class PityBinVm
{
    public PityBinVm(int from, int to, int count, int max)
    {
        Label = $"{from}";
        FullLabel = $"{from}-{to}";
        Count = count;
        Ratio = max == 0 ? 0 : (double)count / max;
    }

    public string Label { get; }
    public string FullLabel { get; }
    public int Count { get; }
    public double Ratio { get; }
    public string CountText => Count == 0 ? "" : Count.ToString();
}

/// <summary>一个卡池期的汇总。</summary>
public sealed class BannerGroupVm
{
    public BannerGroupVm(BannerRun run, GameData data, IconService icons)
    {
        Banner = run.Banner;
        Title = $"{run.Banner.Version}  {run.Banner.Name}";
        Range = $"{WishFiles.FormatTime(run.Banner.From)[..10]} ~ {WishFiles.FormatTime(run.Banner.To)[..10]}";
        Total = run.Total;
        Count5 = run.Count5;
        Count4 = run.Count4;
        Summary = $"{run.Total} 抽 · 五星 {run.Count5} · 四星 {run.Count4}";
        Fives = run.Fives.Select(f => new PullVm(f, data)).ToList();
        Up = run.Banner.Up5.Select(id => data.Item(id)).Where(i => i is not null)
            .Select(i => $"{i!.NameZh}").Distinct().ToList();
        UpText = Up.Count == 0 ? "" : "UP：" + string.Join(" / ", Up);
        HasFives = Fives.Count > 0;
    }

    public Banner Banner { get; }
    public string Title { get; }
    public string Range { get; }
    public int Total { get; }
    public int Count5 { get; }
    public int Count4 { get; }
    public string Summary { get; }
    public IReadOnlyList<PullVm> Fives { get; }
    public IReadOnlyList<string> Up { get; }
    public string UpText { get; }
    public bool HasFives { get; }
}

/// <summary>账号下拉项：原神 / 崩铁共用。</summary>
public sealed record AccountVm(string Game, string Uid, int Count)
{
    public string GameName => Game == "hsr" ? "崩铁" : "原神";
    public string Key => $"{Game}:{Uid}";
    public string Display => $"{GameName} {Uid} · {Count} 条";
    public string DisplayShort => $"{Uid} · {Count} 条";
}

public enum Page
{
    Records,
    Analysis,
    Banners,
    Guide,
    Characters,
    Weapons,
    HsrRecords,
    HsrAnalysis,
    HsrHistory,
    Artifacts,
}

public sealed partial class MainViewModel : INotifyPropertyChanged
{
    private readonly GameData _data;
    private readonly WishStore _store;
    private readonly Settings _settings;
    private string? _selectedUid;
    private AccountVm? _selectedGenshinAccount;
    private AccountVm? _selectedHsrAccount;
    private AccountData? _account;
    private WishAnalysis? _analysis;
    private PoolKey _pool = PoolKey.Character;
    private Page _page = Page.Records;
    private string _status = "就绪";
    private bool _busy;
    private string _search = "";
    private int _exportFormatIndex;
    private string _poolFilter = "全部";
    private IReadOnlyList<PullVm> _allRows = Array.Empty<PullVm>();

    public MainViewModel()
    {
        _data = GameData.Load();
        _settings = Settings.Load();
        _store = new WishStore(_settings.DataDir);
        Icons = new IconService(AppPaths.IconCacheDir, allowNetwork: true);
        Rows = new ListCollectionView(new List<PullVm>());
        Rows.Filter = FilterRow;
        Commands = new CommandsVm(this);
        PoolOptions = Pools.All.Select(p => p.Zh()).ToList();
        ExportFormats = new[] { "UIGF v4.0（推荐）", "UIGF v2.0（老工具兼容）", "简洁 JSON", "旧版 gacha-list JSON" };
        RefreshAccounts();
        if (_settings.LastAccount.StartsWith("hsr:", StringComparison.Ordinal)) Page = Page.HsrRecords;
        InitArtifacts();
        Status = AppPaths.IsPortable
            ? $"数据目录：{AppPaths.DataDir}（便携）"
            : $"数据目录：{AppPaths.DataDir}";
    }

    public IconService Icons { get; }
    public CommandsVm Commands { get; }
    public GameData Data => _data;
    public string AppTitle => "原神数据分析";
    public string VersionText => $"v{WishFiles.AppVersion} · 数据 {_data.Source.Split('@')[0].Split('/').Last()}";
    public IReadOnlyList<string> ExportFormats { get; }
    public IReadOnlyList<string> PoolOptions { get; }

    /// <summary>原神账号（下拉框在「页面」上方）。</summary>
    public ObservableCollection<AccountVm> GenshinAccounts { get; } = new();

    /// <summary>星铁账号（下拉框在「崩坏：星穹铁道」上方）。</summary>
    public ObservableCollection<AccountVm> HsrAccounts { get; } = new();

    public bool HasHsrAccount => HsrAccounts.Count > 0;

    public ListCollectionView Rows { get; private set; }

    /// <summary>原神账号下拉框选中项。</summary>
    public AccountVm? SelectedGenshinAccount
    {
        get => _selectedGenshinAccount;
        set
        {
            if (ReferenceEquals(value, _selectedGenshinAccount)) return;
            _selectedGenshinAccount = value;
            OnPropertyChanged();
            if (value is null) return;
            _selectedUid = value.Uid;
            _settings.LastUid = value.Uid;
            _settings.LastAccount = value.Key;
            _settings.Save();
            LoadAccount();
            if (IsHsr) Page = Page.Records;
        }
    }

    /// <summary>星铁账号下拉框选中项；选中后切到星铁卡池记录页。</summary>
    public AccountVm? SelectedHsrAccount
    {
        get => _selectedHsrAccount;
        set
        {
            if (ReferenceEquals(value, _selectedHsrAccount)) return;
            _selectedHsrAccount = value;
            OnPropertyChanged();
            if (value is null) return;
            _settings.LastHsrUid = value.Uid;
            _settings.LastAccount = value.Key;
            _settings.Save();
            Page = Page.HsrRecords;
            HsrAccountSelected?.Invoke(value.Uid);
        }
    }

    /// <summary>选中崩铁账号时通知主窗口刷新星铁页面。</summary>
    public event Action<string>? HsrAccountSelected;

    public bool HasAccount => _account is not null;
    public bool IsEmpty => _account is null || _account.Count == 0;

    public string AccountTitle => _account is null ? "尚未导入记录" : $"UID {_account.Uid}";
    public string AccountSubtitle => _account is null
        ? "导入 JSON 或从官方接口读取"
        : $"{_account.Count} 条记录 · {WishFiles.FormatTime(_account.Records[0].Time)[..10]} 起 · 上次读取 {(_account.ReadAt is { } at ? WishFiles.FormatTime(at) : "从未")}";
    public string SourceText => _analysis is null || _analysis.IsEmpty
        ? ""
        : $"全部记录 {_analysis.All.Count} 条 · 五星 {_analysis.All.Count(r => r.Rarity == 5)} · 四星 {_analysis.All.Count(r => r.Rarity == 4)}";

    public Page Page
    {
        get => _page;
        set
        {
            _page = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsRecords));
            OnPropertyChanged(nameof(IsAnalysis));
            OnPropertyChanged(nameof(IsBanners));
            OnPropertyChanged(nameof(IsGuide));
            OnPropertyChanged(nameof(IsArtifacts));
            OnPropertyChanged(nameof(IsCharactersPage));
            OnPropertyChanged(nameof(IsWeaponsPage));
            OnPropertyChanged(nameof(ShowWishHeader));
            OnPropertyChanged(nameof(IsHsr));
            OnPropertyChanged(nameof(HsrTab));
            OnPropertyChanged(nameof(Page));
        }
    }

    // 导航 RadioButton 的 IsChecked 是 TwoWay 绑定，属性必须可写。
    public bool IsRecords
    {
        get => _page == Page.Records;
        set { if (value) Page = Page.Records; }
    }

    public bool IsAnalysis
    {
        get => _page == Page.Analysis;
        set { if (value) Page = Page.Analysis; }
    }

    public bool IsBanners
    {
        get => _page == Page.Banners;
        set { if (value) Page = Page.Banners; }
    }

    public bool IsGuide
    {
        get => _page == Page.Guide;
        set { if (value) Page = Page.Guide; }
    }

    public bool IsArtifacts
    {
        get => _page == Page.Artifacts;
        set { if (value) Page = Page.Artifacts; }
    }

    public bool IsCharactersPage
    {
        get => _page == Page.Characters;
        set { if (value) Page = Page.Characters; }
    }

    public bool IsWeaponsPage
    {
        get => _page == Page.Weapons;
        set { if (value) Page = Page.Weapons; }
    }

    /// <summary>祈愿页头（池子标签）只在祈愿相关页面显示。</summary>
    public string[] CloseActionOptions { get; } = { "每次询问", "最小化到托盘", "直接退出" };

    /// <summary>设置页改了之后刷新绑定。</summary>
    public void OnCloseActionChanged() => OnPropertyChanged(nameof(CloseAction));

    /// <summary>关闭按钮的行为（使用说明里可改）。</summary>
    public string CloseAction
    {
        get => _settings.CloseAction switch
        {
            "tray" => "最小化到托盘",
            "exit" => "直接退出",
            _ => "每次询问",
        };
        set
        {
            _settings.CloseAction = value switch
            {
                "最小化到托盘" => "tray",
                "直接退出" => "exit",
                _ => "ask",
            };
            _settings.Save();
            OnPropertyChanged(nameof(CloseAction));
        }
    }
    public bool ShowWishHeader => _page is Page.Records or Page.Analysis or Page.Banners;

    public bool IsHsr => _page is Page.HsrRecords or Page.HsrAnalysis or Page.HsrHistory;

    public int HsrTab => _page switch { Page.HsrAnalysis => 1, Page.HsrHistory => 2, _ => 0 };



    public bool ShowAccountHeader => _page is Page.Characters or Page.Weapons or Page.Artifacts;

    public PoolKey Pool
    {
        get => _pool;
        set
        {
            if (value == _pool) return;
            _pool = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(PoolName));
            OnPropertyChanged(nameof(Stats));
            OnPropertyChanged(nameof(FiveHistory));
            OnPropertyChanged(nameof(BannerGroups));
            OnPropertyChanged(nameof(AnalysisCards));
            RefreshRows();
        }
    }

    public string PoolName => _pool.Zh() + (_pool == PoolKey.Character ? "（含 301/400 两个池）" : "");

    public string Search
    {
        get => _search;
        set
        {
            _search = value;
            OnPropertyChanged();
            Rows.Refresh();
        }
    }

    public string PoolFilter
    {
        get => _poolFilter;
        set
        {
            _poolFilter = value;
            OnPropertyChanged();
            Rows.Refresh();
        }
    }

    public int ExportFormatIndex
    {
        get => _exportFormatIndex;
        set
        {
            _exportFormatIndex = value;
            OnPropertyChanged();
        }
    }

    public string Status
    {
        get => _status;
        set
        {
            _status = value;
            OnPropertyChanged();
        }
    }

    public bool Busy
    {
        get => _busy;
        set
        {
            _busy = value;
            OnPropertyChanged();
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public StatsVm? Stats { get; private set; }
    public IReadOnlyList<PullVm> FiveHistory { get; private set; } = Array.Empty<PullVm>();
    public IReadOnlyList<PityBinVm> PityBins { get; private set; } = Array.Empty<PityBinVm>();
    public IReadOnlyList<BannerGroupVm> BannerGroups { get; private set; } = Array.Empty<BannerGroupVm>();
    public IReadOnlyList<AnalysisCardVm> AnalysisCards { get; private set; } = Array.Empty<AnalysisCardVm>();
    public PullVm? Newest { get; private set; }

    /// <summary>截图/开发用：直接切页（走 Page 属性以便通知界面）。</summary>
    public void SetPage(string name)
    {
        Page = name.ToLowerInvariant() switch
        {
            "analysis" => Wish.App.Page.Analysis,
            "banners" => Wish.App.Page.Banners,
            "guide" => Wish.App.Page.Guide,
            "artifacts" => Wish.App.Page.Artifacts,
            "characters" => Wish.App.Page.Characters,
            "weapons" => Wish.App.Page.Weapons,
            "hsr-records" => Wish.App.Page.HsrRecords,
            "hsr-analysis" => Wish.App.Page.HsrAnalysis,
            "hsr-history" => Wish.App.Page.HsrHistory,
            _ => Wish.App.Page.Records,
        };
    }

    /// <summary>重建两个账号下拉框：原神各 UID + 星铁账号（data\hsr\warp.json）。</summary>
    public void RefreshAccounts()
    {
        var previousGenshin = _selectedGenshinAccount?.Uid;
        var previousHsr = _selectedHsrAccount?.Uid;

        GenshinAccounts.Clear();
        foreach (var uid in _store.ListUids())
        {
            var account = _store.Load(uid);
            if (account is not null) GenshinAccounts.Add(new AccountVm("gi", uid, account.Count));
        }

        HsrAccounts.Clear();
        var hsr = HsrFiles.TryLoad();
        if (hsr is not null && hsr.Records.Count > 0)
        {
            var uid = string.IsNullOrEmpty(hsr.Uid) ? "未知" : hsr.Uid;
            HsrAccounts.Add(new AccountVm("hsr", uid, hsr.Records.Count));
        }

        var genshin = GenshinAccounts.FirstOrDefault(a => a.Uid == previousGenshin)
                      ?? GenshinAccounts.FirstOrDefault(a => a.Uid == _settings.LastUid)
                      ?? GenshinAccounts.FirstOrDefault();
        var star = HsrAccounts.FirstOrDefault(a => a.Uid == previousHsr)
                   ?? HsrAccounts.FirstOrDefault(a => a.Uid == _settings.LastHsrUid)
                   ?? HsrAccounts.FirstOrDefault();

        _selectedGenshinAccount = genshin;
        _selectedHsrAccount = star;
        _selectedUid = genshin?.Uid;
        OnPropertyChanged(nameof(SelectedGenshinAccount));
        OnPropertyChanged(nameof(SelectedHsrAccount));
        OnPropertyChanged(nameof(HasHsrAccount));

        if (genshin is null)
        {
            _account = null;
            _analysis = null;
            RefreshAll();
            return;
        }
        LoadAccount();
    }

    /// <summary>不发通知，直接把下拉框选到崩铁账号（导航栏点进来时用）。</summary>
    public void SelectHsrAccount()
    {
        var account = HsrAccounts.FirstOrDefault();
        if (account is null) return;
        _selectedHsrAccount = account;
        _settings.LastHsrUid = account.Uid;
        _settings.LastAccount = account.Key;
        _settings.Save();
        OnPropertyChanged(nameof(SelectedHsrAccount));
    }

    /// <summary>星铁数据刷新后同步下拉框里的条数，不改变当前页面。</summary>
    public void RefreshHsrAccountCount()
    {
        var hsr = HsrFiles.TryLoad();
        HsrAccounts.Clear();
        if (hsr is not null && hsr.Records.Count > 0)
        {
            var uid = string.IsNullOrEmpty(hsr.Uid) ? "未知" : hsr.Uid;
            _selectedHsrAccount = new AccountVm("hsr", uid, hsr.Records.Count);
            HsrAccounts.Add(_selectedHsrAccount);
        }
        else
        {
            _selectedHsrAccount = null;
        }
        OnPropertyChanged(nameof(SelectedHsrAccount));
        OnPropertyChanged(nameof(HasHsrAccount));
    }

    private void LoadAccount()
    {
        _account = _selectedUid is null ? null : _store.Load(_selectedUid);
        RefreshAll();
    }

    public void Reload() => LoadAccount();

    private void RefreshAll()
    {
        if (_account is null)
        {
            _analysis = null;
            _allRows = Array.Empty<PullVm>();
            Newest = null;
            Stats = null;
            FiveHistory = Array.Empty<PullVm>();
            PityBins = Array.Empty<PityBinVm>();
            BannerGroups = Array.Empty<BannerGroupVm>();
            AnalysisCards = Array.Empty<AnalysisCardVm>();
        }
        else
        {
            _analysis = WishAnalyzer.Analyze(_account.Records, _data);
            _allRows = _analysis.All.Select(r => new PullVm(r, _data)).ToList();
            Newest = _allRows.LastOrDefault();
            BuildPoolViews();
        }
        Rows = new ListCollectionView(_allRows.ToList()) { Filter = FilterRow };
        OnPropertyChanged(nameof(Rows));
        OnPropertyChanged(nameof(HasAccount));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(AccountTitle));
        OnPropertyChanged(nameof(AccountSubtitle));
        OnPropertyChanged(nameof(SourceText));
        OnPropertyChanged(nameof(PoolName));
        OnPropertyChanged(nameof(Stats));
        OnPropertyChanged(nameof(FiveHistory));
        OnPropertyChanged(nameof(PityBins));
        OnPropertyChanged(nameof(BannerGroups));
        OnPropertyChanged(nameof(AnalysisCards));
        OnPropertyChanged(nameof(Newest));
    }

    private void BuildPoolViews()
    {
        if (_analysis is null || _account is null)
        {
            Stats = null;
            return;
        }
        Stats = new StatsVm(_analysis[_pool], _data);
        FiveHistory = _analysis[_pool].Fives.OrderByDescending(f => f.Record.Time)
            .Select(f => new PullVm(f, _data)).ToList();
        PityBins = BuildPityBins(_analysis[_pool], _pool);
        BannerGroups = WishAnalyzer.Runs(_analysis, _pool)
            .Select(r => new BannerGroupVm(r, _data, Icons)).ToList();
        AnalysisCards = Pools.All.Select(p => new AnalysisCardVm(p, _analysis[p])).ToList();
    }

    private static IReadOnlyList<PityBinVm> BuildPityBins(PoolStats stats, PoolKey pool)
    {
        var hard = pool.HardPity();
        var size = Math.Max(10, hard / 9);
        var bins = new List<(int From, int To, int Count)>();
        for (var from = 1; from <= hard; from += size)
        {
            var to = Math.Min(hard, from + size - 1);
            var count = stats.Fives.Count(f => f.Pity >= from && f.Pity <= to);
            bins.Add((from, to, count));
        }
        var max = bins.Count == 0 ? 0 : bins.Max(b => b.Count);
        return bins.Select(b => new PityBinVm(b.From, b.To, b.Count, max)).ToList();
    }

    private void RefreshRows()
    {
        BuildPoolViews();
        Rows = new ListCollectionView(_allRows.ToList()) { Filter = FilterRow };
        OnPropertyChanged(nameof(Rows));
        OnPropertyChanged(nameof(Stats));
        OnPropertyChanged(nameof(FiveHistory));
        OnPropertyChanged(nameof(PityBins));
        OnPropertyChanged(nameof(BannerGroups));
        OnPropertyChanged(nameof(AnalysisCards));
        OnPropertyChanged(nameof(Newest));
    }

    private bool FilterRow(object item)
    {
        if (item is not PullVm row) return false;
        var pool = row.Row.Pool;
        if (pool != _pool) return false;
        if (_search.Length > 0)
        {
            if (row.Name.IndexOf(_search, StringComparison.OrdinalIgnoreCase) < 0 &&
                row.BannerText.IndexOf(_search, StringComparison.OrdinalIgnoreCase) < 0)
            {
                return false;
            }
        }
        return true;
    }

    // ---------- 供命令使用 ----------

    public WishStore Store => _store;
    public AccountData? Account => _account;
    public Settings Settings => _settings;

    public void Merge(IEnumerable<WishRecord> records, string origin)
    {
        if (_account is null)
        {
            throw new InvalidOperationException("请先选择一个账号，或导入一个带 UID 的文件。");
        }
        var result = _store.Merge(_account.Uid, records, origin, _data);
        Status = $"已合并 {origin}：新增 {result.Added} 条，已有 {result.Known} 条" +
                 (result.UnknownItems > 0 ? $"，{result.UnknownItems} 条物品无数据" : "");
        RefreshAccounts();
    }

    public void MergeAccounts(IReadOnlyList<WishFiles.AccountWishes> accounts, string origin, string? forceUid = null)
    {
        var total = 0;
        var known = 0;
        var unknown = 0;
        foreach (var account in accounts)
        {
            var uid = string.IsNullOrEmpty(forceUid ?? "") ? account.Uid : forceUid!;
            if (string.IsNullOrEmpty(uid) || (uid == "0" && _selectedUid is not null)) uid = _selectedUid!;
            if (string.IsNullOrEmpty(uid))
            {
                throw new InvalidOperationException("文件里没有 UID：请先选中一个账号再导入。");
            }
            var result = _store.Merge(uid, account.Records, origin, _data);
            total += result.Added;
            known += result.Known;
            unknown += result.UnknownItems;
        }
        _settings.LastUid = accounts.Count == 1 && !string.IsNullOrEmpty(accounts[0].Uid) ? accounts[0].Uid : _settings.LastUid;
        _settings.Save();
        Status = $"已导入 {origin}：新增 {total} 条，已有 {known} 条" +
                 (unknown > 0 ? $"，{unknown} 条物品无数据" : "");
        RefreshAccounts();
    }

    public void SetBusy(string status)
    {
        Busy = true;
        Status = status;
    }

    public void ClearBusy(string? status = null)
    {
        Busy = false;
        if (status is not null) Status = status;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>一个池的统计卡片。</summary>
public sealed class StatsVm
{
    public StatsVm(PoolStats stats, GameData data)
    {
        Pool = stats.Pool;
        Title = stats.Pool.Zh();
        Total = stats.Total;
        Count5 = stats.Count5;
        Count4 = stats.Count4;
        Rate5 = Format.Percent(stats.Rate5);
        Rate4 = Format.Percent(stats.Rate4);
        Average5 = stats.Average5 is { } avg ? Format.Number(avg) : "—";
        Pity = stats.Pity;
        PityMax = stats.Pool.HardPity();
        PityRatio = PityMax == 0 ? 0 : (double)Pity / PityMax;
        PityText = $"{Pity} / {PityMax}";
        Pity4 = stats.Pity4;
        Guaranteed = stats.Guaranteed;
        GuaranteeText = stats.Pool == PoolKey.Character
            ? stats.Guaranteed ? "大保底：下一个五星必是 UP" : "小保底：下一个五星 50/50"
            : "—";
        Radiance = stats.Radiance;
        RadianceText = stats.Pool == PoolKey.Character
            ? $"捕获明光 {stats.Radiance}/{WishAnalyzer.RadianceLimit}（连歪 {stats.Radiance} 次）"
            : "—";
        Lost = stats.Lost5050;
        Won = stats.Won5050;
        RadianceWins = stats.RadianceWins;
        UpCount = stats.UpCount;
        AverageUp = stats.AverageUp5 is { } au ? Format.Number(au) : "—";
        Range = stats.FirstTime is { } first && stats.LastTime is { } last
            ? $"{WishFiles.FormatTime(first)[..10]} ~ {WishFiles.FormatTime(last)[..10]}"
            : "";
        TotalText = Total.ToString();
        Count5Text = Count5.ToString();
        Count4Text = Count4.ToString();
        Pity4Text = Pity4.ToString();
        IsCharacter = stats.Pool == PoolKey.Character;
    }

    public PoolKey Pool { get; }
    public string Title { get; }
    public int Total { get; }
    public int Count5 { get; }
    public int Count4 { get; }
    public string TotalText { get; }
    public string Count5Text { get; }
    public string Count4Text { get; }
    public string Rate5 { get; }
    public string Rate4 { get; }
    public string Average5 { get; }
    public int Pity { get; }
    public int PityMax { get; }
    public double PityRatio { get; }
    public string PityText { get; }
    public int Pity4 { get; }
    public string Pity4Text { get; }
    public bool Guaranteed { get; }
    public string GuaranteeText { get; }
    public int Radiance { get; }
    public string RadianceText { get; }
    public int Lost { get; }
    public int Won { get; }
    public int RadianceWins { get; }
    public int UpCount { get; }
    public string AverageUp { get; }
    public string Range { get; }
    public bool IsCharacter { get; }
}

/// <summary>分析页的每个池一张卡。</summary>
public sealed class AnalysisCardVm
{
    public AnalysisCardVm(PoolKey pool, PoolStats stats)
    {
        Pool = pool;
        Title = pool.Zh();
        Total = stats.Total;
        TotalText = $"{stats.Total} 抽";
        Fives = stats.Count5;
        Rate5 = Format.Percent(stats.Rate5);
        Average = stats.Average5 is { } avg ? Format.Number(avg) : "—";
        AverageUp = stats.AverageUp5 is { } au ? Format.Number(au) : "—";
        Pity = $"{stats.Pity}/{pool.HardPity()}";
        Losses = stats.Lost5050;
        Wins = stats.Won5050;
        Radiance = stats.RadianceWins;
        IsCharacter = pool == PoolKey.Character;
        HasData = stats.Total > 0;
        FivesList = stats.Fives.OrderByDescending(f => f.Record.Time).Take(8).ToList();
    }

    public PoolKey Pool { get; }
    public string Title { get; }
    public int Total { get; }
    public string TotalText { get; }
    public int Fives { get; }
    public string Rate5 { get; }
    public string Average { get; }
    public string AverageUp { get; }
    public string Pity { get; }
    public int Losses { get; }
    public int Wins { get; }
    public int Radiance { get; }
    public bool IsCharacter { get; }
    public bool HasData { get; }
    public IReadOnlyList<PullRow> FivesList { get; }
}
