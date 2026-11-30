// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System;
using System.Globalization;
using System.Windows.Data;

namespace Wish.App;

/// <summary>账号 UID 与条数 → "UID · N 条"（下拉的选中项与列表项共用）。</summary>
public sealed class AccountLabelConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length < 2) return "";
        var uid = values[0] as string ?? "";
        var count = values[1] is int n ? n : 0;
        return $"{uid}  ·  {count} 条";
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
