// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.Win32;
using Wish.Core;

namespace Wish.App;

/// <summary>星铁：卡池记录 / 卡池分析 / 历史卡池，三个独立页面（由主窗口导航切换）。</summary>
public sealed class HsrWindow : UserControl
{
    private readonly DataGrid _records = new();
    private readonly Border _recordsCard = new();
    private readonly StackPanel _analysis = new();
    private readonly StackPanel _history = new();
    private ScrollViewer? _analysisScroll;
    private ScrollViewer? _historyScroll;
    private readonly TextBlock _status = new()
    {
        FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(14, 0, 0, 0),
    };
    private HsrAccount? _account;

    /// <summary>数据被读取/导入后触发，主窗口据此刷新账号下拉框。</summary>
    public event EventHandler? DataChanged;

    public HsrWindow()
    {
        Background = new SolidColorBrush(Color.FromRgb(0x0E, 0x14, 0x24));
        FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
        _status.Foreground = Application.Current?.TryFindResource("Accent") as Brush ?? Brushes.White;

        var root = new DockPanel();
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(18, 14, 18, 10) };
        bar.Children.Add(Btn("读取最新", () => _ = FetchAsync(), "BtnPrimary"));
        bar.Children.Add(Btn("导入记录", () => ImportWithDialog(), "Btn"));
        bar.Children.Add(Btn("打开数据目录", () => System.Diagnostics.Process.Start(
            new System.Diagnostics.ProcessStartInfo(HsrFiles.Folder) { UseShellExecute = true }), "BtnGhost"));
        bar.Children.Add(_status);
        DockPanel.SetDock(bar, Dock.Top);
        root.Children.Add(bar);

        SetupRecords();
        _recordsCard.Background = new SolidColorBrush(Color.FromRgb(0x13, 0x1C, 0x2E));
        _recordsCard.BorderBrush = new SolidColorBrush(Color.FromRgb(0x22, 0x30, 0x4C));
        _recordsCard.BorderThickness = new Thickness(1);
        _recordsCard.CornerRadius = new CornerRadius(10);
        _recordsCard.Child = _records;

        _analysisScroll = Scroll(_analysis);
        _historyScroll = Scroll(_history);

        var content = new Grid { Margin = new Thickness(18, 0, 18, 14) };
        content.Children.Add(_recordsCard);
        content.Children.Add(_analysisScroll);
        content.Children.Add(_historyScroll);
        root.Children.Add(content);

        Content = root;
        ShowPage(0);
        Load();
    }

    /// <summary>当前星铁账号 UID（没有记录时为空）。</summary>
    public string AccountUid => _account?.Uid ?? "";

    public int RecordCount => _account?.Records.Count ?? 0;

    public void StartFetch() => _ = FetchAsync();

    /// <summary>账号下拉框选中星铁时调用：重新读盘并切到卡池记录页。</summary>
    public void SelectAccount()
    {
        Load();
        ShowTab(0);
    }

    /// <summary>0=卡池记录，1=卡池分析，2=历史卡池；对应侧栏的三个独立页面。</summary>
    public void ShowTab(int index) => ShowPage(index);

    private void ShowPage(int index)
    {
        if (index < 0 || index > 2) return;
        _recordsCard.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        _analysisScroll!.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
        _historyScroll!.Visibility = index == 2 ? Visibility.Visible : Visibility.Collapsed;
        // 切页时回到顶部，避免看到半截卡片。
        if (index == 1) _analysisScroll.ScrollToTop();
        if (index == 2) _historyScroll.ScrollToTop();
    }

    private static ScrollViewer Scroll(UIElement content) => new()
    {
        Content = content,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        Padding = new Thickness(0, 2, 0, 0),
    };

    private static Button Btn(string text, Action action, string styleKey)
    {
        var button = new Button { Content = text, Margin = new Thickness(0, 0, 8, 0) };
        if (Application.Current?.TryFindResource(styleKey) is Style style) button.Style = style;
        button.Click += (_, _) => action();
        return button;
    }

    private void SetupRecords()
    {
        // 复用主界面主题的表格样式（深色表头、隔行、悬停/选中态）。
        if (Application.Current?.TryFindResource("Grid") is Style gridStyle) _records.Style = gridStyle;
        _records.AutoGenerateColumns = false;
        _records.IsReadOnly = true;
        _records.CanUserAddRows = false;
        _records.RowHeight = 34;
        _records.HeadersVisibility = DataGridHeadersVisibility.Column;
        Add("时间", "Time", 160);
        Add("物品", "Name", 200);
        Add("星级", "Stars", 90);
        _records.Columns.Add(new DataGridTextColumn
        {
            Header = "卡池",
            Binding = new Binding("Pool"),
            Width = new DataGridLength(1, DataGridLengthUnitType.Star),
        });
        void Add(string header, string path, double width) =>
            _records.Columns.Add(new DataGridTextColumn { Header = header, Binding = new Binding(path), Width = width });
    }

    private void Load()
    {
        _account = HsrFiles.TryLoad();
        Refresh();
    }

    private static Border Card(UIElement content) => new()
    {
        Child = content,
        Background = new SolidColorBrush(Color.FromRgb(0x15, 0x1F, 0x34)),
        BorderBrush = new SolidColorBrush(Color.FromRgb(0x25, 0x36, 0x55)),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(14),
        Margin = new Thickness(0, 0, 12, 12),
    };

    private static TextBlock Text(string text, double size, Brush brush, bool bold = false) => new()
    {
        Text = text,
        FontSize = size,
        Foreground = brush,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        TextWrapping = TextWrapping.Wrap,
    };

    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x93, 0xA2, 0xBE));
    private static readonly Brush Faint = new SolidColorBrush(Color.FromRgb(0x6D, 0x7C, 0x96));
    private static readonly Brush Gold = new SolidColorBrush(Color.FromRgb(0xF0, 0xC2, 0x6B));

    private void Refresh()
    {
        var records = _account?.Records.OrderByDescending(r => r.Time).ToList() ?? new List<WishRecord>();
        _records.ItemsSource = records.Select(r => new
        {
            Time = DateTimeOffset.FromUnixTimeMilliseconds(r.Time).ToOffset(TimeSpan.FromHours(8)).ToString("MM-dd HH:mm"),
            Name = r.Name,
            Stars = new string('★', Math.Clamp(r.Rank, 3, 5)),
            Pool = BannerName(r),
        }).ToList();

        BuildAnalysis(records);
        BuildHistory(records);
        _status.Text = $"记录 {records.Count} 条 · 五星 {records.Count(r => r.Rank == 5)}";
    }

    /// <summary>卡池简称：优先 gacha_id 对应的池名，其次按时间归期，最后退回池类型。</summary>
    private static string BannerName(WishRecord record) =>
        HsrBanners.ById(record.GachaId)?.Name
        ?? HsrBanners.PhaseAt(record.GachaType, record.Time)?.Name
        ?? HsrBanners.FixedPoolName(record.GachaType)
        ?? HsrPools.Of(record.GachaType.ToString())?.Name
        ?? record.GachaType.ToString();

    private void BuildAnalysis(List<WishRecord> records)
    {
        _analysis.Children.Clear();
        var stats = HsrAnalysis.Analyze(records);
        var wrap = new WrapPanel();
        foreach (var s in stats)
        {
            var card = new StackPanel();
            card.Children.Add(Text(s.Name, 15, Brushes.White, true));
            card.Children.Add(Text($"{s.Total} 抽", 12, Muted));
            card.Children.Add(Text($"五星 {s.FiveCount}　四星 {s.FourCount}", 13, Brushes.White));
            card.Children.Add(Text($"平均 {s.Average:0.0}", 13, Brushes.White));
            card.Children.Add(Text($"当前垫抽 {s.Pity}/{s.HardPity}", 13, Gold));
            var box = Card(card);
            box.Width = 210;
            wrap.Children.Add(box);
        }
        _analysis.Children.Add(wrap);

        var five = records.Where(r => r.Rank == 5).ToList();
        var dist = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        dist.Children.Add(Text("五星出货分布（垫抽区间）", 15, Brushes.White, true));
        var labels = new[] { "1-20", "21-40", "41-60", "61-75", "76-90", "90+" };
        var counts = new int[labels.Length];
        foreach (var r in five)
        {
            var pity = PityAt(records, r);
            var index = pity <= 20 ? 0 : pity <= 40 ? 1 : pity <= 60 ? 2 : pity <= 75 ? 3 : pity <= 90 ? 4 : 5;
            counts[index]++;
        }
        var grid = new StackPanel { Orientation = Orientation.Horizontal };
        for (var i = 0; i < labels.Length; i++)
        {
            var item = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
            item.Children.Add(Text(labels[i], 12, Muted));
            item.Children.Add(Text(counts[i].ToString(), 20, Brushes.White, true));
            grid.Children.Add(Card(item));
        }
        dist.Children.Add(grid);
        _analysis.Children.Add(dist);
    }

    private static int PityAt(List<WishRecord> records, WishRecord target)
    {
        var pity = 0;
        foreach (var r in records.Where(r => r.GachaType == target.GachaType).OrderBy(r => r.Time))
        {
            pity++;
            if (ReferenceEquals(r, target)) return pity;
            if (r.Rank == 5) pity = 0;
        }
        return pity;
    }

    /// <summary>历史卡池：有 gacha_id 按 id 分组；没有 id 的旧记录按"版本半场 + 池类型"分组。</summary>
    private void BuildHistory(List<WishRecord> records)
    {
        _history.Children.Clear();

        var groups = new Dictionary<string, List<WishRecord>>(StringComparer.Ordinal);
        var ids = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var r in records)
        {
            var gachaId = r.GachaId?.Trim();
            string key;
            if (!string.IsNullOrEmpty(gachaId))
            {
                key = "g:" + gachaId;
                ids[key] = gachaId;
            }
            else
            {
                var phase = HsrBanners.PhaseAt(r.GachaType, r.Time);
                key = phase is null
                    ? $"t:{r.Time / 86400000L}:{r.GachaType}"
                    : $"p:{phase.Key}:{r.GachaType}";
            }
            if (!groups.TryGetValue(key, out var list))
            {
                list = new List<WishRecord>();
                groups[key] = list;
            }
            list.Add(r);
        }

        foreach (var group in groups.OrderByDescending(g => g.Value.Max(r => r.Time)).Take(30))
        {
            var list = group.Value.OrderBy(r => r.Time).ToList();
            var (title, up) = DescribeBanner(ids.GetValueOrDefault(group.Key), list[0]);
            var five = list.Where(r => r.Rank == 5).ToList();

            var card = new StackPanel();
            card.Children.Add(Text(title, 15, Brushes.White, true));
            card.Children.Add(Text(
                $"{DateTimeOffset.FromUnixTimeMilliseconds(list[0].Time).ToOffset(TimeSpan.FromHours(8)):yyyy-MM-dd} ~ " +
                $"{DateTimeOffset.FromUnixTimeMilliseconds(list[^1].Time).ToOffset(TimeSpan.FromHours(8)):yyyy-MM-dd} · " +
                $"{list.Count} 抽 · {HsrPools.Of(list[0].GachaType.ToString())?.Name ?? "跃迁"}",
                12, Muted));
            if (up.Count > 0)
            {
                var label = list[0].GachaType is 12 or 22 ? "UP 光锥：" : "UP：";
                card.Children.Add(Text(label + string.Join(" / ", up), 12, Gold));
            }
            if (five.Count == 0)
            {
                card.Children.Add(Text("本池无五星", 12, Faint));
            }
            foreach (var r in five)
            {
                var tag = up.Contains(r.Name) ? "  ·  UP" : "";
                card.Children.Add(Text(
                    $"{r.Name}  ·  第 {PityAt(list, r)} 抽  ·  " +
                    $"{DateTimeOffset.FromUnixTimeMilliseconds(r.Time).ToOffset(TimeSpan.FromHours(8)):MM-dd HH:mm}{tag}",
                    13, Brushes.White));
            }
            _history.Children.Add(Card(card));
        }

        if (_history.Children.Count == 0)
        {
            _history.Children.Add(Text("还没有记录，点「读取最新」或「导入记录」。", 13, Muted));
        }
    }

    /// <summary>给一个池子生成标题和 UP 名单。</summary>
    private static (string Title, IReadOnlyList<string> Up) DescribeBanner(string? gachaId, WishRecord first)
    {
        var info = HsrBanners.ById(gachaId);
        var phase = HsrBanners.PhaseAt(first.GachaType, first.Time);

        if (info is not null)
        {
            var prefix = info.GachaType switch
            {
                1 => "常驻 · ",
                2 => "新手 · ",
                _ => phase is null ? "" : phase.VersionTitle + " · ",
            };
            return (prefix + info.Name, info.Up5);
        }
        if (phase is not null)
        {
            var up = first.GachaType is 12 or 22 ? phase.Weapon5 : phase.Char5;
            return (phase.Title, up);
        }
        var fixedName = HsrBanners.FixedPoolName(first.GachaType)
                        ?? HsrPools.Of(first.GachaType.ToString())?.Name
                        ?? "跃迁";
        return (fixedName, Array.Empty<string>());
    }

    private async System.Threading.Tasks.Task FetchAsync()
    {
        var candidates = HsrWishCache.FindCandidates();
        if (candidates.Count == 0)
        {
            MessageBox.Show(Window.GetWindow(this), "没找到星铁缓存：请在游戏里打开「跃迁 → 跃迁历史」停留几秒再试。", "星穹铁道", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        try
        {
            var known = _account?.Records.Select(r => r.Id).ToHashSet() ?? new HashSet<string>();
            var fetched = new List<WishRecord>();
            using var client = new HsrGachaClient(candidates[0].Url);
            foreach (var pool in new[] { "11", "12", "1", "2", "21", "22" })
            {
                _status.Text = $"正在读取 {HsrPools.Of(pool)?.Name}…";
                var part = await client.ReadAsync(pool, r => known.Contains(r.Id), CancellationToken.None);
                fetched.AddRange(part);
                await Task.Delay(400);
            }
            _account ??= new HsrAccount();
            var merged = _account.Records.Concat(fetched)
                .GroupBy(r => r.Id)
                .Select(g => g.FirstOrDefault(r => !string.IsNullOrEmpty(r.GachaId)) ?? g.Last())
                .OrderBy(r => r.Time)
                .ToList();
            _account.Records.Clear();
            _account.Records.AddRange(merged);
            HsrFiles.Save(_account);
            Refresh();
            DataChanged?.Invoke(this, EventArgs.Empty);
            _status.Text = fetched.Count == 0 ? "没有新记录（已经是最新的）" : $"读取完成：新增 {fetched.Count} 条";
        }
        catch (Exception e)
        {
            _status.Text = "读取失败：" + e.Message;
        }
    }

    /// <summary>星铁导入：侧栏「导入 JSON」和页内「导入记录」共用；成功返回 true。</summary>
    public bool ImportWithDialog()
    {
        var dialog = new OpenFileDialog { Filter = "跃迁记录 (*.json)|*.json|所有文件 (*.*)|*.*" };
        if (!dialog.ShowDialog(Window.GetWindow(this)) ?? false) return false;
        try
        {
            var parsed = HsrFiles.Parse(File.ReadAllText(dialog.FileName));
            Directory.CreateDirectory(HsrFiles.Folder);
            File.Copy(dialog.FileName, HsrFiles.WarpFile, true);
            _account = parsed;
            Refresh();
            DataChanged?.Invoke(this, EventArgs.Empty);
            _status.Text = $"已导入 {parsed.Records.Count} 条";
            return true;
        }
        catch (Exception e)
        {
            MessageBox.Show(Window.GetWindow(this), "导入失败：" + e.Message, "星穹铁道", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    /// <summary>导出星铁跃迁记录（gacha-list，和 StarRailWarpExport 互通）。</summary>
    public void ExportWithDialog()
    {
        if (_account is null || _account.Records.Count == 0)
        {
            MessageBox.Show(Window.GetWindow(this), "还没有星铁记录，先「读取最新」或「导入记录」。", "星穹铁道",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var uid = string.IsNullOrEmpty(_account.Uid) ? "未知" : _account.Uid;
        var dialog = new SaveFileDialog
        {
            Title = "导出星铁跃迁记录",
            Filter = "JSON 文件 (*.json)|*.json|所有文件 (*.*)|*.*",
            FileName = $"星铁跃迁记录-{uid}.json",
            AddExtension = true,
            DefaultExt = ".json",
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, HsrFiles.ToGachaList(_account));
            _status.Text = $"已导出 {_account.Records.Count} 条";
        }
        catch (Exception e)
        {
            MessageBox.Show(Window.GetWindow(this), "导出失败：" + e.Message, "星穹铁道",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
