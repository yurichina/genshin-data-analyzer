// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Wish.Core;

/// <summary>一个从本机原神 webCaches 里找到的祈愿接口地址（带 authkey）。</summary>
public sealed record CacheAuthKey(string Url, string AuthKey, string FilePath, DateTime Modified)
{
    public override string ToString() => $"{FilePath}（{Modified:yyyy-MM-dd HH:mm}）";
}

/// <summary>
/// 读取本机原神的 UI 缓存，取出祈愿历史接口的 authkey。
/// 缓存位置由游戏决定：先在注册表里找 HoYoPlay 记录的安装路径，
/// 再沿 <c>YuanShen_Data\webCaches\&lt;版本&gt;\Cache\Cache_Data\data_2</c> 找最新的一个。
/// </summary>
public static class WishCache
{
    // data_2 里是网页请求：URL 后面紧跟着二进制，所以只取可打印 ASCII。
    private static readonly Regex UrlPattern = new(
        @"https?://[!-~]*?/getGachaLog\?[!-~]+",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex AuthKeyPattern = new(
        @"[?&]authkey=([^&\s""'<>]+)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly string[] KnownInstalls =
    {
        @"Genshin Impact Game",
        @"Genshin Impact\Genshin Impact Game",
        @"原神\Genshin Impact Game",
        @"Program Files\Genshin Impact\Genshin Impact Game",
        @"Program Files\原神\Genshin Impact Game",
        @"Program Files\HoYoPlay\games\Genshin Impact Game",
        @"Games\Genshin Impact\Genshin Impact Game",
        @"miHoYo Launcher\games\Genshin Impact Game",
    };

    /// <summary>列出本机所有可用的缓存目录（新→旧）。</summary>
    public static IReadOnlyList<string> LogDirectories()
    {
        var caches = new List<string>();
        foreach (var install in FindInstalls())
        {
            foreach (var data in new[] { "YuanShen_Data", "GenshinImpact_Data" })
            {
                var webCaches = Path.Combine(install, data, "webCaches");
                if (!Directory.Exists(webCaches)) continue;
                foreach (var version in SafeDirectories(webCaches))
                {
                    var cacheData = Path.Combine(version, "Cache", "Cache_Data");
                    if (Directory.Exists(cacheData)) caches.Add(cacheData);
                }
            }
        }
        return caches.Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(SafeLastWrite)
            .ToList();
    }

    /// <summary>可能的游戏安装目录：注册表优先，其次常见路径与盘符。</summary>
    public static IReadOnlyList<string> FindInstalls()
    {
        var found = new List<string>();
        // 1. HoYoPlay 把每个游戏的安装路径写在 HKCU\Software\miHoYo\HYP\<版本>\<游戏>
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, view);
                using var hyp = baseKey.OpenSubKey(@"Software\miHoYo\HYP");
                if (hyp is null) continue;
                foreach (var version in hyp.GetSubKeyNames())
                {
                    using var versionKey = hyp.OpenSubKey(version);
                    if (versionKey is null) continue;
                    foreach (var game in versionKey.GetSubKeyNames())
                    {
                        if (!game.StartsWith("hk4e", StringComparison.OrdinalIgnoreCase)) continue;
                        using var gameKey = versionKey.OpenSubKey(game);
                        if (gameKey?.GetValue("GameInstallPath") is string path && path.Length > 0)
                        {
                            found.Add(path.TrimEnd('\\', '/'));
                        }
                    }
                }
            }
            catch
            {
                // 注册表读不到就跳过
            }
        }
        // 2. 老版启动器/其它安装方式。
        try
        {
            using var mihoyo = Registry.CurrentUser.OpenSubKey(@"Software\miHoYo\原神");
            if (mihoyo?.GetValue("GENERAL_DATA_h2389025596") is string json)
            {
                foreach (Match match in Regex.Matches(json, @"""([A-Za-z]:\\\\[^""]{3,200})"""))
                {
                    found.Add(match.Groups[1].Value.Replace("\\\\", "\\"));
                }
            }
        }
        catch
        {
            // 同上
        }
        // 3. 常见位置 + 所有盘符的浅层扫描。
        foreach (var drive in DriveLetters())
        {
            foreach (var hint in KnownInstalls)
            {
                found.Add(Path.Combine(drive + @":\", hint));
            }
        }
        return found
            .Where(Directory.Exists)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// 所有候选链接（同一个 authkey 只留一条），按"缓存文件最后写入时间"倒序，
    /// 同一文件里后出现的优先。游戏可能同时留着新旧多个链接，逐个试就能挑出能用的那条。
    /// </summary>
    public static IReadOnlyList<CacheAuthKey> FindCandidates(string? cacheDir = null, int max = 16)
    {
        var dirs = cacheDir is null ? LogDirectories() : new List<string> { cacheDir };
        var all = new List<CacheAuthKey>();
        foreach (var dir in dirs)
        {
            IEnumerable<FileInfo> files;
            try
            {
                files = new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.TopDirectoryOnly)
                    .Where(f => f.Length is > 0 and < 64L * 1024 * 1024)
                    .OrderByDescending(f => f.LastWriteTimeUtc);
            }
            catch
            {
                continue;
            }
            foreach (var file in files)
            {
                try
                {
                    all.AddRange(ScanFileAll(file));
                }
                catch
                {
                    // 单个文件坏了不影响其它文件
                }
            }
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<CacheAuthKey>();
        // OrderByDescending 是稳定排序，同一文件内的先后顺序会保留。
        foreach (var candidate in all.OrderByDescending(c => c.Modified))
        {
            if (!seen.Add(candidate.AuthKey)) continue;
            result.Add(candidate);
            if (result.Count >= max) break;
        }
        return result;
    }

    /// <summary>最新的一条（找不到返回 null）。</summary>
    public static CacheAuthKey? Find(string? cacheDir = null) => FindCandidates(cacheDir, 1).FirstOrDefault();
    /// <summary>扫一个文件，按出现顺序返回其中所有 getGachaLog 链接（后出现的更新）。</summary>
    public static List<CacheAuthKey> ScanFileAll(FileInfo file)
    {
        var list = new List<CacheAuthKey>();
        if (file.Length <= 0 || file.Length > 64L * 1024 * 1024) return list;
        string text;
        try
        {
            // 游戏运行时缓存文件是打开的：必须用 ReadWrite|Delete 共享方式读，
            // File.ReadAllBytes 默认只共享读，会被拒绝。
            using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            text = Encoding.Latin1.GetString(memory.ToArray());
        }
        catch
        {
            return list;
        }
        foreach (Match match in UrlPattern.Matches(text))
        {
            var url = TrimUrl(match.Value);
            var auth = ExtractAuthKey(url);
            if (auth.Length < 16) continue;
            list.Add(new CacheAuthKey(url, auth, file.FullName, file.LastWriteTime));
        }
        // 同一文件里同一个 key 只留最后一次出现（更可能是最新的那条）。
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var deduped = new List<CacheAuthKey>();
        for (var i = list.Count - 1; i >= 0; i--)
        {
            if (seen.Add(list[i].AuthKey)) deduped.Add(list[i]);
        }
        // 后面的条目是后写入的，优先尝试（返回"新→旧"）。
        return deduped;
    }
    /// <summary>
    /// authkey 在 URL 里是百分号编码的；请求时原样发出去即可（解码后长度会变，
    /// 线上常见的做法就是保持编码）。这里只截掉 URL 后面的二进制尾巴。
    /// </summary>
    private static string ExtractAuthKey(string url)
    {
        var match = AuthKeyPattern.Match(url);
        if (!match.Success) return "";
        var value = match.Groups[1].Value;
        return value.Length >= 16 ? value : "";
    }

    /// <summary>截到第一个非 URL 字符（空白、引号、尖括号、非 ASCII）。</summary>
    private static string TrimUrl(string url)
    {
        var end = url.Length;
        for (var i = 0; i < url.Length; i++)
        {
            var c = url[i];
            if (c <= ' ' || c >= 0x7f || c is '"' or '\'' or '<' or '>')
            {
                end = i;
                break;
            }
        }
        return url[..end];
    }

    private static IEnumerable<string> SafeDirectories(string path)
    {
        try
        {
            return Directory.EnumerateDirectories(path);
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    private static DateTime SafeLastWrite(string path)
    {
        try
        {
            return new DirectoryInfo(path).LastWriteTimeUtc;
        }
        catch
        {
            return DateTime.MinValue;
        }
    }

    private static IEnumerable<string> DriveLetters()
    {
        var letters = new List<string>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.IsReady && drive.DriveType is DriveType.Fixed or DriveType.Removable)
                {
                    letters.Add(drive.Name[..1]);
                }
            }
            catch
            {
                // 跳过不可读的盘
            }
        }
        return letters;
    }
}

/// <summary>调官方祈愿历史接口，按卡池翻页拉取。</summary>
public sealed class GachaClient : IDisposable
{
    public const string PageSize = "20";
    private readonly HttpClient _http;
    private readonly string _urlWithoutPaging;
    private readonly string _authKeyRaw;

    public GachaClient(string urlWithAuthKey)
    {
        // 保留缓存链接里的所有查询参数，只去掉分页参数；authkey 保持原样（百分号编码）。
        var question = urlWithAuthKey.IndexOf('?');
        if (question < 0) throw new WishFiles.WishFileException("这个链接不是祈愿历史链接");
        var basePart = urlWithAuthKey[..question];
        var query = urlWithAuthKey[(question + 1)..];
        var kept = new List<string>();
        _authKeyRaw = "";
        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var name = pair.Split('=', 2)[0];
            if (name is "gacha_type" or "page" or "size" or "end_id") continue;
            kept.Add(pair);
            if (name.Equals("authkey", StringComparison.OrdinalIgnoreCase))
            {
                _authKeyRaw = pair[(pair.IndexOf('=') + 1)..];
            }
        }
        _urlWithoutPaging = $"{basePart}?{string.Join('&', kept)}";
        if (_authKeyRaw.Length < 16) throw new WishFiles.WishFileException("这个链接里没有可用的 authkey");
        _http = new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            UseCookies = false,
            // 官方接口在国内直连；系统里配置的 socks5:// 代理 .NET 不认识会解析失败。
            UseProxy = false,
        })
        {
            Timeout = TimeSpan.FromSeconds(25),
        };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0 Safari/537.36");
    }

    /// <summary>authkey 的百分号编码原样，仅用于排障。</summary>
    public string AuthKey => Uri.UnescapeDataString(_authKeyRaw);

    /// <summary>
    /// 读一个卡池：从最新往回翻页，直到空页、接口不再给下一页，或翻过本地最早记录。
    /// 官方接口对频率很敏感（-110 / 101），这里放慢翻页并在被限流时退避重试。
    /// </summary>
    public async Task<List<WishRecord>> ReadBannerAsync(int gachaType, long? stopBefore, CancellationToken ct,
        Action<int>? progress = null, Func<WishRecord, bool>? isKnown = null)
    {
        var records = new List<WishRecord>();
        var endId = "0";
        for (var page = 0; page < 1000; page++)
        {
            string text;
            int retcode;
            string message;
            string nextEndId;
            var attempt = 0;
            while (true)
            {
                var url = $"{_urlWithoutPaging}&gacha_type={gachaType}&page={page + 1}&size={PageSize}&end_id={endId}";
                using var response = await _http.GetAsync(url, ct).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    throw new WishFiles.WishFileException($"接口返回 HTTP {(int)response.StatusCode}");
                }
                text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                var pageRecords = ParsePage(text, out retcode, out message, out nextEndId);
                if (retcode is -110 or 101 && attempt < 4)
                {
                    // 访问太频繁：等一会儿再试同一页（1.5s、3s、4.5s、6s）。
                    attempt++;
                    progress?.Invoke(records.Count);
                    await Task.Delay(TimeSpan.FromMilliseconds(1500 * attempt), ct).ConfigureAwait(false);
                    continue;
                }
                if (retcode == 0)
                {
                    // 增量读取：碰到本地已有的记录 id 就停，不再往回翻 6 个月。
                    var hitKnown = false;
                    foreach (var record in pageRecords)
                    {
                        if (isKnown is not null && isKnown(record)) { hitKnown = true; break; }
                        records.Add(record);
                    }
                    progress?.Invoke(records.Count);
                    if (hitKnown) return records;
                    if (pageRecords.Count == 0 || nextEndId == "0" || nextEndId == endId) return records;
                    endId = nextEndId;
                    // 翻到本地最早记录之前就停：旧记录一定已经在本地。
                    if (stopBefore is not null && pageRecords[^1].Time < stopBefore.Value) return records;
                    await Task.Delay(TimeSpan.FromMilliseconds(600), ct).ConfigureAwait(false);
                    break;
                }
                throw new WishFiles.WishFileException(retcode switch
                {
                    -100 => "authkey 无效（authkey error），请重新复制游戏里的祈愿历史链接",
                    -101 => "抽卡记录链接已过期（authkey timeout），请在游戏里重新打开一次「祈愿 → 历史记录」再用",
                    -110 => "接口访问太频繁（visit too frequently），请等 10 秒再试",
                    101 => "接口繁忙，请稍后再试",
                    _ => $"接口返回错误 {retcode}：{message}",
                });
            }
        }
        return records;
    }
    /// <summary>解析一页接口响应：data.list[]，每页的 end_id 是最后一条的 id。</summary>
    public static List<WishRecord> ParsePage(string json, out int retcode, out string message, out string nextEndId)
    {
        retcode = 0;
        message = "";
        nextEndId = "0";
        var records = new List<WishRecord>();
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.TryGetProperty("retcode", out var rc)) retcode = rc.GetInt32();
        if (root.TryGetProperty("message", out var msg)) message = msg.GetString() ?? "";
        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object) return records;
        if (data.TryGetProperty("list", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var e in list.EnumerateArray())
            {
                var id = e.TryGetProperty("id", out var idp) ? idp.GetString() ?? "" : "";
                if (id.Length == 0) continue;
                var gachaType = int.TryParse(e.TryGetProperty("gacha_type", out var gt) ? gt.GetString() : null, out var t) ? t : 0;
                var itemId = int.TryParse(e.TryGetProperty("item_id", out var ii) ? ii.GetString() : null, out var iid) ? iid : 0;
                var rank = int.TryParse(e.TryGetProperty("rank_type", out var rt) ? rt.GetString() : null, out var r) ? r : 0;
                var timeText = e.TryGetProperty("time", out var tp) ? tp.GetString() ?? "" : "";
                var name = e.TryGetProperty("name", out var np) ? np.GetString() ?? "" : "";
                if (timeText.Length == 0) continue;
                records.Add(new WishRecord
                {
                    Id = id,
                    GachaType = gachaType,
                    ItemId = itemId,
                    Rank = rank,
                    Time = WishFiles.ParseTime(timeText),
                    Name = name,
                });
                nextEndId = id;
            }
        }
        if (records.Count == 0) nextEndId = "0";
        return records;
    }

    public void Dispose() => _http.Dispose();
}
