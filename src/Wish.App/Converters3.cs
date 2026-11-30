// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System;
using System.Globalization;
using System.Windows.Data;

namespace Wish.App;

/// <summary>物品名 + 星级 → "名字  ★★★"（多值绑定）。</summary>
public sealed class NameWithStarsConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length < 2) return "";
        var name = values[0] as string ?? "";
        var rank = values[1] is int r ? r : 0;
        return name + "  " + new string('★', Math.Clamp(rank, 0, 5));
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
