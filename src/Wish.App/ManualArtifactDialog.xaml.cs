// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Wish.Core;

namespace Wish.App;

/// <summary>手动录入一件圣遗物的小窗口。</summary>
public partial class ManualArtifactDialog : Window
{
    private readonly GameData _game;
    private readonly List<(ComboBox Stat, TextBox Value)> _substatRows = new();

    public ManualArtifactDialog(GameData game)
    {
        InitializeComponent();
        _game = game;
        SetBox.ItemsSource = game.ArtifactSets.Values.OrderBy(s => s.NameZh).ToList();
        SetBox.DisplayMemberPath = "NameZh";
        SlotBox.ItemsSource = ArtifactStats.Slots.Select(ArtifactStats.SlotZh).ToList();
        SlotBox.SelectedIndex = 0;
        MainBox.ItemsSource = StatKeys();
        MainBox.SelectedIndex = 0;
        SetBox.SelectionChanged += (_, _) => UpdatePreview();
        SlotBox.SelectionChanged += (_, _) => { UpdatePreview(); };
        MainBox.SelectionChanged += (_, _) => UpdatePreview();
        LevelBox.SelectionChanged += (_, _) => UpdatePreview();
        BuildSubstatRows();
        UpdatePreview();
    }

    /// <summary>无界面自检：构造一次，检查 XAML 与控件绑定不炸。</summary>
    public static bool SelfTest()
    {
        try
        {
            var dialog = new ManualArtifactDialog(GameData.Load());
            dialog.Close();
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static void ShowFor(MainViewModel vm)
    {
        var dialog = new ManualArtifactDialog(vm.Game) { Owner = Application.Current.MainWindow };
        if (dialog.ShowDialog() != true || dialog.Result is null) return;
        vm.AddManualArtifact(dialog.Result);
    }

    public Artifact? Result { get; private set; }

    private static IReadOnlyList<string> StatKeys() => new[]
    {
        "critRate_", "critDmg_", "atk_", "hp_", "def_", "eleMas", "enerRech_",
        "atk", "hp", "def", "heal_", "phys_dmg_", "anemo_dmg_", "geo_dmg_",
        "electro_dmg_", "hydro_dmg_", "pyro_dmg_", "cryo_dmg_", "dendro_dmg_",
    };

    private void BuildSubstatRows()
    {
        _substatRows.Clear();
        SubstatPanel.Children.Clear();
        for (var i = 0; i < 4; i++)
        {
            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var stat = new ComboBox
            {
                Style = (Style)FindResource("Combo"),
                ItemsSource = StatKeys().Select(ArtifactStats.NameZh).ToList(),
                IsEditable = false,
            };
            if (i < StatKeys().Count) stat.SelectedIndex = Math.Min(i, StatKeys().Count - 1);
            var value = new TextBox
            {
                Style = (Style)FindResource("SearchBox"),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalContentAlignment = VerticalAlignment.Center,
                Text = "0",
            };
            value.TextChanged += (_, _) => UpdatePreview();
            stat.SelectionChanged += (_, _) => UpdatePreview();
            Grid.SetColumn(stat, 0);
            Grid.SetColumn(value, 1);
            row.Children.Add(stat);
            row.Children.Add(value);
            SubstatPanel.Children.Add(row);
            _substatRows.Add((stat, value));
        }
    }

    private string CurrentMainKey() => StatKeys()[Math.Max(0, MainBox.SelectedIndex)];

    private Artifact Build()
    {
        var set = SetBox.SelectedItem as ArtifactSetInfo;
        var artifact = new Artifact
        {
            SetKey = set?.Key ?? "GladiatorsFinale",
            SlotKey = ArtifactStats.Slots[Math.Max(0, SlotBox.SelectedIndex)],
            Level = int.Parse(((ComboBoxItem)LevelBox.SelectedItem).Content.ToString()!.TrimStart('+'), CultureInfo.InvariantCulture),
            Rarity = 5,
            MainStatKey = CurrentMainKey(),
        };
        foreach (var (stat, value) in _substatRows)
        {
            var key = StatKeys()[Math.Max(0, stat.SelectedIndex)];
            if (!double.TryParse(value.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || number <= 0)
            {
                // 允许中文小数点的输入
                if (!double.TryParse(value.Text.Replace('。', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out number) || number <= 0)
                {
                    continue;
                }
            }
            artifact.Substats.Add(new ArtifactSubstat(key, number));
        }
        return artifact;
    }

    private void UpdatePreview()
    {
        var artifact = Build();
        var score = ArtifactScoring.Score(artifact, ArtifactArchetype.Dps);
        PreviewText.Text = $"双爆分 {score.CritValue:0.0} · 有效词条 {score.EffectiveRolls:0.0} · 评分 {score.Percent:0}（{score.Grade}）";
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        var artifact = Build();
        if (artifact.Substats.Count == 0)
        {
            MessageBox.Show("至少要填一条副词条。", "原神数据分析", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        Result = artifact;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
