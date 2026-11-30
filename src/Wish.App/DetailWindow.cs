// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Wish.App;

/// <summary>通用的详情窗口：角色 / 武器 / 圣遗物双击后展示。</summary>
public sealed class DetailWindow : Window
{
    public static void ShowFor(Window owner, string title, string iconName,
        IReadOnlyList<(string Label, string Value)> rows, IReadOnlyList<string>? artifacts = null,
        string artifactsTitle = "已装备圣遗物")
    {
        var window = new DetailWindow(title, iconName, rows, artifacts, artifactsTitle)
        {
            Owner = owner,
        };
        window.ShowDialog();
    }

    private DetailWindow(string title, string iconName, IReadOnlyList<(string Label, string Value)> rows,
        IReadOnlyList<string>? artifacts, string artifactsTitle)
    {
        Title = title;
        Width = 460;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        Background = new SolidColorBrush(Color.FromRgb(0x14, 0x1C, 0x30));
        FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");

        var root = new StackPanel { Margin = new Thickness(20) };

        var header = new StackPanel { Orientation = Orientation.Horizontal };
        var icon = new Image { Width = 72, Height = 72, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 14, 0) };
        var source = (Application.Current as App)?.MainViewModel?.Icons.Get(iconName);
        if (source is not null) icon.Source = source;
        header.Children.Add(icon);
        header.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 20,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center,
        });
        root.Children.Add(header);

        var grid = new Grid { Margin = new Thickness(0, 16, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var i = 0; i < rows.Count; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = new TextBlock
            {
                Text = rows[i].Label,
                Foreground = new SolidColorBrush(Color.FromRgb(0x93, 0xA2, 0xBE)),
                FontSize = 12.5,
                Margin = new Thickness(0, 4, 0, 4),
            };
            var value = new TextBlock
            {
                Text = rows[i].Value,
                Foreground = Brushes.White,
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 4),
            };
            Grid.SetRow(label, i);
            Grid.SetRow(value, i);
            Grid.SetColumn(value, 1);
            grid.Children.Add(label);
            grid.Children.Add(value);
        }
        root.Children.Add(grid);

        if (artifacts is { Count: > 0 })
        {
            root.Children.Add(new TextBlock
            {
                Text = artifactsTitle,
                Foreground = Brushes.White,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 18, 0, 6),
            });
            foreach (var line in artifacts)
            {
                root.Children.Add(new TextBlock
                {
                    Text = line,
                    Foreground = new SolidColorBrush(Color.FromRgb(0xC9, 0xD6, 0xEC)),
                    FontSize = 12.5,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 2),
                });
            }
        }

        Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 640 };
    }
}
