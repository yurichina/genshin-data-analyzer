// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System;
using System.Runtime.InteropServices;

namespace Wish.App;

/// <summary>自检输出：打包成 WinExe 后没有控制台，附到父进程（cmd/PowerShell）的标准输出。</summary>
internal static class ConsoleSupport
{
    private const int AttachParentProcess = -1;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AllocConsole();

    private static bool _ready;

    public static void Ensure()
    {
        if (_ready) return;
        if (!AttachConsole(AttachParentProcess))
        {
            AllocConsole();
        }
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        _ready = true;
    }
}
