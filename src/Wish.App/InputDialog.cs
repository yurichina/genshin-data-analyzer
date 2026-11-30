// 原神数据分析
// 作者：半糖西西　QQ 群：551291779

using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Wish.App;

/// <summary>简单的单行输入对话框（WPF 自带 MessageBox 不能输入）。</summary>
public sealed class InputDialog : Window
{
    private readonly TextBox _box;
    private string? _value;

    private InputDialog(string title, string prompt, string initial)
    {
        Title = title;
        Width = 520;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.ToolWindow;
        Background = new SolidColorBrush(Color.FromRgb(0x14, 0x1C, 0x30));
        FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");

        var grid = new Grid { Margin = new Thickness(18) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var label = new TextBlock
        {
            Text = prompt,
            Foreground = new SolidColorBrush(Color.FromRgb(0xC9, 0xD6, 0xEC)),
            TextWrapping = TextWrapping.Wrap,
        };
        grid.Children.Add(label);
        _box = new TextBox
        {
            Text = initial,
            Margin = new Thickness(0, 12, 0, 16),
            Padding = new Thickness(8, 6, 8, 6),
            Background = new SolidColorBrush(Color.FromRgb(0x22, 0x2E, 0x48)),
            Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x2C, 0x3A, 0x57)),
            CaretBrush = Brushes.White,
            TextWrapping = TextWrapping.Wrap,
        };
        Grid.SetRow(_box, 1);
        grid.Children.Add(_box);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var ok = new Button { Content = "确定", Width = 88, Padding = new Thickness(0, 6, 0, 6), Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        var cancel = new Button { Content = "取消", Width = 88, Padding = new Thickness(0, 6, 0, 6), IsCancel = true };
        ok.Click += (_, _) => { _value = _box.Text; DialogResult = true; };
        cancel.Click += (_, _) => { DialogResult = false; };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        Grid.SetRow(buttons, 2);
        grid.Children.Add(buttons);

        Content = grid;
        Loaded += (_, _) =>
        {
            _box.Focus();
            _box.SelectAll();
        };
    }

    public static string? Show(string title, string prompt, string initial, Window? owner = null)
    {
        var dialog = new InputDialog(title, prompt, initial) { Owner = owner ?? Application.Current.MainWindow };
        return dialog.ShowDialog() == true ? dialog._value : null;
    }
}
