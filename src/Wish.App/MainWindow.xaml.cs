// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System;
using System.IO;
using System.Text.Json;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Wish.Core;

namespace Wish.App;

public partial class MainWindow : Window, IShell
{
    private readonly MainViewModel _vm;

    public MainWindow()
    {
        InitializeComponent();
        _vm = (Application.Current as App)?.MainViewModel ?? new MainViewModel();
        DataContext = _vm;
        _vm.Commands.Shell = this;
        // 下拉框选到崩铁时重新读盘；星铁那边导入/读取后同步条数。
        _vm.HsrAccountSelected += _ => HsrHost.SelectAccount();
        HsrHost.DataChanged += (_, _) => _vm.RefreshHsrAccountCount();
        // 切页时同步星铁页签（hsr-records / hsr-analysis / hsr-history）。
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.Page)) HsrHost.ShowTab(_vm.HsrTab);
        };
        Loaded += OnLoaded;
        Closing += OnClosing;
        FitToScreen();
        SystemEvents.DisplaySettingsChanged += OnScreenChanged;
        SourceInitialized += (_, _) =>
        {
            if (PresentationSource.FromVisual(this) is HwndSource src) src.AddHook(WndProc);
        };
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
        Closed += (_, _) =>
        {
            SystemEvents.DisplaySettingsChanged -= OnScreenChanged;
            SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
        };
    }

    /// <summary>
    /// 按当前屏幕工作区调整窗口：1360×768 这类小屏不再超出屏幕，大屏最多 1400×900。
    /// </summary>
    private void FitToScreen()
    {
        var area = SystemParameters.WorkArea;
        var screenWidth = SystemParameters.PrimaryScreenWidth;
        var screenHeight = SystemParameters.PrimaryScreenHeight;

        WindowState = WindowState.Normal;
        // 1360×768 这类小屏（游戏全屏时任务栏常驻、工作区只有 720）按整块屏幕铺满，
        // 否则底部会留一条 40~50px 的"缺块"。大屏仍按工作区留边。
        if (screenHeight <= 900)
        {
            Width = Math.Max(MinWidth, screenWidth);
            Height = Math.Max(MinHeight, screenHeight);
            Left = 0;
            Top = 0;
            FillScreen();
            return;
        }

        var width = Math.Clamp(area.Width - 24, MinWidth, 1400);
        var height = Math.Clamp(area.Height - 16, MinHeight, 900);
        Width = width;
        Height = height;
        Left = area.Left + (area.Width - width) / 2;
        Top = area.Top + (area.Height - height) / 2;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? className, string? windowName);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

    /// <summary>屏幕底部可用于窗口的位置：扣掉任务栏占的高度。</summary>
    private static double UsableBottom(double fallback)
    {
        var bottom = fallback;
        var taskbar = FindWindow("Shell_TrayWnd", null);
        if (taskbar != IntPtr.Zero && GetWindowRect(taskbar, out var rect))
        {
            var screenHeight = SystemParameters.PrimaryScreenHeight;
            // 任务栏贴在屏幕底部、且确实露出屏幕内，就把它让出来；自动隐藏时它会被移出屏幕。
            if (rect.Top > 0 && rect.Top < screenHeight - 2)
            {
                bottom = Math.Min(bottom, rect.Top);
            }
        }
        return bottom;
    }
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

    /// <summary>小屏铺满整块屏幕（含任务栏区域）：WPF 默认会被工作区夹住，这里用 Win32 强制。</summary>
    private void FillScreen()
    {
        if (PresentationSource.FromVisual(this) is not HwndSource source) return;
        var area = SystemParameters.WorkArea;
        var left = (int)Math.Round(area.Left);
        var top = (int)Math.Round(area.Top);
        var width = (int)Math.Round(area.Width);
        // 任务栏即使在工作区里没算进来（自动隐藏），也把它的高度让出来，避免压住底部内容。
        var usableBottom = UsableBottom(area.Bottom);
        var height = (int)Math.Round(usableBottom - area.Top);
        // SWP_NOZORDER(4) | SWP_NOACTIVATE(0x10) | SWP_FRAMECHANGED(0x20)
        SetWindowPos(source.Handle, IntPtr.Zero, left, top, width, height, 0x0004 | 0x0010 | 0x0020);
    }
    /// <summary>任务栏显示/隐藏（SPI_SETWORKAREA）和分辨率变化时重新贴合工作区。</summary>
    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg is 0x001A or 0x007E)   // WM_SETTINGCHANGE / WM_DISPLAYCHANGE
        {
            Dispatcher.BeginInvoke(new Action(FitToScreen));
        }
        else if (msg == TrayMessage)
        {
            var code = (int)(lParam.ToInt64() & 0xFFFF);
            if (code == 0x0203) RestoreFromTray();       // 左键双击
            else if (code == 0x0205) ShowTrayMenu();     // 右键菜单
        }
        return IntPtr.Zero;
    }
    private void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) => OnScreenChanged(sender, EventArgs.Empty);

    private void OnScreenChanged(object? sender, EventArgs e)
    {
        // 任务栏显示/隐藏、切换分辨率时重新贴合屏幕。
        Dispatcher.BeginInvoke(new Action(FitToScreen));
    }
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (SystemParameters.PrimaryScreenHeight <= 900) FillScreen();
        SyncCloseActionRadios();
        // --page hsr-history 这类启动参数在窗口创建前就设好了，这里补一次页签同步。
        HsrHost.ShowTab(_vm.HsrTab);
        // 记录按时间升序，进入时滚到最新一条。
        if (RecordsGrid.Items.Count > 0)
        {
            RecordsGrid.ScrollIntoView(RecordsGrid.Items[^1]);
        }
    }

    // ---------- 窗口 ----------

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    // ===== 托盘与关闭行为 =====
    private const int TrayMessage = 0x8000 + 1;
    private const uint NIM_ADD = 0, NIM_DELETE = 2;
    private const uint NIF_MESSAGE = 0x1, NIF_ICON = 0x2, NIF_TIP = 0x4;
    private bool _allowClose;
    private bool _trayAdded;
    private IntPtr _trayIcon;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIcon(uint message, ref NOTIFYICONDATA data);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int ExtractIconEx(string file, int index, out IntPtr large, out IntPtr small, int count);

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenu(IntPtr menu, uint flags, uint id, string text);

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr menu);

    [DllImport("user32.dll")]
    private static extern int TrackPopupMenu(IntPtr menu, uint flags, int x, int y, int reserved, IntPtr hwnd, IntPtr rect);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT point);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_allowClose) return;

        var action = _vm.Settings.CloseAction;
        if (action == "tray")
        {
            e.Cancel = true;
            HideToTray();
            return;
        }
        if (action == "exit") return;

        var result = ClosePromptDialog.Ask(this, _vm.CloseAction);
        if (result is null)
        {
            e.Cancel = true;
            return;
        }
        var choice = result.Value;
        if (choice.Remember)
        {
            _vm.Settings.CloseAction = choice.MinimizeToTray ? "tray" : "exit";
            _vm.Settings.Save();
            _vm.OnCloseActionChanged();
        }
        if (choice.MinimizeToTray)
        {
            e.Cancel = true;
            HideToTray();
        }
        else
        {
            _allowClose = true;
        }
    }

    private void HideToTray()
    {
        EnableTray();
        Hide();
    }

    private void RestoreFromTray()
    {
        DisableTray();
        Show();
        WindowState = WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
    }

    private void EnableTray()
    {
        if (_trayAdded) return;
        if (PresentationSource.FromVisual(this) is not HwndSource source) return;
        if (ExtractIconEx(Environment.ProcessPath ?? "", 0, out var large, out var small, 1) > 0)
        {
            _trayIcon = small != IntPtr.Zero ? small : large;
        }
        var data = new NOTIFYICONDATA
        {
            cbSize = Marshal.SizeOf<NOTIFYICONDATA>(),
            hWnd = source.Handle,
            uID = 1,
            uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP,
            uCallbackMessage = TrayMessage,
            hIcon = _trayIcon,
            szTip = "原神数据分析",
        };
        if (Shell_NotifyIcon(NIM_ADD, ref data))
        {
            _trayAdded = true;
        }
    }

    private void DisableTray()
    {
        if (!_trayAdded) return;
        if (PresentationSource.FromVisual(this) is HwndSource source)
        {
            var data = new NOTIFYICONDATA
            {
                cbSize = Marshal.SizeOf<NOTIFYICONDATA>(),
                hWnd = source.Handle,
                uID = 1,
            };
            Shell_NotifyIcon(NIM_DELETE, ref data);
        }
        _trayAdded = false;
    }

    private void ShowTrayMenu()
    {
        var menu = CreatePopupMenu();
        AppendMenu(menu, 0, 1, "显示主界面");
        AppendMenu(menu, 0x800, 0, "-");   // MF_SEPARATOR
        AppendMenu(menu, 0, 2, "退出");
        GetCursorPos(out var point);
        SetForegroundWindow(new WindowInteropHelper(this).Handle);
        var command = TrackPopupMenu(menu, 0x0100 | 0x0002, point.X, point.Y, 0,
            new WindowInteropHelper(this).Handle, IntPtr.Zero);   // TPM_RETURNCMD | TPM_RIGHTBUTTON
        PostMessage(new WindowInteropHelper(this).Handle, 0, IntPtr.Zero, IntPtr.Zero);
        DestroyMenu(menu);
        if (command == 1)
        {
            RestoreFromTray();
        }
        else if (command == 2)
        {
            _allowClose = true;
            DisableTray();
            Close();
        }
    }
    /// <summary>侧栏导航：RadioButton 的 IsChecked 只做单向显示，点击在这里切换页面。</summary>
    private void CloseAsk_Click(object sender, RoutedEventArgs e) => SetCloseAction("每次询问");
    private void CloseTray_Click(object sender, RoutedEventArgs e) => SetCloseAction("最小化到托盘");
    private void CloseExit_Click(object sender, RoutedEventArgs e) => SetCloseAction("直接退出");

    private void SetCloseAction(string text)
    {
        _vm.CloseAction = text;
        SyncCloseActionRadios();
        _vm.Status = $"关闭按钮行为已设为：{text}";
    }

    private void SyncCloseActionRadios()
    {
        CloseAskRadio.IsChecked = _vm.CloseAction == "每次询问";
        CloseTrayRadio.IsChecked = _vm.CloseAction == "最小化到托盘";
        CloseExitRadio.IsChecked = _vm.CloseAction == "直接退出";
    }
    private void CharacterGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (CharacterGrid.SelectedItem is not CharacterVm character) return;
        var (total, average, count) = _vm.ArtifactScoreOf(character.Key);
        var rows = new List<(string, string)>
        {
            ("星级", character.Stars),
            ("等级", character.LevelText),
            ("命座", character.ConstellationText),
            ("天赋", character.Talents + "（普攻/战技/爆发）"),
            ("武器", character.WeaponName.Length > 0 ? character.WeaponName : "未装备"),
            ("圣遗物", count == 0 ? "无" : $"{count} 件 · 总分 {total:0} · 平均 {average:0}"),
        };
        var artifacts = _vm.ArtifactsOf(character.Key)
            .OrderByDescending(a => a.Score.Percent)
            .Select(a => $"{a.Stars} {a.SetName}·{a.Slot}  {a.MainStat}  {a.Score.Percent:0} {a.Score.Grade}")
            .ToList();
        DetailWindow.ShowFor(this, character.Name, character.Icon, rows, artifacts);
    }

    private void WeaponGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (WeaponGrid.SelectedItem is not WeaponVm weapon) return;
        var rows = new List<(string, string)>
        {
            ("星级", weapon.Stars),
            ("类型", weapon.WeaponType.Length > 0 ? weapon.WeaponType : "—"),
            ("等级", weapon.LevelText),
            ("精炼", weapon.RefinementText.Length > 0 ? weapon.RefinementText : "—"),
            ("装备角色", weapon.Owner.Length > 0 ? weapon.Owner : "未装备"),
        };
        DetailWindow.ShowFor(this, weapon.Name, weapon.Icon, rows, null);
    }

    private void ArtifactGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ArtifactGrid.SelectedItem is not ArtifactVm artifact) return;
        var rows = new List<(string, string)>
        {
            ("套装", artifact.SetName),
            ("部位", artifact.Slot),
            ("星级", artifact.Stars),
            ("等级", artifact.LevelText),
            ("主词条", artifact.MainStat),
            ("副词条", artifact.Substats),
            ("双爆分", $"{artifact.Score.CritValue:0.0}"),
            ("有效词条", $"{artifact.Score.EffectiveRolls:0.0}"),
            ("评分", $"{artifact.Score.Percent:0}（{artifact.Score.Grade}）"),
            ("角色", artifact.Character.Length > 0 ? artifact.Character : "未装备"),
        };
        DetailWindow.ShowFor(this, $"{artifact.SetName} · {artifact.Slot}", artifact.SetIcon, rows, null);
    }

    private void AutoRead_Click(object sender, RoutedEventArgs e)
    {
        var names = System.Diagnostics.Process.GetProcesses().Select(p => p.ProcessName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var hsr = names.Contains("StarRail") || names.Contains("StarRailGame");
        var genshin = names.Contains("YuanShen") || names.Contains("GenshinImpact");
        if (hsr && !genshin)
        {
            _vm.SetPage("hsr-records");
            _vm.SelectHsrAccount();
            HsrHost.StartFetch();
            return;
        }
        _vm.Commands.RefreshFromGame.Execute(null);
    }

    /// <summary>侧栏「崩铁账号」下面的导入/导出。</summary>
    private void HsrImport_Click(object sender, RoutedEventArgs e)
    {
        if (!HsrHost.ImportWithDialog()) return;
        _vm.SetPage("hsr-records");
        _vm.SelectHsrAccount();
    }

    private void HsrExport_Click(object sender, RoutedEventArgs e) => HsrHost.ExportWithDialog();


    private void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { CommandParameter: string page })
        {
            _vm.SetPage(page);
            if (page.StartsWith("hsr", StringComparison.OrdinalIgnoreCase))
            {
                _vm.SelectHsrAccount();
                HsrHost.ShowTab(_vm.HsrTab);
            }
        }
    }
    /// <summary>池子标签：切换当前池（IsChecked 是单向显示，点击由这里处理）。</summary>
    private void PoolTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string tag } && Enum.TryParse<Wish.Core.PoolKey>(tag, out var pool))
        {
            _vm.Pool = pool;
        }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void ToggleMaximize() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyboardDevice.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.O:
                    _vm.Commands.ImportFile.Execute(null);
                    e.Handled = true;
                    break;
                case Key.E:
                    _vm.Commands.ExportFile.Execute(null);
                    e.Handled = true;
                    break;
                case Key.F:
                    SearchBox.Focus();
                    SearchBox.SelectAll();
                    e.Handled = true;
                    break;
            }
        }
        else if (e.Key == Key.F5)
        {
            _vm.Commands.RefreshFromGame.Execute(null);
            e.Handled = true;
        }
    }

    // ---------- IShell ----------

    public string? PickOpenJson()
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择祈愿记录文件",
            Filter = "JSON 文件 (*.json)|*.json|所有文件 (*.*)|*.*",
            CheckFileExists = true,
        };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    public string? PickSaveJson(string suggestedName)
    {
        var dialog = new SaveFileDialog
        {
            Title = "导出祈愿记录",
            Filter = "JSON 文件 (*.json)|*.json|所有文件 (*.*)|*.*",
            FileName = suggestedName,
            AddExtension = true,
            DefaultExt = ".json",
        };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    public string? PickFolder(string title)
    {
        var dialog = new OpenFolderDialog { Title = title, Multiselect = false };
        return dialog.ShowDialog(this) == true ? dialog.FolderName : null;
    }

    public void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true,
            });
        }
        catch (Exception e)
        {
            MessageBox.Show($"打不开文件夹：{e.Message}", "原神数据分析", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public void OpenUrl(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true,
            });
        }
        catch
        {
            // 浏览器打不开就忽略
        }
    }

    public void Copy(string text)
    {
        try
        {
            Clipboard.SetText(text);
        }
        catch
        {
            // 剪贴板被占用时忽略
        }
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // 先让 Closing 事件里的托盘/询问逻辑跑；是否退出由它决定。
        base.OnClosing(e);
    }
}
