// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Wish.Core;

/// <summary>星铁缓存 authkey + 官方跃迁接口（增量）。</summary>
public static class HsrWishCache
{
    private static readonly Regex UrlPattern = new(
        @"https?://[!-~]{0,600}?/hkrpg_gacha_record/api/(?:getGachaLog|getLdGachaLog)\?[!-~]+",
        RegexOptions.Compiled);

    public sealed record Candidate(string Url, string FilePath, DateTime Modified);

    public static IReadOnlyList<Candidate> FindCandidates(int max = 8)
    {
        var install = InstallPath();
        if (install.Length == 0) return Array.Empty<Candidate>();
        var root = Path.Combine(install, "StarRail_Data", "webCaches");
        if (!Directory.Exists(root)) return Array.Empty<Candidate>();
        var files = Directory.EnumerateDirectories(root)
            .Select(d => Path.Combine(d, "Cache", "Cache_Data", "data_2"))
            .Where(File.Exists)
            .Select(p => new FileInfo(p))
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .Take(3)
            .ToList();

        var result = new List<Candidate>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            string text;
            try
            {
                using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);
                using var memory = new MemoryStream();
                stream.CopyTo(memory);
                text = System.Text.Encoding.Latin1.GetString(memory.ToArray());
            }
            catch
            {
                continue;
            }
            var matches = UrlPattern.Matches(text);
            for (var i = matches.Count - 1; i >= 0; i--)
            {
                var url = matches[i].Value;
                if (!url.Contains("authkey=", StringComparison.Ordinal)) continue;
                var key = url[(url.IndexOf("authkey=", StringComparison.Ordinal) + 8)..];
                var end = key.IndexOf('&');
                if (end >= 0) key = key[..end];
                if (!seen.Add(key)) continue;
                result.Add(new Candidate(url, file.FullName, file.LastWriteTime));
                if (result.Count >= max) return result;
            }
        }
        return result;
    }

    public static string InstallPath()
    {
        try
        {
            using var hyp = Registry.CurrentUser.OpenSubKey(@"Software\miHoYo\HYP");
            if (hyp is not null)
            {
                foreach (var version in hyp.GetSubKeyNames())
                {
                    using var key = hyp.OpenSubKey(version + @"\hkrpg_cn");
                    if (key?.GetValue("GameInstallPath") is string path && Directory.Exists(path)) return path;
                }
            }
        }
        catch
        {
        }
        foreach (var drive in new[] { "C", "D", "E", "F", "G" })
        {
            var path = $@"{drive}:\Star Rail Game";
            if (Directory.Exists(path)) return path;
        }
        return "";
    }
}

public sealed class HsrGachaClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly string _baseUrl;

    public HsrGachaClient(string cachedUrl)
    {
        _http = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(30) };
        var query = new Uri(cachedUrl).Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => !p.StartsWith("gacha_type=", StringComparison.OrdinalIgnoreCase)
                        && !p.StartsWith("page=", StringComparison.OrdinalIgnoreCase)
                        && !p.StartsWith("size=", StringComparison.OrdinalIgnoreCase)
                        && !p.StartsWith("end_id=", StringComparison.OrdinalIgnoreCase));
        _baseUrl = cachedUrl.Split('?')[0] + "?" + string.Join('&', query);
    }

    public async Task<List<WishRecord>> ReadAsync(string gachaType, Func<WishRecord, bool>? known, CancellationToken ct,
        Action<int>? progress = null)
    {
        var path = gachaType is "21" or "22" ? "getLdGachaLog" : "getGachaLog";
        var url = Regex.Replace(_baseUrl, "/hkrpg_gacha_record/api/(getGachaLog|getLdGachaLog)",
            "/hkrpg_gacha_record/api/" + path);
        var records = new List<WishRecord>();
        var endId = "0";
        for (var page = 1; page <= 1000; page++)
        {
            var target = $"{url}&gacha_type={gachaType}&page={page}&size=20&end_id={endId}";
            using var response = await _http.GetAsync(target, ct).ConfigureAwait(false);
            var text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            var retcode = root.TryGetProperty("retcode", out var rc) ? rc.GetInt32() : 0;
            if (retcode != 0)
            {
                throw new WishFiles.WishFileException(retcode switch
                {
                    -101 => "星铁跃迁链接已过期，请在游戏里重新打开「跃迁 → 跃迁历史」",
                    -110 or 101 => "接口访问太频繁，请等 10 秒再试",
                    _ => $"接口返回错误 {retcode}",
                });
            }
            if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object) break;
            if (!data.TryGetProperty("list", out var list) || list.ValueKind != JsonValueKind.Array) break;
            var hitKnown = false;
            var count = 0;
            string? lastId = null;
            foreach (var e in list.EnumerateArray())
            {
                count++;
                var id = e.TryGetProperty("id", out var idp) ? idp.GetString() : null;
                if (string.IsNullOrEmpty(id)) continue;
                lastId = id;
                var record = new WishRecord
                {
                    Id = id,
                    GachaType = int.TryParse(e.TryGetProperty("gacha_type", out var gt) ? gt.GetString() : null, out var g) ? g : 0,
                    ItemId = int.TryParse(e.TryGetProperty("item_id", out var ii) ? ii.GetString() : null, out var it) ? it : 0,
                    Name = e.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
                    GachaId = e.TryGetProperty("gacha_id", out var gid) ? gid.GetString() ?? "" : "",
                    Rank = int.TryParse(e.TryGetProperty("rank_type", out var rt) ? rt.GetString() : null, out var r) ? r : 0,
                    Time = WishFiles.ParseTime(e.TryGetProperty("time", out var t) ? t.GetString() ?? "" : ""),
                };
                if (known is not null && known(record))
                {
                    hitKnown = true;
                    break;
                }
                records.Add(record);
            }
            progress?.Invoke(records.Count);
            if (hitKnown || count == 0 || string.IsNullOrEmpty(lastId)) break;
            endId = lastId;
            await Task.Delay(300, ct).ConfigureAwait(false);
        }
        return records;
    }

    public void Dispose() => _http.Dispose();
}
