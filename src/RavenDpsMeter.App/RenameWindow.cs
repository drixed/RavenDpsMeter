using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace RavenDpsMeter.App;

/// <summary>
/// The meter's own small windows: asking for a text, a yes or no, a message. They take the colours, corners and font
/// of the meter window, so that they look like a part of it and follow the chosen theme.
/// </summary>
internal static class RenameWindow
{
    /// <returns>null when cancelled, otherwise the text, which can be empty.</returns>
    public static string? Ask(Window owner, string title, string current, string hint = "Пустое поле вернёт исходное имя")
    {
        var box = new TextBox
        {
            Text = current, MinWidth = 260, MaxLength = 40, Padding = new Thickness(8, 6, 8, 6), BorderThickness = new Thickness(0),
            Background = Brushes.Transparent, FontSize = 13.5
        };
        box.SetResourceReference(Control.ForegroundProperty, "Text");
        box.SetResourceReference(TextBoxBase.CaretBrushProperty, "Accent");
        box.SetResourceReference(TextBoxBase.SelectionBrushProperty, "Accent");
        var field = new Border { Child = box, CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1), Margin = new Thickness(0, 10, 0, 0) };
        field.SetResourceReference(Border.BackgroundProperty, "Hover");
        field.SetResourceReference(Border.BorderBrushProperty, "Accent");

        var window = Frame(owner, title, hint, field, ("Сохранить", true), ("Отмена", false));
        window.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        return window.ShowDialog() == true ? box.Text.Trim() : null;
    }

    /// <summary>Yes or no; <paramref name="danger"/> paints the yes in the colour of damage.</summary>
    public static bool Confirm(Window owner, string text, string yes = "Да", bool danger = false) =>
        Frame(owner, text, null, null, (yes, true), ("Отмена", false), danger).ShowDialog() == true;

    public static void Tell(Window owner, string text) => Frame(owner, text, null, null, ("Понятно", true), null).ShowDialog();

    private static Window Frame(Window owner, string title, string? hint, UIElement? body, (string Text, bool Ok) main, (string Text, bool Ok)? other,
        bool danger = false)
    {
        var panel = new StackPanel { MaxWidth = 380 };
        panel.Children.Add(Words(title, 14, "Text", FontWeights.SemiBold));
        if (hint is not null) panel.Children.Add(Words(hint, 12, "Dim", FontWeights.Normal, top: 5));
        if (body is not null) panel.Children.Add(body);

        var window = new Window
        {
            Owner = owner, Topmost = true, ShowInTaskbar = false, WindowStyle = WindowStyle.None, AllowsTransparency = true,
            Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, FontFamily = owner.Content is Border shell ? TextElement.GetFontFamily(shell) : owner.FontFamily,
            FontSize = 13, Title = title
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(Choice(window, main.Text, main.Ok, filled: true, danger));
        if (other is { } second) buttons.Children.Add(Choice(window, second.Text, second.Ok, filled: false, false));
        panel.Children.Add(buttons);

        // the window's own background is see-through for the game behind it; a dialog has to be readable, so it is solid
        var background = Application.Current.Resources["Bg"] is SolidColorBrush bg ? new SolidColorBrush(bg.Color with { A = 255 }) : Brushes.Black;
        var frame = new Border
        {
            Child = panel, Background = background, BorderThickness = new Thickness(1), Padding = new Thickness(18, 15, 18, 15),
            CornerRadius = Application.Current.Resources["CardRadius"] is CornerRadius r ? new CornerRadius(r.TopLeft + 3) : new CornerRadius(14),
            Margin = new Thickness(12), Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 0, Opacity = 0.55 }
        };
        frame.SetResourceReference(Border.BorderBrushProperty, "Edge");
        frame.MouseLeftButtonDown += (_, e) => { if (e.OriginalSource is not TextBox) window.DragMove(); };
        window.Content = frame;
        window.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { window.DialogResult = main.Ok; e.Handled = true; }
            else if (e.Key == Key.Escape) { window.DialogResult = false; e.Handled = true; }
        };
        window.Loaded += (_, _) => window.Activate();
        return window;
    }

    private static TextBlock Words(string text, double size, string color, FontWeight weight, double top = 0)
    {
        var words = new TextBlock { Text = text, FontSize = size, FontWeight = weight, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0) };
        words.SetResourceReference(TextBlock.ForegroundProperty, color);
        return words;
    }

    /// <summary>A button drawn like the meter's own: the main one filled with the accent, the other quiet.</summary>
    private static Border Choice(Window window, string text, bool ok, bool filled, bool danger)
    {
        var words = new TextBlock { Text = text, FontSize = 12.5, FontWeight = filled ? FontWeights.SemiBold : FontWeights.Normal };
        var button = new Border
        {
            Child = words, CornerRadius = new CornerRadius(7), Padding = new Thickness(14, 5, 14, 6), Margin = new Thickness(8, 0, 0, 0),
            Cursor = Cursors.Hand
        };
        if (filled)
        {
            if (danger) button.Background = new SolidColorBrush(Color.FromRgb(0xE7, 0x9A, 0x8B));
            else button.SetResourceReference(Border.BackgroundProperty, "Accent");
            words.Foreground = new SolidColorBrush(Color.FromRgb(0x12, 0x16, 0x1C));
        }
        else
        {
            button.SetResourceReference(Border.BackgroundProperty, "Line");
            words.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        }
        button.MouseEnter += (_, _) => button.Opacity = 0.85;
        button.MouseLeave += (_, _) => button.Opacity = 1;
        button.MouseLeftButtonDown += (_, e) => e.Handled = true; // not a drag of the window
        button.MouseLeftButtonUp += (_, _) => window.DialogResult = ok;
        return button;
    }
}
