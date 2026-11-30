// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace Wish.Setup;

internal static class Program
{
    private const string AppName = "原神数据分析";
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + AppName;
    private const string Version = "0.1.0";

    [STAThread]
    private static int Main(string[] args)
    {
        var silent = args.Contains("--silent");
        var uninstall = args.Contains("--uninstall");

        if (uninstall)
        {
            Uninstall();
            return 0;
        }

        if (silent)
        {
            var dir = ArgValue(args, "--dir") ?? DefaultInstallDir;
            try
            {
                Install(dir, createDesktop: true);
                return 0;
            }
            catch
            {
                return 1;
            }
        }

        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        app.Run(BuildWindow());
        return 0;
    }

    private static string DefaultInstallDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Programs", AppName);

    private static string? ArgValue(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == name) return args[i + 1];
        }
        return null;
    }

    // ===== 界面 =====
    private static Window BuildWindow()
    {
        var window = new Window
        {
            Title = AppName + " 安装程序",
            Width = 560,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            ResizeMode = ResizeMode.NoResize,
            Background = new SolidColorBrush(Color.FromRgb(0xF7, 0xF8, 0xFB)),
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
        };

        var panel = new StackPanel { Margin = new Thickness(24) };
        panel.Children.Add(new TextBlock
        {
            Text = AppName,
            FontSize = 22,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0x1B, 0x24, 0x36)),
        });
        panel.Children.Add(new TextBlock
        {
            Text = $"版本 {Version} · 作者：半糖西西 · QQ 群：551291779",
            FontSize = 12.5,
            Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x77, 0x8C)),
            Margin = new Thickness(0, 6, 0, 18),
        });

        panel.Children.Add(new TextBlock { Text = "安装位置", FontSize = 12.5, Margin = new Thickness(0, 0, 0, 6) });
        var pathBox = new TextBox
        {
            Text = DefaultInstallDir,
            Height = 30,
            FontSize = 12.5,
            Padding = new Thickness(8, 4, 8, 4),
        };
        panel.Children.Add(pathBox);

        var desktop = new CheckBox
        {
            Content = "创建桌面快捷方式",
            IsChecked = true,
            Margin = new Thickness(0, 16, 0, 0),
            FontSize = 13,
        };
        panel.Children.Add(desktop);

        var runAfter = new CheckBox
        {
            Content = "安装完成后启动",
            IsChecked = true,
            Margin = new Thickness(0, 8, 0, 0),
            FontSize = 13,
        };
        panel.Children.Add(runAfter);

        var status = new TextBlock
        {
            Text = "",
            FontSize = 12.5,
            Foreground = new SolidColorBrush(Color.FromRgb(0x2B, 0x6C, 0xB0)),
            Margin = new Thickness(0, 14, 0, 0),
            TextWrapping = TextWrapping.Wrap,
        };
        panel.Children.Add(status);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 20, 0, 0),
        };
        var install = new Button
        {
            Content = "安装",
            Width = 96,
            Height = 34,
            IsDefault = true,
            FontSize = 13,
        };
        var cancel = new Button
        {
            Content = "取消",
            Width = 96,
            Height = 34,
            Margin = new Thickness(8, 0, 0, 0),
            IsCancel = true,
            FontSize = 13,
        };
        buttons.Children.Add(install);
        buttons.Children.Add(cancel);
        panel.Children.Add(buttons);

        install.Click += async (_, _) =>
        {
            var dir = pathBox.Text.Trim();
            if (dir.Length == 0)
            {
                status.Text = "请填写安装位置。";
                return;
            }
            install.IsEnabled = false;
            try
            {
                await System.Threading.Tasks.Task.Run(() => Install(dir, desktop.IsChecked == true));
                status.Text = "安装完成。";
                if (runAfter.IsChecked == true)
                {
                    var exe = Path.Combine(dir, AppName + ".exe");
                    if (File.Exists(exe)) Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
                }
                window.Close();
            }
            catch (Exception ex)
            {
                status.Text = "安装失败：" + ex.Message;
                install.IsEnabled = true;
            }
        };

        window.Content = panel;
        return window;
    }

    // ===== 安装 =====
    private static void Install(string dir, bool createDesktop)
    {
        Directory.CreateDirectory(dir);

        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip")
                            ?? throw new InvalidOperationException("安装包损坏：缺少程序文件"))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
        {
            zip.ExtractToDirectory(dir, overwriteFiles: true);
        }

        var exe = Path.Combine(dir, AppName + ".exe");
        if (createDesktop) CreateShortcut(Path.Combine(DesktopDir, AppName + ".lnk"), exe, dir);
        CreateShortcut(Path.Combine(StartMenuDir, AppName + ".lnk"), exe, dir);

        WriteUninstaller(dir);
        WriteRegistry(dir, exe);
    }

    private static string DesktopDir => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

    private static string StartMenuDir
    {
        get
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Microsoft", "Windows", "Start Menu", "Programs");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    private static void CreateShortcut(string linkPath, string target, string workingDir)
    {
        var type = Type.GetTypeFromProgID("WScript.Shell");
        if (type is null) return;
        dynamic shell = Activator.CreateInstance(type)!;
        dynamic lnk = shell.CreateShortcut(linkPath);
        lnk.TargetPath = target;
        lnk.WorkingDirectory = workingDir;
        lnk.IconLocation = target + ",0";
        lnk.Description = AppName;
        lnk.Save();
    }

    private static void WriteUninstaller(string dir)
    {
        var script = string.Join("\r\n",
            "@echo off",
            "chcp 65001 >nul",
            $"taskkill /f /im \"{AppName}.exe\" >nul 2>&1",
            $"del \"{Path.Combine(DesktopDir, AppName + ".lnk")}\" >nul 2>&1",
            $"del \"{Path.Combine(StartMenuDir, AppName + ".lnk")}\" >nul 2>&1",
            $"reg delete \"HKCU\\{UninstallKey}\" /f >nul 2>&1",
            "cd /d \"%TEMP%\"",
            "rmdir /s /q \"%~dp0.\"",
            "");
        File.WriteAllText(Path.Combine(dir, "卸载.cmd"), script, new UTF8Encoding(false));
    }

    private static void WriteRegistry(string dir, string exe)
    {
        using var key = Registry.CurrentUser.CreateSubKey(UninstallKey);
        key.SetValue("DisplayName", AppName);
        key.SetValue("DisplayVersion", Version);
        key.SetValue("Publisher", "半糖西西");
        key.SetValue("InstallLocation", dir);
        key.SetValue("DisplayIcon", exe + ",0");
        key.SetValue("UninstallString", "\"" + Path.Combine(dir, "卸载.cmd") + "\"");
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
    }

    // ===== 卸载 =====
    private static void Uninstall()
    {
        using var key = Registry.CurrentUser.OpenSubKey(UninstallKey);
        var dir = key?.GetValue("InstallLocation") as string;
        key?.Close();

        var desktop = Path.Combine(DesktopDir, AppName + ".lnk");
        if (File.Exists(desktop)) File.Delete(desktop);
        var start = Path.Combine(StartMenuDir, AppName + ".lnk");
        if (File.Exists(start)) File.Delete(start);
        Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);

        if (dir is null || !Directory.Exists(dir)) return;
        try
        {
            foreach (var process in Process.GetProcessesByName(AppName))
            {
                try { process.Kill(); } catch { }
            }
        }
        catch
        {
        }
        Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = "/c ping 127.0.0.1 -n 2 >nul & rmdir /s /q \"" + dir + "\"",
            CreateNoWindow = true,
            UseShellExecute = false,
        });
    }
}
