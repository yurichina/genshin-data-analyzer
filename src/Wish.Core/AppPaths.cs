// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System.Text.Json;

namespace Wish.Core;

/// <summary>
/// 程序目录布局，仿照旧版「原神抽卡数据导出」：一个 exe + data 文件夹 + cache 文件夹。
/// 放在可写目录（便携/绿色）时，data 与 cache 就在 exe 旁边；装在 Program Files 之类
/// 只读位置时，退回 %APPDATA%\原神抽卡数据导出。
/// </summary>
public static class AppPaths
{
    private static readonly Lazy<string> RootLazy = new(ResolveRoot);

    /// <summary>数据与缓存所在的根目录。</summary>
    public static string Root => RootLazy.Value;

    public static string DataDir => Path.Combine(Root, "data");
    public static string CacheDir => Path.Combine(Root, "cache");
    public static string IconCacheDir => Path.Combine(CacheDir, "icons");
    public static string ArtifactDir => Path.Combine(DataDir, "good");
    public static string SettingsPath => Path.Combine(Root, "settings.json");

    /// <summary>旧版放在 %APPDATA% 的数据目录，用于一次性迁移。</summary>
    public static string LegacyRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "原神抽卡数据导出");

    public static bool IsPortable { get; private set; }

    static AppPaths()
    {
        Ensure();
        MigrateLegacy();
    }

    /// <summary>建好 data / cache 目录。</summary>
    public static void Ensure()
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            Directory.CreateDirectory(CacheDir);
            Directory.CreateDirectory(IconCacheDir);
            Directory.CreateDirectory(ArtifactDir);
        }
        catch
        {
            // 目录建不出来时调用方会看到具体错误
        }
    }

    private static string ResolveRoot()
    {
        var exeDir = AppContext.BaseDirectory.TrimEnd('\\', '/');
        if (CanWrite(exeDir))
        {
            IsPortable = true;
            return exeDir;
        }
        IsPortable = false;
        var fallback = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "原神数据分析");
        Directory.CreateDirectory(fallback);
        return fallback;
    }

    /// <summary>目标不存在、或旧文件比目标新时复制（保留最新账号数据）。</summary>
    private static void CopyIfNewer(string source, string target)
    {
        try
        {
            if (File.Exists(target)
                && new FileInfo(target).LastWriteTimeUtc >= new FileInfo(source).LastWriteTimeUtc)
            {
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, overwrite: true);
        }
        catch
        {
            // 单个文件失败不影响其它
        }
    }
    private static bool CanWrite(string dir)
    {
        try
        {
            var probe = Path.Combine(dir, ".write-test-" + Guid.NewGuid().ToString("N")[..8]);
            using (var stream = File.Create(probe)) { stream.WriteByte(0); }
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 上一版把账号存在 %APPDATA%\原神抽卡数据导出\data。便携版第一次运行时
    /// 若旁边没有账号，把旧数据复制过来，避免"记录不见了"。
    /// </summary>
    private static void MigrateLegacy()
    {
        try
        {
            if (!IsPortable) return;
            var legacyAccounts = Path.Combine(LegacyRoot, "data", "accounts");
            if (!Directory.Exists(legacyAccounts)) return;
            var target = Path.Combine(DataDir, "accounts");
            Directory.CreateDirectory(target);
            foreach (var file in Directory.EnumerateFiles(legacyAccounts, "*.json"))
            {
                CopyIfNewer(file, Path.Combine(target, Path.GetFileName(file)));
            }
            // 圣遗物 GOOD 数据一起迁移
            var legacyGood = Path.Combine(LegacyRoot, "data", "good");
            if (Directory.Exists(legacyGood))
            {
                var targetGood = Path.Combine(DataDir, "good");
                foreach (var file in Directory.EnumerateFiles(legacyGood, "*.json", SearchOption.AllDirectories))
                {
                    var relative = Path.GetRelativePath(legacyGood, file);
                    var destination = Path.Combine(targetGood, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    CopyIfNewer(file, destination);
                }
            }            var legacyBackup = Path.Combine(LegacyRoot, "data", "backup");
            if (Directory.Exists(legacyBackup))
            {
                var targetBackup = Path.Combine(DataDir, "backup");
                Directory.CreateDirectory(targetBackup);
                foreach (var file in Directory.EnumerateFiles(legacyBackup, "*.json"))
                {
                    File.Copy(file, Path.Combine(targetBackup, Path.GetFileName(file)), overwrite: false);
                }
            }
        }
        catch
        {
            // 迁移失败不影响启动
        }
    }
}

/// <summary>圣遗物数据（GOOD/Leyline）的本地保存：data\good\&lt;uid&gt;\latest.json + 历史。</summary>
public sealed class ArtifactStore
{
    public string Root { get; }

    public ArtifactStore(string? root = null) => Root = root ?? AppPaths.ArtifactDir;

    public GoodArtifacts? LoadLatest(string uid)
    {
        var path = Path.Combine(Root, uid, "latest.json");
        if (!File.Exists(path)) return null;
        return GoodArtifacts.Parse(File.ReadAllText(path), path);
    }

    /// <summary>列出本地保存过圣遗物的 UID。</summary>
    public IReadOnlyList<string> ListUids()
    {
        if (!Directory.Exists(Root)) return Array.Empty<string>();
        return Directory.EnumerateDirectories(Root)
            .Where(dir => File.Exists(Path.Combine(dir, "latest.json")))
            .Select(dir => Path.GetFileName(dir))
            .Where(uid => uid.Length > 0)
            .ToList();
    }

    public string Save(string uid, string rawJson, bool archive = true)
    {
        var dir = Path.Combine(Root, uid);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "latest.json");
        File.WriteAllText(path, rawJson);
        if (archive)
        {
            var history = Path.Combine(dir, "history");
            Directory.CreateDirectory(history);
            File.WriteAllText(Path.Combine(history, $"{DateTime.Now:yyyyMMdd-HHmmss}.json"), rawJson);
        }
        return path;
    }

    public void Delete(string uid)
    {
        var dir = Path.Combine(Root, uid);
        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
    }
}
