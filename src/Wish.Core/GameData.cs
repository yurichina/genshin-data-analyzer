// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System.Text.Json;

namespace Wish.Core;

/// <summary>一个祈愿物品：角色或武器。</summary>
public sealed record GameItem(
    int Id,
    string Name,
    string NameZh,
    string Kind,
    int Rarity,
    string Key,
    string Icon)
{
    public bool IsCharacter => Kind == "character";

    /// <summary>按界面语言取名字。</summary>
    public string DisplayName(bool chinese) => chinese ? NameZh : Name;
}

/// <summary>一个圣遗物套装：GOOD 的 setKey 对应中文名与图标。</summary>
public sealed record ArtifactSetInfo(string Key, string Name, string NameZh, string Icon);

/// <summary>一个卡池（一期一区段）。type 是接口的 gacha_type，400 是角色活动祈愿的第二个池。</summary>
public sealed record Banner(
    string Name,
    string NameEn,
    string Version,
    int Phase,
    long From,
    long To,
    int Type,
    IReadOnlyList<int> Up5,
    IReadOnlyList<int> Up4)
{
    public string DisplayName(bool chinese) => chinese ? Name : NameEn;

    public bool Contains(long atMs) => From <= atMs && atMs <= To;
}

/// <summary>内置的游戏数据：物品表、卡池表、常驻五星。由 <see cref="Load"/> 从内嵌的 game.json 读取。</summary>
public sealed class GameData
{
    private readonly Dictionary<int, GameItem> _items;

    public IReadOnlyList<Banner> Banners { get; }
    public IReadOnlyList<int> Standard { get; }
    public IReadOnlyDictionary<string, ArtifactSetInfo> ArtifactSets { get; }
    public IReadOnlyDictionary<int, GameItem> Items => _items;
    public string Source { get; }

    private GameData(Dictionary<int, GameItem> items, List<Banner> banners, List<int> standard,
        IReadOnlyDictionary<string, ArtifactSetInfo> artifactSets, string source)
    {
        _items = items;
        Banners = banners;
        Standard = standard;
        ArtifactSets = artifactSets;
        Source = source;
    }

    public static GameData Load()
    {
        using var stream = typeof(GameData).Assembly.GetManifestResourceStream("Wish.Core.game.json")
            ?? throw new InvalidOperationException("内嵌的 game.json 缺失");
        using var doc = JsonDocument.Parse(stream);
        var root = doc.RootElement;

        var items = new Dictionary<int, GameItem>();
        foreach (var prop in root.GetProperty("items").EnumerateObject())
        {
            if (!int.TryParse(prop.Name, out var id)) continue;
            var e = prop.Value;
            items[id] = new GameItem(
                id,
                e.GetProperty("name").GetString() ?? "",
                e.GetProperty("nameZh").GetString() ?? "",
                e.GetProperty("kind").GetString() ?? "",
                e.TryGetProperty("rarity", out var r) ? r.GetInt32() : 0,
                e.GetProperty("key").GetString() ?? "",
                e.TryGetProperty("icon", out var ic) ? ic.GetString() ?? "" : "");
        }

        var banners = new List<Banner>();
        foreach (var e in root.GetProperty("banners").EnumerateArray())
        {
            banners.Add(new Banner(
                e.GetProperty("name").GetString() ?? "",
                e.TryGetProperty("nameEn", out var ne) ? ne.GetString() ?? "" : "",
                e.GetProperty("version").GetString() ?? "",
                e.GetProperty("phase").GetInt32(),
                e.GetProperty("from").GetInt64(),
                e.GetProperty("to").GetInt64(),
                e.GetProperty("type").GetInt32(),
                ReadInts(e.GetProperty("up5")),
                ReadInts(e.GetProperty("up4"))));
        }

        var sets = new Dictionary<string, ArtifactSetInfo>(StringComparer.OrdinalIgnoreCase);
        if (root.TryGetProperty("artifactSets", out var setArray))
        {
            foreach (var prop in setArray.EnumerateObject())
            {
                var v = prop.Value;
                sets[prop.Name] = new ArtifactSetInfo(
                    prop.Name,
                    v.GetProperty("name").GetString() ?? "",
                    v.GetProperty("nameZh").GetString() ?? "",
                    v.GetProperty("icon").GetString() ?? "");
            }
        }

        var from = root.GetProperty("generatedFrom");
        return new GameData(
            items,
            banners.OrderBy(b => b.From).ThenBy(b => b.Type).ToList(),
            ReadInts(root.GetProperty("standard")),
            sets,
            $"{from.GetProperty("repo").GetString()}@{from.GetProperty("commit").GetString()}");
    }

    private static List<int> ReadInts(JsonElement e) =>
        e.EnumerateArray().Select(x => x.GetInt32()).ToList();

    public GameItem? Item(int id) => _items.GetValueOrDefault(id);

    public string NameOf(int itemId, bool chinese) => Item(itemId)?.DisplayName(chinese) ?? "";

    /// <summary>按名字找物品 id：中文名或英文名，只看名字。</summary>
    public int IdOf(string name)
    {
        var trimmed = name.Trim();
        if (trimmed.Length == 0) return 0;
        foreach (var item in _items.Values)
        {
            if (item.NameZh == trimmed || item.Name == trimmed) return item.Id;
        }
        return 0;
    }

    /// <summary>按名字与物品类型（"角色"/"武器" 或 Character/Weapon）找 id，类型优先。</summary>
    public int IdOf(string name, string itemType)
    {
        var trimmed = name.Trim();
        if (trimmed.Length == 0) return 0;
        var wantedCharacter = itemType is "角色" or "Character" or "characters" or "Character ";
        var wantedWeapon = itemType is "武器" or "Weapon" or "weapons" or "Weapon ";
        foreach (var item in _items.Values)
        {
            if (item.NameZh != trimmed && item.Name != trimmed) continue;
            if (wantedCharacter && !item.IsCharacter) continue;
            if (wantedWeapon && item.IsCharacter) continue;
            return item.Id;
        }
        return IdOf(trimmed);
    }

    public bool IsStandard(int itemId) => Standard.Contains(itemId);

    /// <summary>记录所在的具体卡池：先按时间，再按类型；角色池的 301/400 互相校正。</summary>
    public Banner? BannerOf(WishRecord record)
    {
        var at = record.Time;
        var candidates = Banners.Where(b => b.Contains(at)).ToList();
        if (candidates.Count == 0) return null;
        var own = candidates.FirstOrDefault(b => b.Type == record.GachaType);
        var pool = Pools.OfType(record.GachaType);
        if (pool != PoolKey.Character || record.Rank != 5) return own;
        if (own is not null && own.Up5.Contains(record.ItemId)) return own;
        // 五星是本时段另一个角色池的 UP：这条记录其实属于那个池（部分工具把两个池都写成 301）。
        var other = candidates.FirstOrDefault(b =>
            Pools.OfType(b.Type) == PoolKey.Character && b.Up5.Contains(record.ItemId));
        return other ?? own;
    }
}

/// <summary>五个祈愿池。</summary>
public enum PoolKey
{
    Character,
    Weapon,
    Chronicled,
    Standard,
    Novice,
}

public static class Pools
{
    public const int Novice = 100;
    public const int Standard = 200;
    public const int Character = 301;
    public const int Character2 = 400;
    public const int Weapon = 302;
    public const int Chronicled = 500;

    public static readonly IReadOnlyList<PoolKey> All =
        new[] { PoolKey.Character, PoolKey.Weapon, PoolKey.Chronicled, PoolKey.Standard, PoolKey.Novice };

    public static PoolKey? OfType(int gachaType) => gachaType switch
    {
        100 => PoolKey.Novice,
        200 => PoolKey.Standard,
        301 or 400 => PoolKey.Character,
        302 => PoolKey.Weapon,
        500 => PoolKey.Chronicled,
        _ => null,
    };

    public static int Type(this PoolKey pool) => pool switch
    {
        PoolKey.Character => Character,
        PoolKey.Weapon => Weapon,
        PoolKey.Chronicled => Chronicled,
        PoolKey.Standard => Standard,
        PoolKey.Novice => Novice,
        _ => 0,
    };

    public static string Zh(this PoolKey pool) => pool switch
    {
        PoolKey.Character => "角色活动祈愿",
        PoolKey.Weapon => "武器活动祈愿",
        PoolKey.Chronicled => "集录祈愿",
        PoolKey.Standard => "常驻祈愿",
        PoolKey.Novice => "新手祈愿",
        _ => "",
    };

    public static string En(this PoolKey pool) => pool switch
    {
        PoolKey.Character => "Character Event Wish",
        PoolKey.Weapon => "Weapon Event Wish",
        PoolKey.Chronicled => "Chronicled Wish",
        PoolKey.Standard => "Standard Wish",
        PoolKey.Novice => "Novice Wish",
        _ => "",
    };

    public static int HardPity(this PoolKey pool) => pool switch
    {
        PoolKey.Weapon => 80,
        PoolKey.Novice => 20,
        _ => 90,
    };
}
