using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RavenDpsMeter.App;

internal static class RenameWindow
{
    /// <returns>null when cancelled, otherwise the text, which can be empty.</returns>
    public static string? Ask(Window owner, string title, string current, string hint = "Пустое поле вернёт исходное имя")
    {
        var box = new TextBox { Text = current, MinWidth = 240, MaxLength = 40, Padding = new Thickness(6, 4, 6, 4) };
        var ok = new Button { Content = "Сохранить", IsDefault = true, Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Отмена", IsCancel = true, Padding = new Thickness(12, 4, 12, 4) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        var panel = new StackPanel { Margin = new Thickness(14) };
        panel.Children.Add(new TextBlock { Text = hint, Foreground = Brushes.Gray, Margin = new Thickness(0, 0, 0, 6) });
        panel.Children.Add(box);
        panel.Children.Add(buttons);
        var window = new Window
        {
            Title = title, Content = panel, Owner = owner, Topmost = true, SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false
        };
        ok.Click += (_, _) => window.DialogResult = true;
        window.Loaded += (_, _) => { window.Activate(); box.Focus(); box.SelectAll(); };
        return window.ShowDialog() == true ? box.Text.Trim() : null;
    }
}
