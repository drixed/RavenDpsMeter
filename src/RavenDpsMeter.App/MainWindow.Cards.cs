using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace RavenDpsMeter.App;

/// <summary>The cards every tab is made of.</summary>
public partial class MainWindow
{
    private static readonly Color Hurt = Color.FromRgb(0xE7, 0x9A, 0x8B), Gold = Color.FromRgb(0xE8, 0xC8, 0x72);

    private static SolidColorBrush Paint(Color color, byte alpha = 0xFF) => new(Color.FromArgb(alpha, color.R, color.G, color.B));

    private TextBlock Text(string text, double size = 13, bool dim = false, bool strong = false) => new()
    {
        Text = text, FontSize = size, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal,
        Foreground = (Brush)FindResource(dim ? "Dim" : "Text"), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
    };

    private Border Card(UIElement content, bool compact = false, bool clickable = true) => Card(content, compact, clickable, compact || Look.Compact);

    private Border Card(UIElement content, bool compact, bool clickable, bool tight) => new()
    {
        Child = content, Style = (Style)FindResource(clickable ? "LiveCard" : "Card"),
        Padding = tight ? new Thickness(10, 6, 12, 7) : new Thickness(12, 10, 14, 11), Margin = new Thickness(0, 0, 0, tight ? 5 : 7)
    };

    /// <summary>The class sign on a tile of its own colour.</summary>
    private static Border Tile(Geometry sign, Color color, double size)
    {
        var field = new Canvas { Width = 24, Height = 24 };
        field.Children.Add(new Path
        {
            Data = sign, Stroke = Paint(color), StrokeThickness = 1.8, StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
        });
        return new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.27), Background = Paint(color, 0x30),
            Margin = new Thickness(0, 0, 12, 0), Child = new Viewbox { Child = field, Width = size * 0.58, Height = size * 0.58 }
        };
    }

    /// <summary>The upper part of a card: whose it is on the left, the number that matters on the right.</summary>
    private Grid Head(UIElement? tile, string name, string note, TextBlock? under, TextBlock value)
    {
        var head = new Grid { Background = Brushes.Transparent, Cursor = Cursors.Hand }; // transparent, or only the letters could be clicked
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (tile is not null) head.Children.Add(tile);

        var title = Text("", 14);
        title.Inlines.Add(new Run(name) { FontWeight = FontWeights.SemiBold });
        if (note.Length > 0) title.Inlines.Add(new Run("  " + note) { FontSize = 11.5, Foreground = (Brush)FindResource("Dim") });
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        words.Children.Add(title);
        if (under is not null) words.Children.Add(under);
        Grid.SetColumn(words, 1);
        head.Children.Add(words);
        Grid.SetColumn(value, 2);
        head.Children.Add(value);
        return head;
    }

    /// <summary>A rounded bar on its track.</summary>
    private Grid Track(double part, Color color, double height, double above)
    {
        part = Math.Clamp(double.IsFinite(part) ? part : 0, 0, 1);
        var round = new CornerRadius(height / 2);
        var track = new Grid { Height = height, Margin = new Thickness(0, above, 0, 0), IsHitTestVisible = false, Visibility = Look.Bars ? Visibility.Visible : Visibility.Collapsed };
        track.Children.Add(new Border { Background = (Brush)FindResource("Line"), CornerRadius = round });
        var measure = new Grid();
        measure.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(part, GridUnitType.Star) });
        measure.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - part, GridUnitType.Star) });
        if (part > 0) measure.Children.Add(new Border { Background = Paint(color), CornerRadius = round });
        track.Children.Add(measure);
        return track;
    }

    /// <summary>Kinds of hits, in the order of <see cref="KindStats.Of"/>, named as in the game. The same colours for every class.</summary>
    private static readonly (string Name, Color Color)[] HitKinds =
    [
        ("обычные", Color.FromRgb(0x8A, 0x96, 0xA6)), ("криты", Color.FromRgb(0xE8, 0xC8, 0x72)),
        ("Bash", Color.FromRgb(0xA9, 0x8B, 0xFF)), ("Double Bash", Color.FromRgb(0xE5, 0x7B, 0xD3)), ("крит + Bash", Color.FromRgb(0xFF, 0x7A, 0x59))
    ];

    private static long[] Kinds(long damage, long crit, long strong, long both, long twice) =>
        [Math.Max(0, damage - crit - strong - both), crit, Math.Max(0, strong - twice), twice, both];

    /// <summary>A bar like <see cref="Track"/>, its filled part split by the damage of each kind of hit.</summary>
    private Grid SplitTrack(double part, long[] kinds, double height, double above)
    {
        part = Math.Clamp(double.IsFinite(part) ? part : 0, 0, 1);
        var track = new Grid { Height = height, Margin = new Thickness(0, above, 0, 0), IsHitTestVisible = false, Visibility = Look.Bars ? Visibility.Visible : Visibility.Collapsed };
        track.Children.Add(new Border { Background = (Brush)FindResource("Line"), CornerRadius = new CornerRadius(height / 2) });
        var measure = new Grid();
        measure.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(part, GridUnitType.Star) });
        measure.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - part, GridUnitType.Star) });
        var split = new Grid();
        for (int k = 0; k < kinds.Length; k++)
        {
            if (kinds[k] <= 0) continue;
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(kinds[k], GridUnitType.Star) });
            var piece = new Border { Background = Paint(HitKinds[k].Color) };
            Grid.SetColumn(piece, split.ColumnDefinitions.Count - 1);
            split.Children.Add(piece);
        }
        if (part > 0) measure.Children.Add(split);
        track.Children.Add(measure);
        return track;
    }

    /// <summary>"● обычные 30 % ● криты 12 % …" in the colours of the bars.</summary>
    private TextBlock KindsLegend(long[] kinds)
    {
        double total = Math.Max(1, kinds.Sum());
        var legend = Text("урон: ", 11.5, dim: true);
        legend.TextWrapping = TextWrapping.Wrap;
        for (int k = 0; k < kinds.Length; k++)
        {
            legend.Inlines.Add(new System.Windows.Documents.Run((k == 0 ? "" : "   ") + "● ") { Foreground = Paint(HitKinds[k].Color) });
            legend.Inlines.Add($"{HitKinds[k].Name} {Share(kinds[k] / total)}");
        }
        legend.ToolTip = "Доля урона по видам ударов, а не доля ударов:\n" +
                         "обычные – без крита и без Bash; криты – критические, но без Bash;\n" +
                         "Bash – к урону добавлена прибавка; Double Bash – прибавка дважды (оба без крита);\n" +
                         "крит + Bash – удар, который и критический (×2), и с Bash или Double Bash; считается отдельно, чтобы не попасть дважды.\n" +
                         "Урон со временем и добавки к удару идут вместе с ударом, к которому пришли.\n" +
                         "Полоска под каждым скиллом разделена теми же цветами";
        return legend;
    }

    private static string KindsTip(long[] kinds)
    {
        double total = Math.Max(1, kinds.Sum());
        return "Урон по видам: " + string.Join(", ", kinds.Select((d, k) => $"{HitKinds[k].Name} {Number(d)} ({Share(d / total)})"));
    }

    private static StackPanel Stack(params UIElement[] parts)
    {
        var stack = new StackPanel();
        foreach (var part in parts) stack.Children.Add(part);
        return stack;
    }

    private DockPanel Section(string title, string right, Color color)
    {
        var line = new DockPanel { Margin = new Thickness(3, Rows.Children.Count == 0 ? 0 : 7, 14, 6) };
        var measure = Text(right, 11.5, dim: true);
        DockPanel.SetDock(measure, Dock.Right);
        line.Children.Add(measure);
        var name = Text(title, 12.5, strong: true);
        name.Foreground = Paint(color);
        line.Children.Add(name);
        return line;
    }

    /// <summary>Numbers of equal rank side by side.</summary>
    private static UniformGrid Beside(params UIElement[] cells)
    {
        var grid = new UniformGrid { Rows = 1, Margin = new Thickness(-3.5, 0, -3.5, 0) };
        foreach (FrameworkElement cell in cells)
        {
            cell.Margin = new Thickness(3.5, cell.Margin.Top, 3.5, cell.Margin.Bottom);
            grid.Children.Add(cell);
        }
        return grid;
    }

    private StackPanel Figure(string label, string value, string under, Color? color = null)
    {
        var number = Text(value, 18, strong: true);
        if (color is { } chosen) number.Foreground = Paint(chosen);
        return Stack(Text(label, 12, dim: true), number, Text(under, 11.5, dim: true));
    }

    /// <summary>A line of the table inside a card. <paramref name="part"/> is null for the heading.</summary>
    private StackPanel TableLine(string name, double? part, Color color, params string[] columns) => TableLine(name, part, color, 1, columns);

    /// <summary>The first <paramref name="wide"/> columns get room for long numbers, the column <paramref name="range"/> for two.</summary>
    private StackPanel TableLine(string name, double? part, Color color, int wide, string[] columns, int range = -1, long[]? kinds = null)
    {
        bool heading = part is null;
        var line = new DockPanel();
        for (int i = columns.Length - 1; i >= 0; i--)
        {
            var cell = Text(columns[i], heading ? 11 : 12.5, dim: heading || i > 0);
            (cell.Width, cell.TextAlignment) = (i < wide ? 66 : i == range ? 56 : 44, TextAlignment.Right);
            DockPanel.SetDock(cell, Dock.Right);
            line.Children.Add(cell);
        }
        line.Children.Add(Text(name, 12.5, strong: heading));
        var table = Stack(line);
        table.Background = Brushes.Transparent;
        table.Margin = new Thickness(0, heading ? 0 : 6, 0, 0);
        if (part is { } share)
        {
            table.Children.Add(kinds is null ? Track(share, color, 2, 4) : SplitTrack(share, kinds, 2, 4));
            table.Cursor = Cursors.Hand;
        }
        return table;
    }

    /// <summary>Average and longest distance to the target, in metres: "4.3/9", "12/15".</summary>
    private static string Range(double average, double longest, int casts) =>
        casts == 0 ? "–" : $"{Metres(average)}/{Metres(longest)}";

    private static string Metres(double value) => value.ToString(value < 9.95 ? "0.0" : "0", System.Globalization.CultureInfo.InvariantCulture);

    private static string RangeTip(double average, double longest, int casts, double last = 0) => casts == 0
        ? "Дальность: не измерена (удар по себе, урон со временем или в пакете нет позиции)"
        : (last > 0 ? $"Последний каст: {Metres(last)} м до цели\n" : "") +
          $"Дальность: в среднем {Metres(average)} м, самая большая {Metres(longest)} м, по {casts} кастам";

    private const string RangeHelp = "дальн. – расстояние от бьющего до центра цели в момент удара, в метрах: среднее / самое большое.\n" +
                                     "Показывает, откуда реально били, а не предел скилла: чем чаще бьёте с края, тем ближе максимум к пределу.\n" +
                                     "У крупных монстров к нему добавляется их размер; по игрокам расстояние точнее";

    /// <summary>Choices side by side; the chosen one is filled.</summary>
    private WrapPanel Chips(params (string Text, bool Chosen, Action Pick)[] chips)
    {
        var panel = new WrapPanel { Margin = new Thickness(0, 0, 0, 7) };
        foreach (var (text, chosen, pick) in chips)
        {
            var chip = new Border
            {
                Child = Text(text, 12, dim: !chosen, strong: chosen), CornerRadius = new CornerRadius(Math.Min(8, Look.Corners)), Padding = new Thickness(9, 3, 9, 4),
                Margin = new Thickness(0, 0, 5, 4), Cursor = Cursors.Hand, BorderThickness = new Thickness(1),
                Background = chosen ? (Brush)FindResource("Line") : Brushes.Transparent, BorderBrush = (Brush)FindResource("Line")
            };
            chip.MouseLeftButtonDown += (_, e) => { e.Handled = true; pick(); Save(); Render(); };
            panel.Children.Add(chip);
        }
        return panel;
    }

    private Border TextButton(string text, string? tip, Action click)
    {
        var button = new Border
        {
            Child = Text(text, 12, dim: true), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = tip,
            Padding = new Thickness(3, 4, 3, 4), HorizontalAlignment = HorizontalAlignment.Left
        };
        button.MouseLeftButtonDown += (_, e) => { e.Handled = true; click(); };
        return button;
    }
}
