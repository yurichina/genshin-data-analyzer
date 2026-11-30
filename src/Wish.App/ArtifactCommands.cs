// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using Wish.Core;

namespace Wish.App;

/// <summary>圣遗物相关的界面命令：导入 GOOD/Leyline、手动录入。</summary>
public sealed partial class CommandsVm
{
    public AsyncCommand ImportGood { get; private set; } = null!;
    public RelayCommand ManualArtifact { get; private set; } = null!;

    private void InitArtifactCommands()
    {
        ImportGood = new AsyncCommand(ImportGoodAsync, () => !_vm.Busy);
        ManualArtifact = new RelayCommand(() => ManualArtifactDialog.ShowFor(_vm));
    }

    private async Task ImportGoodAsync()
    {
        var path = Shell?.PickOpenJson();
        if (path is null) return;
        try
        {
            _vm.SetBusy($"正在读取 {Path.GetFileName(path)}…");
            var text = await File.ReadAllTextAsync(path).ConfigureAwait(true);
            var good = GoodArtifacts.Parse(text, path);
            _vm.SetGood(good, Path.GetFileName(path));
            _vm.ClearBusy($"已导入 {good.Artifacts.Count} 件圣遗物、{good.CharacterList.Count} 名角色、{good.WeaponList.Count} 把武器（UID {good.Uid}）");
        }
        catch (Exception e)
        {
            _vm.ClearBusy();
            MessageBox.Show($"导入失败：{e.Message}", "原神数据分析", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
