// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System;
using System.IO;
using System.Linq;
using System.Windows;

namespace Wish.App;

public partial class App : Application
{
    public MainViewModel? MainViewModel { get; private set; }

    /// <summary>命令行开关：--selftest 跑一遍无界面自检后退出（打包后也能验证）。</summary>
    protected override void OnStartup(StartupEventArgs e)
    {
        if (e.Args.Contains("--selftest") || e.Args.Contains("--console-check"))
        {
            ConsoleSupport.Ensure();
        }
        if (e.Args.Contains("--selftest"))
        {
            Shutdown(SelfCheck.Run() ? 0 : 1);
            return;
        }
        if (e.Args.Contains("--dialog-test"))
        {
            Console.WriteLine(ManualArtifactDialog.SelfTest() ? "dialog ok" : "dialog FAILED");
            Shutdown(ManualArtifactDialog.SelfTest() ? 0 : 1);
            return;
        }
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            LogCrash(args.Exception);
            MessageBox.Show("运行出错：" + args.Exception.Message + "\n\n日志：" + CrashLogPath,
                "原神数据分析", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
            Shutdown(1);
        };
        MainViewModel = new MainViewModel();
        Resources.Add("MainViewModel", MainViewModel);
        ApplyArguments(e.Args);
        var window = new MainWindow();
        MainWindow = window;
        window.Show();
        if (e.Args.Contains("--hsr"))
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                MainViewModel!.SetPage("hsr-records");
                MainViewModel!.SelectHsrAccount();
            }), System.Windows.Threading.DispatcherPriority.Background);
        }
        if (e.Args.Contains("--refresh-test"))
        {
            Dispatcher.BeginInvoke(new Action(() => MainViewModel!.Commands.RefreshFromGame.Execute(null)),
                System.Windows.Threading.DispatcherPriority.Background);
        }
    }

    /// <summary>开发/测试用参数：--data-dir &lt;目录&gt;、--page records|analysis|banners|guide</summary>
    private void ApplyArguments(string[] args)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "--data-dir")
            {
                MainViewModel!.Settings.DataDir = args[i + 1];
                MainViewModel!.Settings.Save();
            }
            else if (args[i] == "--page")
            {
                MainViewModel!.SetPage(args[i + 1]);
            }
        }
    }

    private static string CrashLogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "原神数据分析", "crash.log");

    private static void LogCrash(Exception exception)
    {
        try
        {
            var path = CrashLogPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.AppendAllText(path, DateTime.Now + "\n" + exception + "\n\n");
        }
        catch
        {
            // 记不下来也没关系
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        MainViewModel?.Icons.Dispose();
        base.OnExit(e);
    }
}
