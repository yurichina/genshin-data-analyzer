// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

namespace Wish.Core;

/// <summary>圣遗物评分口径（按角色定位给的词条权重模板）。</summary>
public enum ArtifactArchetype
{
    Dps,
    Em,
    Hp,
    Def,
    Er,
    Heal,
}

/// <summary>一件圣遗物的评分结果。</summary>
public sealed record ArtifactScore(
    double CritValue,
    double CritValueWithMain,
    double EffectiveRolls,
    double WeightedRolls,
    double Percent,
    string Grade)
{
    public string PercentText => Percent.ToString("0") ;
}

/// <summary>
/// 圣遗物评分，按社区通用的两套口径实现：
/// 1) 双爆分 = 暴击率 × 2 + 暴击伤害（只算副词条；可选把理之冠主词条计入）；
/// 2) 有效词条分 = Σ(副词条数值 ÷ 单条平均值 × 权重)，再按 5★ 最多 9 条强化折算成百分比。
/// 权重参考米游社/提瓦特小助手一类工具的"角色定位"模板（输出/精通/生命/防御/充能/治疗）。
/// </summary>
public static class ArtifactScoring
{
    /// <summary>五星副词条单条平均强化量（社区常用值，用于把数值折成"词条数"）。</summary>
    private static readonly Dictionary<string, double> RollAverage = new(StringComparer.OrdinalIgnoreCase)
    {
        ["critRate_"] = 3.3,
        ["critDmg_"] = 6.6,
        ["atk_"] = 4.96,
        ["hp_"] = 4.96,
        ["def_"] = 6.2,
        ["eleMas"] = 19.8,
        ["enerRech_"] = 5.5,
        ["atk"] = 16.5,
        ["hp"] = 253.9,
        ["def"] = 19.7,
    };

    private static readonly Dictionary<ArtifactArchetype, Dictionary<string, double>> Weights = new()
    {
        // 输出：双暴 > 攻击% > 精通/充能 > 小攻击
        [ArtifactArchetype.Dps] = W(critRate_: 100, critDmg_: 100, atk_: 75, eleMas: 25, enerRech_: 25, atk: 10, hp_: 0, def_: 0, hp: 0, def: 0),
        // 精通反应
        [ArtifactArchetype.Em] = W(eleMas: 100, enerRech_: 50, critRate_: 30, critDmg_: 30, atk_: 25, hp_: 20),
        // 生命
        [ArtifactArchetype.Hp] = W(hp_: 100, critRate_: 50, critDmg_: 50, enerRech_: 50, eleMas: 20, hp: 10, atk_: 10),
        // 防御
        [ArtifactArchetype.Def] = W(def_: 100, critRate_: 50, critDmg_: 50, enerRech_: 50, def: 10),
        // 充能辅助
        [ArtifactArchetype.Er] = W(enerRech_: 100, hp_: 40, def_: 40, atk_: 40, critRate_: 25, critDmg_: 25, eleMas: 25),
        // 治疗
        [ArtifactArchetype.Heal] = W(heal_: 100, hp_: 100, enerRech_: 75, critRate_: 25, critDmg_: 25, eleMas: 20),
    };

    private static Dictionary<string, double> W(
        double critRate_ = 0, double critDmg_ = 0, double atk_ = 0, double hp_ = 0, double def_ = 0,
        double eleMas = 0, double enerRech_ = 0, double atk = 0, double hp = 0, double def = 0, double heal_ = 0) =>
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["critRate_"] = critRate_,
            ["critDmg_"] = critDmg_,
            ["atk_"] = atk_,
            ["hp_"] = hp_,
            ["def_"] = def_,
            ["eleMas"] = eleMas,
            ["enerRech_"] = enerRech_,
            ["atk"] = atk,
            ["hp"] = hp,
            ["def"] = def,
            ["heal_"] = heal_,
        };

    public static string NameZh(this ArtifactArchetype archetype) => archetype switch
    {
        ArtifactArchetype.Dps => "输出（双暴）",
        ArtifactArchetype.Em => "精通反应",
        ArtifactArchetype.Hp => "生命",
        ArtifactArchetype.Def => "防御",
        ArtifactArchetype.Er => "充能辅助",
        ArtifactArchetype.Heal => "治疗",
        _ => "",
    };

    public static IReadOnlyList<string> ArchetypeNames { get; } = new[]
    {
        "输出（双暴）", "精通反应", "生命", "防御", "充能辅助", "治疗",
    };

    public static ArtifactArchetype ArchetypeOf(string name) => name switch
    {
        "精通反应" => ArtifactArchetype.Em,
        "生命" => ArtifactArchetype.Hp,
        "防御" => ArtifactArchetype.Def,
        "充能辅助" => ArtifactArchetype.Er,
        "治疗" => ArtifactArchetype.Heal,
        _ => ArtifactArchetype.Dps,
    };

    public static double Weight(ArtifactArchetype archetype, string statKey) =>
        Weights[archetype].TryGetValue(statKey, out var w) ? w : 0;

    /// <summary>评分。<paramref name="includeMainCrit"/> 为真时把理之冠的暴击主词条计入双爆分。</summary>
    public static ArtifactScore Score(Artifact artifact, ArtifactArchetype archetype, bool includeMainCrit = false)
    {
        double critRate = 0, critDmg = 0, effective = 0, weighted = 0;
        foreach (var sub in artifact.Substats)
        {
            var key = sub.Key;
            if (key.Equals("critRate_", StringComparison.OrdinalIgnoreCase)) critRate += sub.Value;
            if (key.Equals("critDmg_", StringComparison.OrdinalIgnoreCase)) critDmg += sub.Value;
            var average = RollAverage.TryGetValue(key, out var avg) ? avg : 0;
            if (average <= 0) continue;
            var rolls = sub.Value / average;
            var weight = Weight(archetype, key);
            if (weight <= 0) continue;
            effective += rolls;
            weighted += rolls * weight / 100.0;
        }

        var maxRolls = artifact.Rarity >= 5 ? 9.0 : artifact.Rarity == 4 ? 8.0 : 6.0;
        var percent = Math.Clamp(weighted / maxRolls * 100.0, 0, 120);
        var cv = critRate * 2 + critDmg;
        var cvMain = cv;
        if (includeMainCrit && artifact.SlotKey.Equals("circlet", StringComparison.OrdinalIgnoreCase))
        {
            if (artifact.MainStatKey.Equals("critRate_", StringComparison.OrdinalIgnoreCase)) cvMain += ArtifactStats.FiveStarMaxMain("critRate_") * 2 * artifact.Level / 20.0;
            else if (artifact.MainStatKey.Equals("critDmg_", StringComparison.OrdinalIgnoreCase)) cvMain += ArtifactStats.FiveStarMaxMain("critDmg_") * artifact.Level / 20.0;
        }
        return new ArtifactScore(cv, cvMain, effective, weighted, percent, GradeOf(percent));
    }

    private static string GradeOf(double percent) => percent switch
    {
        >= 80 => "S",
        >= 60 => "A",
        >= 40 => "B",
        >= 25 => "C",
        _ => "D",
    };
}
