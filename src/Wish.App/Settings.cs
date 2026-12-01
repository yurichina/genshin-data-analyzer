// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Wish.Core;

namespace Wish.App;

/// <summary>界面状态持久化（数据目录、上次账号、导出格式）。</summary>
public sealed class Settings
{
    public string DataDir { get; set; } = AppPaths.DataDir;
    public string LastUid { get; set; } = "";

    /// <summary>上次选中的账号：gi:UID / hsr:UID。</summary>
    public string LastAccount { get; set; } = "";

    /// <summary>上次选中的星铁 UID（独立于原神账号）。</summary>
    public string LastHsrUid { get; set; } = "";
    public int ExportFormat { get; set; }

    /// <summary>关闭按钮行为：ask（每次问）/ tray（最小化到托盘）/ exit（直接退出）。</summary>
    public string CloseAction { get; set; } = "ask";

    public static Settings Load()
    {
        Settings settings;
        try
        {
            var path = AppPaths.SettingsPath;
            if (!File.Exists(path))
            {
                // 上一版把设置放在 %APPDATA%\原神抽卡数据导出\settings.json
                var legacy = Path.Combine(AppPaths.LegacyRoot, "settings.json");
                if (File.Exists(legacy)) path = legacy;
            }
            settings = File.Exists(path)
                ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(path)) ?? new Settings()
                : new Settings();
        }
        catch
        {
            settings = new Settings();
        }
        // 便携版：旧设置里如果还指向 %APPDATA%，改成程序旁的 data（数据已由 AppPaths 迁移）。
        if (string.IsNullOrWhiteSpace(settings.DataDir)
            || (AppPaths.IsPortable && settings.DataDir.StartsWith(AppPaths.LegacyRoot, StringComparison.OrdinalIgnoreCase)))
        {
            settings.DataDir = AppPaths.DataDir;
        }
        try
        {
            Directory.CreateDirectory(settings.DataDir);
        }
        catch
        {
            settings.DataDir = AppPaths.DataDir;
        }
        return settings;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.Root);
            File.WriteAllText(AppPaths.SettingsPath,
                JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // 设置写不进去不影响使用
        }
    }
}
