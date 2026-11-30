// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System.Globalization;
using System.Text.Json;

namespace Wish.Core;

/// <summary>GOOD 里的角色：等级、命座、天赋。</summary>
public sealed class GoodCharacter
{
    public required string Key { get; init; }
    public int Level { get; init; }
    public int Constellation { get; init; }
    public int Ascension { get; init; }
    public int TalentAuto { get; init; }
    public int TalentSkill { get; init; }
    public int TalentBurst { get; init; }
}

/// <summary>GOOD 里的武器：等级、精炼、装备角色。</summary>
public sealed class GoodWeapon
{
    public required string Key { get; init; }
    public int Level { get; init; }
    public int Refinement { get; init; }
    public int Rarity { get; init; }
    public int Ascension { get; init; }
    public string Location { get; init; } = "";
    public string Guid { get; init; } = "";
}

/// <summary>GOOD 格式里的一个副词条。</summary>
public sealed record ArtifactSubstat(string Key, double Value)
{
    public string NameZh => ArtifactStats.NameZh(Key);
    public string NameEn => ArtifactStats.NameEn(Key);
    public bool IsPercent => ArtifactStats.IsPercent(Key);
    public string ValueText => IsPercent ? Value.ToString("0.0", CultureInfo.InvariantCulture) + "%" : Value.ToString("0", CultureInfo.InvariantCulture);
}

/// <summary>一件圣遗物（GOOD / Leyline 格式）。</summary>
public sealed class Artifact
{
    public required string SetKey { get; init; }
    public required string SlotKey { get; init; }
    public int Level { get; init; }
    public int Rarity { get; init; }
    public string MainStatKey { get; init; } = "";
    public string Location { get; init; } = "";
    public string Guid { get; init; } = "";
    /// <summary>GOOD 的 gi_rolls：每 2 个字符一件副词条的各次强化词条号。</summary>
    public string Rolls { get; init; } = "";
    public List<ArtifactSubstat> Substats { get; } = new();

    public string SlotZh => ArtifactStats.SlotZh(SlotKey);
    public string SlotEn => ArtifactStats.SlotEn(SlotKey);
    public string MainStatZh => ArtifactStats.NameZh(MainStatKey);
    public string SubstatsText => string.Join("  ", Substats.Select(s => $"{s.NameZh}+{s.ValueText}"));

    /// <summary>由 <paramref name="location"/>（角色 GOOD key）和 <paramref name="game"/> 得到角色中文名。</summary>
    public string CharacterName(GameData game)
    {
        if (Location.Length == 0) return "";
        foreach (var item in game.Items.Values)
        {
            if (item.IsCharacter && string.Equals(item.Key, Location, StringComparison.OrdinalIgnoreCase))
            {
                return item.NameZh;
            }
        }
        return Location;
    }
}

/// <summary>一个 GOOD/Leyline 文件里的圣遗物数据。</summary>
public sealed class GoodArtifacts
{
    public required string Uid { get; init; }
    public required List<Artifact> Artifacts { get; init; }
    public required List<string> Characters { get; init; }
    public List<GoodCharacter> CharacterList { get; init; } = new();
    public List<GoodWeapon> WeaponList { get; init; } = new();
    public string Source { get; init; } = "";
    public string Raw { get; init; } = "";
    public string FilePath { get; init; } = "";

    public static GoodArtifacts Parse(string json, string fileName = "")
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new WishFiles.WishFileException("不是 GOOD / Leyline 文件");
        }
        var isGood = root.TryGetProperty("artifacts", out var artifactArray)
                     && artifactArray.ValueKind == JsonValueKind.Array;
        if (!isGood)
        {
            throw new WishFiles.WishFileException("这个文件里没有圣遗物（artifacts）。祈愿 UIGF 文件里没有圣遗物，请用原神优化器或其它支持 GOOD/Leyline 的工具导出。");
        }

        var uid = "";
        if (root.TryGetProperty("gi_player", out var player) && player.ValueKind == JsonValueKind.Object)
        {
            if (player.TryGetProperty("uid", out var u)) uid = u.ToString();
        }
        if (uid.Length == 0 && root.TryGetProperty("uid", out var topUid)) uid = topUid.ToString();

        var characters = new List<string>();
        var characterList = new List<GoodCharacter>();
        if (root.TryGetProperty("characters", out var chars) && chars.ValueKind == JsonValueKind.Array)
        {
            foreach (var c in chars.EnumerateArray())
            {
                if (c.ValueKind != JsonValueKind.Object) continue;
                var key = Str(c, "key");
                if (key.Length == 0) continue;
                characters.Add(key);
                var talent = c.TryGetProperty("talent", out var tl) && tl.ValueKind == JsonValueKind.Object ? tl : default;
                characterList.Add(new GoodCharacter
                {
                    Key = key,
                    Level = Int(c, "level"),
                    Constellation = Int(c, "constellation"),
                    Ascension = Int(c, "ascension"),
                    TalentAuto = talent.ValueKind == JsonValueKind.Object ? Int(talent, "auto") : 0,
                    TalentSkill = talent.ValueKind == JsonValueKind.Object ? Int(talent, "skill") : 0,
                    TalentBurst = talent.ValueKind == JsonValueKind.Object ? Int(talent, "burst") : 0,
                });
            }
        }

        var weaponList = new List<GoodWeapon>();
        if (root.TryGetProperty("weapons", out var weapons) && weapons.ValueKind == JsonValueKind.Array)
        {
            foreach (var w in weapons.EnumerateArray())
            {
                if (w.ValueKind != JsonValueKind.Object) continue;
                var key = Str(w, "key");
                if (key.Length == 0) continue;
                weaponList.Add(new GoodWeapon
                {
                    Key = key,
                    Level = Int(w, "level"),
                    Refinement = Int(w, "refinement"),
                    Rarity = Int(w, "rarity"),
                    Ascension = Int(w, "ascension"),
                    Location = Str(w, "location"),
                    Guid = Str(w, "gi_guid"),
                });
            }
        }

        var artifacts = new List<Artifact>();
        foreach (var e in artifactArray.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.Object) continue;
            var setKey = Str(e, "setKey");
            var slotKey = Str(e, "slotKey");
            if (setKey.Length == 0 || slotKey.Length == 0) continue;
            var artifact = new Artifact
            {
                SetKey = setKey,
                SlotKey = slotKey,
                Level = Int(e, "level"),
                Rarity = Int(e, "rarity"),
                MainStatKey = Str(e, "mainStatKey"),
                Location = Str(e, "location"),
                Guid = Str(e, "gi_guid"),
                Rolls = Str(e, "gi_rolls"),
            };
            // 副词条：取 substats；0 级圣遗物把未激活的放 unactivatedSubstats，一并收进。
            ReadSubstats(e, "substats", artifact);
            ReadSubstats(e, "unactivatedSubstats", artifact);
            artifacts.Add(artifact);
        }
        if (artifacts.Count == 0) throw new WishFiles.WishFileException("文件里没有可用的圣遗物");
        return new GoodArtifacts
        {
            Uid = uid,
            Artifacts = artifacts,
            Characters = characters,
            CharacterList = characterList,
            WeaponList = weaponList,
            Source = Str(root, "source"),
            Raw = json,
            FilePath = fileName,
        };
    }

    private static void ReadSubstats(JsonElement e, string name, Artifact artifact)
    {
        if (!e.TryGetProperty(name, out var list) || list.ValueKind != JsonValueKind.Array) return;
        foreach (var s in list.EnumerateArray())
        {
            if (s.ValueKind != JsonValueKind.Object) continue;
            var key = Str(s, "key");
            if (key.Length == 0) continue;
            double value = 0;
            if (s.TryGetProperty("value", out var v) && v.ValueKind == JsonValueKind.Number) value = v.GetDouble();
            else if (s.TryGetProperty("initialValue", out var iv) && iv.ValueKind == JsonValueKind.Number) value = iv.GetDouble();
            // 同一个词条（substats 与 unactivatedSubstats 可能重复）只收一次。
            if (artifact.Substats.Any(x => x.Key == key)) continue;
            artifact.Substats.Add(new ArtifactSubstat(key, value));
        }
    }

    private static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static int Int(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : 0;

    /// <summary>把当前内容（角色/武器/圣遗物）重新写成 GOOD v3，手动录入后保存用。</summary>
    public string ToJson()
    {
        var characters = CharacterList.Select(c => new
        {
            key = c.Key,
            level = c.Level,
            constellation = c.Constellation,
            ascension = c.Ascension,
            talent = new { auto = c.TalentAuto, skill = c.TalentSkill, burst = c.TalentBurst },
        }).ToList();
        var weapons = WeaponList.Select(w => new
        {
            key = w.Key,
            level = w.Level,
            refinement = w.Refinement,
            ascension = w.Ascension,
            location = w.Location,
            @lock = false,
            gi_guid = w.Guid,
        }).ToList();
        var artifacts = Artifacts.Select(a => new
        {
            setKey = a.SetKey,
            slotKey = a.SlotKey,
            level = a.Level,
            rarity = a.Rarity,
            mainStatKey = a.MainStatKey,
            location = a.Location,
            @lock = false,
            substats = a.Substats.Select(s => new { key = s.Key, value = s.Value }).ToList(),
            gi_guid = a.Guid,
        }).ToList();
        var root = new
        {
            format = "GOOD",
            version = 3,
            source = Source.Length > 0 ? Source : "原神抽卡数据导出",
            characters,
            weapons,
            artifacts,
            gi_player = new { uid = Uid },
        };
        return JsonSerializer.Serialize(root, new JsonSerializerOptions { WriteIndented = false });
    }
    /// <summary>把手上的圣遗物重新写成 GOOD v3（手动录入后保存用）。</summary>
    public static string ToGoodJson(string uid, IEnumerable<Artifact> artifacts, IEnumerable<string>? characterKeys = null)
    {
        var list = new List<object>();
        foreach (var a in artifacts)
        {
            list.Add(new
            {
                setKey = a.SetKey,
                slotKey = a.SlotKey,
                level = a.Level,
                rarity = a.Rarity,
                mainStatKey = a.MainStatKey,
                location = a.Location,
                @lock = false,
                substats = a.Substats.Select(s => new { key = s.Key, value = s.Value }).ToList(),
                gi_guid = a.Guid,
            });
        }
        var characters = (characterKeys ?? Array.Empty<string>()).Select(key => new { key }).ToList();
        var root = new
        {
            format = "GOOD",
            version = 3,
            source = "原神抽卡数据导出",
            characters,
            artifacts = list,
            gi_player = new { uid },
        };
        return JsonSerializer.Serialize(root, new JsonSerializerOptions { WriteIndented = false });
    }
}

/// <summary>圣遗物词条/部位的名称与显示规则。</summary>
public static class ArtifactStats
{
    public static readonly IReadOnlyList<string> Slots = new[] { "flower", "plume", "sands", "goblet", "circlet" };

    private static readonly Dictionary<string, (string Zh, string En, bool Percent)> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["hp"] = ("生命值", "HP", false),
        ["hp_"] = ("生命值", "HP%", true),
        ["atk"] = ("攻击力", "ATK", false),
        ["atk_"] = ("攻击力", "ATK%", true),
        ["def"] = ("防御力", "DEF", false),
        ["def_"] = ("防御力", "DEF%", true),
        ["eleMas"] = ("元素精通", "Elemental Mastery", false),
        ["enerRech_"] = ("元素充能效率", "Energy Recharge", true),
        ["critRate_"] = ("暴击率", "CRIT Rate", true),
        ["critDmg_"] = ("暴击伤害", "CRIT DMG", true),
        ["heal_"] = ("治疗加成", "Healing Bonus", true),
        ["phys_dmg_"] = ("物理伤害加成", "Physical DMG Bonus", true),
        ["anemo_dmg_"] = ("风元素伤害加成", "Anemo DMG Bonus", true),
        ["geo_dmg_"] = ("岩元素伤害加成", "Geo DMG Bonus", true),
        ["electro_dmg_"] = ("雷元素伤害加成", "Electro DMG Bonus", true),
        ["hydro_dmg_"] = ("水元素伤害加成", "Hydro DMG Bonus", true),
        ["pyro_dmg_"] = ("火元素伤害加成", "Pyro DMG Bonus", true),
        ["cryo_dmg_"] = ("冰元素伤害加成", "Cryo DMG Bonus", true),
        ["dendro_dmg_"] = ("草元素伤害加成", "Dendro DMG Bonus", true),
    };

    private static readonly Dictionary<string, (string Zh, string En)> SlotNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["flower"] = ("生之花", "Flower of Life"),
        ["plume"] = ("死之羽", "Plume of Death"),
        ["sands"] = ("时之沙", "Sands of Eon"),
        ["goblet"] = ("空之杯", "Goblet of Eonothem"),
        ["circlet"] = ("理之冠", "Circlet of Logos"),
    };

    public static string NameZh(string key) => Names.TryGetValue(key, out var v) ? v.Zh : key;
    public static string NameEn(string key) => Names.TryGetValue(key, out var v) ? v.En : key;
    public static bool IsPercent(string key) => Names.TryGetValue(key, out var v) && v.Percent;
    public static string SlotZh(string key) => SlotNames.TryGetValue(key, out var v) ? v.Zh : key;
    public static string SlotEn(string key) => SlotNames.TryGetValue(key, out var v) ? v.En : key;

    /// <summary>五星 +20 主词条满值，用于"含主词条双爆"的可选计算。</summary>
    public static double FiveStarMaxMain(string key) => key switch
    {
        "hp" => 4780,
        "atk" => 311,
        "hp_" => 46.6,
        "atk_" => 46.6,
        "def_" => 58.3,
        "eleMas" => 187,
        "enerRech_" => 51.8,
        "critRate_" => 31.1,
        "critDmg_" => 62.2,
        "heal_" => 35.9,
        _ => 0,
    };
}
