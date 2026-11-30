// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System;
using System.Runtime.InteropServices;
using System.Windows;

namespace Wish.App;

/// <summary>关闭时的选择：最小化到托盘 / 直接退出。</summary>
public sealed class ClosePromptDialog : Window
{
    private readonly System.Windows.Controls.RadioButton _tray;
    private readonly System.Windows.Controls.RadioButton _exit;
    private readonly System.Windows.Controls.CheckBox _remember;

    public bool Remember { get; private set; }
    public bool MinimizeToTray { get; private set; }

    public static ClosePromptResult? Ask(Window owner, string closeActionText)
    {
        var dialog = new ClosePromptDialog(closeActionText) { Owner = owner };
        return dialog.ShowDialog() == true
            ? new ClosePromptResult(dialog.MinimizeToTray, dialog.Remember)
            : null;
    }

    private ClosePromptDialog(string closeActionText)
    {
        Title = "关闭原神数据分析";
        Width = 430;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x14, 0x1C, 0x30));
        FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI, Segoe UI");

        var panel = new System.Windows.Controls.StackPanel { Margin = new Thickness(22) };
        panel.Children.Add(new System.Windows.Controls.TextBlock
        {
            Text = "要最小化到托盘，还是直接退出？",
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = System.Windows.Media.Brushes.White,
            Margin = new Thickness(0, 0, 0, 14),
        });

        _tray = new System.Windows.Controls.RadioButton
        {
            Content = "最小化到托盘（后台继续运行，双击托盘图标恢复）",
            IsChecked = true,
            Foreground = System.Windows.Media.Brushes.White,
            Margin = new Thickness(0, 4, 0, 4),
            FontSize = 13,
        };
        _exit = new System.Windows.Controls.RadioButton
        {
            Content = "退出程序",
            Foreground = System.Windows.Media.Brushes.White,
            Margin = new Thickness(0, 4, 0, 4),
            FontSize = 13,
        };
        panel.Children.Add(_tray);
        panel.Children.Add(_exit);

        _remember = new System.Windows.Controls.CheckBox
        {
            Content = "记住我的选择（之后可在「使用说明」里修改）",
            Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x93, 0xA2, 0xBE)),
            Margin = new Thickness(0, 14, 0, 4),
            FontSize = 12.5,
        };
        panel.Children.Add(_remember);

        if (closeActionText.Length > 0)
        {
            panel.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = $"当前设置：{closeActionText}",
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x6D, 0x7C, 0x96)),
                FontSize = 12,
                Margin = new Thickness(0, 2, 0, 0),
            });
        }

        var buttons = new System.Windows.Controls.StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 18, 0, 0),
        };
        var ok = new System.Windows.Controls.Button
        {
            Content = "确定",
            Width = 86,
            Height = 32,
            Margin = new Thickness(0, 0, 8, 0),
            IsDefault = true,
        };
        ok.Click += (_, _) =>
        {
            Remember = _remember.IsChecked == true;
            MinimizeToTray = _tray.IsChecked == true;
            DialogResult = true;
        };
        var cancel = new System.Windows.Controls.Button { Content = "取消", Width = 86, Height = 32, IsCancel = true };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        panel.Children.Add(buttons);

        Content = panel;
    }
}

public readonly record struct ClosePromptResult(bool MinimizeToTray, bool Remember);
