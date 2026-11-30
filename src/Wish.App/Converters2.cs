// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using Wish.Core;

namespace Wish.App;

/// <summary>池子枚举 → RadioButton 的 IsChecked（parameter 是池子序号）。</summary>
public sealed class PoolCheckedConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not PoolKey pool || parameter is not string s) return false;
        return (int)pool == (int.TryParse(s, out var index) ? index : -1);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is true && parameter is string s && int.TryParse(s, out var index)) return (PoolKey)index;
        return Binding.DoNothing;
    }
}

/// <summary>五星标记 → 是否可见（只有事件池有标记）。</summary>
public sealed class TagToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is FiveTag ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>图标资源名 → 图片；取不到时返回 null（模板里的字母占位会露出来）。</summary>
public sealed class IconNameConverter : IValueConverter
{
    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not string name || name.Length == 0) return null;
        return (Application.Current as App)?.MainViewModel?.Icons.Get(name);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>是否五星 → 字重。</summary>
public sealed class FiveWeightConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? FontWeights.SemiBold : FontWeights.Normal;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>0..1 的比例 → 柱状图高度（最大 110 像素）。</summary>
public sealed class RatioToHeightConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var ratio = value is double d ? d : 0;
        return Math.Max(2, ratio * 110);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
