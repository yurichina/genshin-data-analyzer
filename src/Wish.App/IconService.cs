// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Wish.App;

/// <summary>
/// 物品图标：先查本机缓存，再查随程序打包的资源，最后才联网（Enka 镜像）。
/// 打包版带齐 4/5 星图标，正常使用完全离线。
/// </summary>
public sealed class IconService : IDisposable
{
    private readonly string _cacheDir;
    private readonly HttpClient? _http;
    private readonly ConcurrentDictionary<string, ImageSource?> _memory = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, bool> _failed = new(StringComparer.OrdinalIgnoreCase);

    public IconService(string cacheDir, bool allowNetwork)
    {
        _cacheDir = cacheDir;
        Directory.CreateDirectory(_cacheDir);
        if (allowNetwork)
        {
            _http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        }
    }

    /// <summary>
    /// 取图标（只读本地缓存/内置资源，绝不联网阻塞界面）。
    /// 缺图标时返回 null，界面用占位块；需要时由后台 Prefetch 补。
    /// </summary>
    public ImageSource? Get(string iconName)
    {
        if (string.IsNullOrWhiteSpace(iconName)) return null;
        if (_memory.TryGetValue(iconName, out var cached)) return cached;
        var image = LoadLocal(iconName);
        _memory[iconName] = image;
        return image;
    }

    /// <summary>本地缓存 → 内置资源；都没有返回 null（不触发网络）。</summary>
    private ImageSource? LoadLocal(string iconName)
    {
        var path = CachePath(iconName);
        if (File.Exists(path))
        {
            var fromDisk = LoadFile(path);
            if (fromDisk is not null) return fromDisk;
        }
        return LoadPack(iconName);
    }

    /// <summary>后台补图标：不阻塞界面，失败就忽略。</summary>
    public void PrefetchInBackground(string iconName)
    {
        if (_http is null || string.IsNullOrWhiteSpace(iconName)) return;
        if (_failed.ContainsKey(iconName) || File.Exists(CachePath(iconName))) return;
        _ = Task.Run(() => Prefetch(iconName));
    }
    /// <summary>联网补全缺失图标（后台线程调用）。</summary>
    public void Prefetch(string iconName)
    {
        if (_http is null || string.IsNullOrWhiteSpace(iconName)) return;
        if (_failed.ContainsKey(iconName) || File.Exists(CachePath(iconName))) return;
        try
        {
            var bytes = _http.GetByteArrayAsync("https://enka.network/ui/" + iconName + ".png").GetAwaiter().GetResult();
            if (bytes.Length < 1000) return;
            File.WriteAllBytes(CachePath(iconName), bytes);
            _memory.TryRemove(iconName, out _);
        }
        catch
        {
            _failed[iconName] = true;
        }
    }

    private string CachePath(string iconName) => Path.Combine(_cacheDir, iconName + ".png");

    private static ImageSource? LoadFile(string path)
    {
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(path);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    private static ImageSource? LoadPack(string iconName)
    {
        try
        {
            var uri = new Uri($"pack://application:,,,/Assets/Icons/{iconName}.png", UriKind.Absolute);
            var info = System.Windows.Application.GetResourceStream(uri);
            if (info is null) return null;
            using var stream = info.Stream;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    public void Dispose() => _http?.Dispose();
}
