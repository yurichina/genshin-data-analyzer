// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Data;
using Wish.Core;

namespace Wish.App;

/// <summary>一件圣遗物在界面上的样子。</summary>
public sealed class ArtifactVm
{
    public ArtifactVm(Artifact artifact, ArtifactScore score, GameData game, ArtifactArchetype archetype)
    {
        Artifact = artifact;
        Score = score;
        var set = game.ArtifactSets.TryGetValue(artifact.SetKey, out var info) ? info : null;
        SetName = set?.NameZh ?? artifact.SetKey;
        SetInitial = SetName.Length > 0 ? SetName[..1] : "?";
        SetIcon = set?.Icon ?? "";
        Slot = artifact.SlotZh;
        MainStat = artifact.MainStatZh;
        Substats = string.Join("  ", artifact.Substats.Select(s => $"{s.NameZh}+{s.ValueText}"));
        CritValue = score.CritValue.ToString("0.0");
        EffectiveRolls = score.EffectiveRolls.ToString("0.0");
        Percent = score.Percent.ToString("0");
        Grade = score.Grade;
        Character = artifact.CharacterName(game);
        LocationKey = artifact.Location;
        Archetype = archetype.NameZh();
        Level = artifact.Level;
        Rarity = artifact.Rarity;
        Stars = new string('★', Math.Clamp(artifact.Rarity, 1, 5));
        Equipped = artifact.Location.Length > 0;
        SetKey = artifact.SetKey;
        MainStatKey = artifact.MainStatKey;
        Tip = $"{Stars}  +{artifact.Level}\n主词条：{MainStat}\n{Substats}\n双爆 {score.CritValue:0.0} · 评分 {score.Percent:0}（{score.Grade}）";
    }

    public Artifact Artifact { get; }
    public ArtifactScore Score { get; }
    public string SetName { get; }
    public string SetInitial { get; }
    public string SetIcon { get; }
    public string SetKey { get; }
    public string Slot { get; }
    public string MainStat { get; }
    public string MainStatKey { get; }
    public string Substats { get; }
    public string CritValue { get; }
    public string EffectiveRolls { get; }
    public string Percent { get; }
    public string Grade { get; }
    public string Character { get; }
    public string LocationKey { get; }
    public string Archetype { get; }
    public int Level { get; }
    public int Rarity { get; }
    public string Stars { get; }
    public bool Equipped { get; }
    public string LevelText => $"+{Level}";
    public string Tip { get; } = "";
}

/// <summary>账号里的一个角色（来自 GOOD）。</summary>
public sealed class CharacterVm
{
    public CharacterVm(GoodCharacter character, GameData game, string weaponName)
    {
        var item = game.Items.Values.FirstOrDefault(i => i.IsCharacter && string.Equals(i.Key, character.Key, StringComparison.OrdinalIgnoreCase));
        Name = item?.NameZh ?? character.Key;
        Icon = item?.Icon ?? "";
        Rarity = item?.Rarity ?? 0;
        Level = character.Level;
        Constellation = character.Constellation;
        Talents = $"{character.TalentAuto}/{character.TalentSkill}/{character.TalentBurst}";
        WeaponName = weaponName;
        Key = character.Key;
        Stars = new string('★', Math.Clamp(Rarity, 1, 5));
        Tip = $"Lv.{Level} · {ConstellationText} · 天赋 {Talents}\n武器：{(WeaponName.Length > 0 ? WeaponName : "未装备")}";
    }

    public string Name { get; }
    public string Icon { get; }
    public int Rarity { get; }
    public string Stars { get; }
    public int Level { get; }
    public int Constellation { get; }
    public string Talents { get; }
    public string WeaponName { get; }
    public string Key { get; }
    public string LevelText => $"Lv.{Level}";
    public string ConstellationText => Constellation <= 0 ? "0命" : $"{Constellation}命";
    public string Tip { get; } = "";
}

/// <summary>账号里的一把武器（来自 GOOD）。</summary>
public sealed class WeaponVm
{
    public WeaponVm(GoodWeapon weapon, GameData game, string ownerName)
    {
        var item = game.Items.Values.FirstOrDefault(i => !i.IsCharacter && string.Equals(i.Key, weapon.Key, StringComparison.OrdinalIgnoreCase));
        Name = item?.NameZh ?? weapon.Key;
        Icon = item?.Icon ?? "";
        Rarity = item?.Rarity ?? 0;
        Level = weapon.Level;
        Refinement = weapon.Refinement;
        Owner = ownerName;
        Key = weapon.Key;
        Stars = new string('★', Math.Clamp(Rarity, 1, 5));
        WeaponType = WeaponTypes.Of(item?.Id ?? 0);
        Tip = $"{Stars}  Lv.{Level} · 精炼{Refinement}\n类型：{WeaponType}\n装备：{(Owner.Length > 0 ? Owner : "未装备")}";
    }

    public string Name { get; }
    public string Icon { get; }
    public int Rarity { get; }
    public string Stars { get; }
    public int Level { get; }
    public int Refinement { get; }
    public string Owner { get; }
    public string Key { get; }
    public string WeaponType { get; } = "";
    public string LevelText => $"Lv.{Level}";
    public string RefinementText => Refinement <= 0 ? "" : $"精炼{Refinement}";
    public string Tip { get; } = "";
    public bool Equipped => Owner.Length > 0;
}
/// <summary>按武器 id 判断武器类型（单手剑/双手剑/长柄/弓/法器）。</summary>
public static class WeaponTypes
{
    public static string Of(int itemId) => (itemId / 1000) switch
    {
        11 => "单手剑",
        12 => "双手剑",
        13 => "长柄武器",
        14 => "弓",
        15 => "法器",
        _ => "",
    };
}
/// <summary>角色筛选下拉项。</summary>
public sealed record ArtifactCharacterVm(string Key, string Name, int Count)
{
    public string Display => $"{Name}（{Count}）";
    public override string ToString() => Display;
}

/// <summary>圣遗物页：导入 GOOD/Leyline、手动录入、评分与排序。</summary>
public sealed partial class MainViewModel
{
    private ArtifactStore _artifactStore = new(AppPaths.ArtifactDir);
    private GoodArtifacts? _good;
    private readonly Dictionary<string, string> _archetypes = new(StringComparer.OrdinalIgnoreCase);
    private List<ArtifactVm> _artifactRows = new();
    private string _artifactUid = "";
    private string _artifactCharacter = "全部";
    private string _archetypeName = "输出（双暴）";
    private string _artifactSearch = "";
    private int _excellentCount;
    private string _artifactSource = "";
    private DateTime _artifactImportedAt = DateTime.Now;

    public ObservableCollection<string> ArtifactUidOptions { get; } = new();
    public ObservableCollection<string> ArtifactCharacterOptions { get; } = new();
    public ObservableCollection<CharacterVm> CharacterRows { get; } = new();
    public ObservableCollection<WeaponVm> WeaponRows { get; } = new();
    public bool HasCharacters => CharacterRows.Count > 0;
    public bool HasWeapons => WeaponRows.Count > 0;
    public string CharacterSummary => CharacterRows.Count == 0
        ? "还没有角色数据"
        : $"{CharacterRows.Count} 名角色 · 平均等级 {CharacterRows.Average(c => c.Level):0}";
    public string WeaponSummary => WeaponRows.Count == 0
        ? "还没有武器数据"
        : $"{WeaponRows.Count} 把武器 · 已装备 {WeaponRows.Count(w => w.Equipped)} 把";
    public ObservableCollection<ArtifactCharacterVm> ArtifactCharacters { get; } = new();
    public IReadOnlyList<string> ArchetypeOptions => ArtifactScoring.ArchetypeNames;
    public ListCollectionView ArtifactRows { get; private set; } = new(new List<ArtifactVm>());

    public string ArtifactUid
    {
        get => _artifactUid;
        set
        {
            if (value == _artifactUid) return;
            _artifactUid = value;
            LoadArtifactsFromStore();
            OnPropertyChanged();
        }
    }

    public string ArtifactCharacter
    {
        get => _artifactCharacter;
        set
        {
            if (value == _artifactCharacter) return;
            _artifactCharacter = value;
            SyncArchetypeCombo();
            RescoreArtifacts();
            OnPropertyChanged();
        }
    }

    public string ArchetypeName
    {
        get => _archetypeName;
        set
        {
            if (value == _archetypeName) return;
            _archetypeName = value;
            // 选中的角色单独记住口径；"全部"时作为全局默认。
            if (_artifactCharacter.Length > 0 && !_artifactCharacter.StartsWith("全部", StringComparison.Ordinal))
            {
                var key = ArtifactCharacters.FirstOrDefault(c => c.Display == _artifactCharacter)?.Key;
                if (key is not null) _archetypes[key] = value;
                SaveArchetypes();
            }
            RescoreArtifacts();
            OnPropertyChanged();
        }
    }

    public string ArtifactSearch
    {
        get => _artifactSearch;
        set
        {
            _artifactSearch = value;
            ArtifactRows.Refresh();
            OnPropertyChanged();
        }
    }

    public string ArtifactSummary => _good is null
        ? "还没有圣遗物数据"
        : $"{_good.Artifacts.Count} 件 · 已装备 {_good.Artifacts.Count(a => a.Location.Length > 0)} 件 · S/A 级 {_excellentCount} 件";

    public string ArtifactSourceText => _good is null
        ? "导入 GOOD/Leyline 文件，或手动录入"
        : $"UID {_artifactUid} · {(_artifactSource.Length > 0 ? _artifactSource : _good.Source)} · {_artifactImportedAt:yyyy-MM-dd HH:mm} 导入";

    public string ArtifactEmptyHint => _good is null
        ? "圣遗物数据来自原神优化器等工具导出的 GOOD / Leyline 文件。抽卡记录（UIGF）里没有圣遗物。"
        : "";

    public bool HasArtifacts => _good is not null && _good.Artifacts.Count > 0;

    private void InitArtifacts()
    {
        // 和祈愿数据放在同一个数据目录，避免"数据一半在 A、一半在 B"。
        _artifactStore = new ArtifactStore(Path.Combine(_settings.DataDir, "good"));
        LoadArchetypes();
        ArtifactRows = new ListCollectionView(new List<ArtifactVm>()) { Filter = FilterArtifact };
        RefreshArtifactUids();
    }

    private void RefreshArtifactUids()
    {
        ArtifactUidOptions.Clear();
        foreach (var uid in _artifactStore.ListUids()) ArtifactUidOptions.Add(uid);
        if (_artifactUid.Length == 0 && ArtifactUidOptions.Count > 0)
        {
            _artifactUid = ArtifactUidOptions[0];
            LoadArtifactsFromStore();
        }
        OnPropertyChanged(nameof(ArtifactUid));
    }

    private void LoadArtifactsFromStore()
    {
        _good = null;
        if (_artifactUid.Length > 0) _good = _artifactStore.LoadLatest(_artifactUid);
        ApplyArtifacts(_artifactUid, "本地缓存");
    }

    /// <summary>导入/读取后调用：保存原始 GOOD 并刷新页面。</summary>
    public void ApplyArtifacts(string uid, string source, bool persist = false)
    {
        if (uid.Length == 0) uid = "unknown";
        _artifactUid = uid;
        _artifactSource = source;
        _artifactImportedAt = DateTime.Now;
        if (persist && _good is not null)
        {
            _artifactStore.Save(uid, _good.Raw);
            if (!ArtifactUidOptions.Contains(uid)) ArtifactUidOptions.Insert(0, uid);
        }
        _excellentCount = 0;
        BuildArtifactRows();
        BuildAccountRows();
        OnPropertyChanged(nameof(ArtifactUid));
        OnPropertyChanged(nameof(ArtifactSummary));
        OnPropertyChanged(nameof(ArtifactSourceText));
        OnPropertyChanged(nameof(ArtifactEmptyHint));
        OnPropertyChanged(nameof(HasArtifacts));
    }

    public void SetGood(GoodArtifacts good, string source, bool persist = true)
    {
        _good = good;
        ApplyArtifacts(good.Uid.Length > 0 ? good.Uid : "unknown", source, persist);
    }

    private void BuildAccountRows()
    {
        CharacterRows.Clear();
        WeaponRows.Clear();
        if (_good is not null)
        {
            var weaponsByOwner = _good.WeaponList
                .Where(w => w.Location.Length > 0)
                .GroupBy(w => w.Location, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            var characterNames = _good.CharacterList.ToDictionary(
                c => c.Key,
                c => _data.Items.Values.FirstOrDefault(i => i.IsCharacter && string.Equals(i.Key, c.Key, StringComparison.OrdinalIgnoreCase))?.NameZh ?? c.Key,
                StringComparer.OrdinalIgnoreCase);
            foreach (var character in _good.CharacterList.OrderByDescending(c => c.Level).ThenBy(c => c.Key))
            {
                var weaponName = "";
                if (weaponsByOwner.TryGetValue(character.Key, out var weapon))
                {
                    var item = _data.Items.Values.FirstOrDefault(i => !i.IsCharacter && string.Equals(i.Key, weapon.Key, StringComparison.OrdinalIgnoreCase));
                    weaponName = item?.NameZh ?? weapon.Key;
                }
                CharacterRows.Add(new CharacterVm(character, _data, weaponName));
            }
            foreach (var weapon in _good.WeaponList.OrderByDescending(w => w.Rarity).ThenByDescending(w => w.Level).ThenBy(w => w.Key))
            {
                var owner = weapon.Location.Length > 0 && characterNames.TryGetValue(weapon.Location, out var name) ? name : "";
                WeaponRows.Add(new WeaponVm(weapon, _data, owner));
            }
        }
        OnPropertyChanged(nameof(CharacterRows));
        OnPropertyChanged(nameof(WeaponRows));
        OnPropertyChanged(nameof(HasCharacters));
        OnPropertyChanged(nameof(HasWeapons));
        OnPropertyChanged(nameof(CharacterSummary));
        OnPropertyChanged(nameof(WeaponSummary));
    }
    private void BuildArtifactRows()
    {
        _artifactRows = new List<ArtifactVm>();
        ArtifactCharacters.Clear();
        if (_good is not null)
        {
            var archetype = ArtifactScoring.ArchetypeOf(DefaultArchetypeFor(""));
            foreach (var artifact in _good.Artifacts)
            {
                var type = ArtifactScoring.ArchetypeOf(ArchetypeFor(artifact.Location));
                var score = ArtifactScoring.Score(artifact, type);
                var vm = new ArtifactVm(artifact, score, _data, type);
                _artifactRows.Add(vm);
                if (vm.Grade is "S" or "A") _excellentCount++;
            }
            // 角色列表（按装备数量排序，未装备的放最后）
            var groups = _artifactRows
                .GroupBy(a => a.LocationKey, StringComparer.OrdinalIgnoreCase)
                .Select(g => new ArtifactCharacterVm(g.Key, g.First().Character, g.Count()))
                .OrderByDescending(g => g.Key.Length > 0)
                .ThenByDescending(g => g.Count)
                .ThenBy(g => g.Name)
                .ToList();
            ArtifactCharacters.Add(new ArtifactCharacterVm("", "全部", _artifactRows.Count));
            foreach (var g in groups) ArtifactCharacters.Add(g);
        }
        ArtifactCharacterOptions.Clear();
        foreach (var c in ArtifactCharacters) ArtifactCharacterOptions.Add(c.Display);
        _artifactCharacter = ArtifactCharacters.FirstOrDefault()?.Display ?? "全部（0）";
        SyncArchetypeCombo();
        _artifactRows = _artifactRows.OrderByDescending(a => a.Score.Percent).ThenBy(a => a.SetName).ToList();
        ArtifactRows = new ListCollectionView(_artifactRows.ToList()) { Filter = FilterArtifact };
        OnPropertyChanged(nameof(ArtifactRows));
        OnPropertyChanged(nameof(ArtifactSummary));
        OnPropertyChanged(nameof(ArtifactSourceText));
        OnPropertyChanged(nameof(ArtifactEmptyHint));
        OnPropertyChanged(nameof(HasArtifacts));
        OnPropertyChanged(nameof(ArtifactCharacter));
    }

    private bool FilterArtifact(object item)
    {
        if (item is not ArtifactVm row) return false;
        if (_artifactCharacter.Length > 0 && !_artifactCharacter.StartsWith("全部", StringComparison.Ordinal))
        {
            var chosen = ArtifactCharacters.FirstOrDefault(c => c.Display == _artifactCharacter);
            if (chosen is not null && !string.Equals(row.LocationKey, chosen.Key, StringComparison.OrdinalIgnoreCase)) return false;
        }
        if (_artifactSearch.Length > 0)
        {
            var text = $"{row.SetName}{row.Slot}{row.MainStat}{row.Substats}{row.Character}";
            if (text.IndexOf(_artifactSearch, StringComparison.OrdinalIgnoreCase) < 0) return false;
        }
        return true;
    }

    private void RescoreArtifacts()
    {
        _excellentCount = 0;
        var rebuilt = new List<ArtifactVm>();
        foreach (var row in _artifactRows)
        {
            var type = ArtifactScoring.ArchetypeOf(ArchetypeFor(row.LocationKey));
            var score = ArtifactScoring.Score(row.Artifact, type);
            var vm = new ArtifactVm(row.Artifact, score, _data, type);
            rebuilt.Add(vm);
            if (vm.Grade is "S" or "A") _excellentCount++;
        }
        _artifactRows = rebuilt;
        _artifactRows = _artifactRows.OrderByDescending(a => a.Score.Percent).ThenBy(a => a.SetName).ToList();
        ArtifactRows = new ListCollectionView(_artifactRows.ToList()) { Filter = FilterArtifact };
        OnPropertyChanged(nameof(ArtifactRows));
        OnPropertyChanged(nameof(ArtifactSummary));
    }

    /// <summary>当前选中角色（"全部"用全局默认）的评分口径。</summary>
    private string DefaultArchetypeFor(string characterKey)
    {
        if (characterKey.Length > 0 && _archetypes.TryGetValue(characterKey, out var saved)) return saved;
        return _archetypeName;
    }

    private string ArchetypeFor(string characterKey) =>
        characterKey.Length > 0 && _archetypes.TryGetValue(characterKey, out var saved) ? saved : _archetypeName;

    private void SyncArchetypeCombo()
    {
        var key = ArtifactCharacters.FirstOrDefault(c => c.Display == _artifactCharacter)?.Key ?? "";
        _archetypeName = DefaultArchetypeFor(key);
        OnPropertyChanged(nameof(ArchetypeName));
    }

    private void LoadArchetypes()
    {
        try
        {
            var path = Path.Combine(AppPaths.DataDir, "artifact-archetypes.json");
            if (!File.Exists(path)) return;
            var map = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
            if (map is null) return;
            foreach (var pair in map) _archetypes[pair.Key] = pair.Value;
        }
        catch
        {
            // 读不出来就用默认
        }
    }

    private void SaveArchetypes()
    {
        try
        {
            File.WriteAllText(Path.Combine(AppPaths.DataDir, "artifact-archetypes.json"),
                JsonSerializer.Serialize(_archetypes, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // 保存失败不影响评分
        }
    }

    // ---------- 给命令用 ----------

    public ArtifactStore ArtifactStore => _artifactStore;

    public void AddManualArtifact(Artifact artifact)
    {
        if (_good is null)
        {
            _good = GoodArtifacts.Parse(GoodArtifacts.ToGoodJson("manual", new[] { artifact }), "manual");
        }
        else
        {
            _good.Artifacts.Add(artifact);
            _good = GoodArtifacts.Parse(_good.ToJson(), "manual");
        }
        var uid = _good.Uid.Length > 0 ? _good.Uid : "manual";
        _artifactUid = uid;
        _artifactStore.Save(uid, _good.Raw);
        if (!ArtifactUidOptions.Contains(uid)) ArtifactUidOptions.Insert(0, uid);
        _artifactSource = "手动录入";
        BuildArtifactRows();
        OnPropertyChanged(nameof(ArtifactUid));
    }

    /// <summary>某角色身上的圣遗物（用于详情页）。</summary>
    public IReadOnlyList<ArtifactVm> ArtifactsOf(string characterKey) =>
        _artifactRows.Where(a => string.Equals(a.LocationKey, characterKey, StringComparison.OrdinalIgnoreCase)).ToList();

    public (double Total, double Average, int Count) ArtifactScoreOf(string characterKey)
    {
        var rows = ArtifactsOf(characterKey);
        return rows.Count == 0
            ? (0, 0, 0)
            : (rows.Sum(r => r.Score.Percent), rows.Average(r => r.Score.Percent), rows.Count);
    }
    public GameData Game => _data;
}
