// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using Wish.Core;

namespace Wish.App;

/// <summary>星级 → 前景色（5 金、4 紫、3 蓝）。</summary>
public sealed class RankBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var rank = value is int i ? i : 0;
        var key = rank >= 5 ? "Gold" : rank == 4 ? "Purple" : "Muted";
        return Application.Current.TryFindResource(key) ?? Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>星级 → 半透明底色。</summary>
public sealed class RankBgConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var rank = value is int i ? i : 0;
        var key = rank >= 5 ? "GoldBg" : rank == 4 ? "PurpleBg" : "BlueBg";
        return Application.Current.TryFindResource(key) ?? Brushes.Transparent;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>星级 → 星星文本。</summary>
public sealed class StarsConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var rank = value is int i ? i : 0;
        return new string('★', Math.Clamp(rank, 0, 5));
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>五星标记 → 中文短标签。</summary>
public sealed class TagTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        FiveTag.Won => "UP",
        FiveTag.Guaranteed => "大保底",
        FiveTag.Lost => "歪了",
        FiveTag.Radiance => "明光",
        _ => "",
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>五星标记 → 颜色。</summary>
public sealed class TagBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        FiveTag.Won => new SolidColorBrush(Color.FromRgb(0x8F, 0xE0, 0x9A)),
        FiveTag.Guaranteed => new SolidColorBrush(Color.FromRgb(0xFF, 0xC9, 0x6B)),
        FiveTag.Lost => new SolidColorBrush(Color.FromRgb(0xFF, 0x7A, 0x8A)),
        FiveTag.Radiance => new SolidColorBrush(Color.FromRgb(0x9C, 0xD8, 0xFF)),
        _ => Brushes.Transparent,
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>布尔 → 可见性；parameter 为 "invert" 时取反。</summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var flag = value is bool b && b;
        if (parameter is string s && s == "invert") flag = !flag;
        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>数值 → 百分比条宽度用的比例（0..1）。</summary>
public sealed class RatioConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var v = value is double d ? d : value is int i ? i : 0;
        var max = parameter is string s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var m) ? m : 1;
        return max <= 0 ? 0 : Math.Clamp(v / max, 0, 1);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>页面枚举 → 是否显示。</summary>
public sealed class PageVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var expected = parameter is string s ? s : "";
        return value?.ToString() == expected ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>秒数/时间戳 → 友好文本。</summary>
public static class Format
{
    public static string Time(long ms) => WishFiles.FormatTime(ms);

    public static string Number(double value, int digits = 1) =>
        value.ToString("0." + new string('#', digits), CultureInfo.InvariantCulture);

    public static string Percent(double ratio) => (ratio * 100).ToString("0.00", CultureInfo.InvariantCulture) + "%";
}
