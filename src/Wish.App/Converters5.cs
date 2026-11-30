// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace Wish.App;

/// <summary>评分等级 → 颜色（S 金、A 紫、B 蓝、C 灰）。</summary>
public sealed class GradeBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        "S" => new SolidColorBrush(Color.FromRgb(0xFF, 0xC9, 0x6B)),
        "A" => new SolidColorBrush(Color.FromRgb(0xC7, 0x9B, 0xFF)),
        "B" => new SolidColorBrush(Color.FromRgb(0x7F, 0xD4, 0xFF)),
        _ => new SolidColorBrush(Color.FromRgb(0x93, 0xA2, 0xBE)),
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
