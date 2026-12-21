using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using RavenDpsMeter.Core.View;

namespace RavenDpsMeter.App;

/// <summary>The look of the window: colours, see-through, font, size and tabs, and the part of the settings tab that sets them.</summary>
public partial class MainWindow
{
    private sealed record Palette(string Name, uint Bg, uint Edge, uint Raised, uint Hover, uint Line, uint Text, uint Dim);

    private static readonly Dictionary<string, Palette> Palettes = new()
    {
        ["dark"] = new("Графит", 0x15181D, 0x2A3038, 0x1F242B, 0x252B33, 0x2F3741, 0xECEEF0, 0x949CA5),
        ["black"] = new("Чёрная", 0x07080A, 0x1E2126, 0x121418, 0x1A1D22, 0x2A2E35, 0xF2F3F5, 0x8E949C),
        ["night"] = new("Ночь", 0x0E1522, 0x223049, 0x162036, 0x1C2842, 0x2A3956, 0xE6ECF7, 0x8D9BB5),
        ["warm"] = new("Бронза", 0x1A1511, 0x3A2F25, 0x251E18, 0x2D251E, 0x3D332A, 0xF1EAE1, 0xA69886),
        ["forest"] = new("Лес", 0x101A16, 0x24362E, 0x17241F, 0x1D2D26, 0x2A3E35, 0xE6F0EB, 0x8FA69B),
    };

    private static readonly (string Name, string Hex)[] Accents =
    [
        ("бирюзовый", "#58CBB5"), ("золотой", "#E8C872"), ("синий", "#6FA8F5"), ("фиолетовый", "#B08CF5"), ("розовый", "#F08CC0"),
        ("красный", "#EE6C6C"), ("оранжевый", "#F0A050"), ("зелёный", "#8CD46A"), ("белый", "#E6E8EB")
    ];

    private static readonly string[] FontChoices =
        ["Segoe UI", "Bahnschrift", "Calibri", "Arial", "Verdana", "Tahoma", "Trebuchet MS", "Candara", "Corbel", "Georgia", "Consolas", "Cascadia Code"];

    private static readonly double[] Scales = [0.8, 0.9, 1, 1.1, 1.25, 1.4, 1.5];
    private static readonly (string Name, int Radius)[] CornerChoices = [("прямые", 0), ("слегка", 5), ("обычные", 11), ("круглые", 16)];

    private static readonly Dictionary<string, string> TabNames = new()
    {
        ["Fight"] = "Бой", ["Farm"] = "Фарм", ["Places"] = "Места", ["Journal"] = "Журнал", ["Defense"] = "Защита"
    };

    private Appearance Look => data.Look;
    private Color Accent => ColorOf(Look.Accent);
    private Tab beforeSettings = Tab.Fight;
    private Border? updateCard;

    private static Color ColorOf(string hex) => Appearance.TryColor(hex, out var rgb) ? Rgb(rgb) : Rgb(0x58CBB5);
    private static Color Rgb(uint rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    private static byte Alpha(double part) => (byte)Math.Round(Math.Clamp(part, 0, 1) * 255);

    /// <summary>Puts the chosen look on the window. Cards drawn from now on take it too.</summary>
    private void ApplyLook()
    {
        var p = Palettes[Look.Theme];
        var res = Application.Current.Resources;
        res["Bg"] = Paint(Rgb(p.Bg), Alpha(Look.Background));
        res["Raised"] = Paint(Rgb(p.Raised), Alpha(Look.Cards));
        res["Hover"] = Paint(Rgb(p.Hover), Alpha(Math.Min(1, Look.Cards + 0.25)));
        res["Edge"] = Paint(Rgb(p.Edge), Alpha(Math.Max(Look.Background, 0.5)));
        res["Line"] = Paint(Rgb(p.Line));
        res["Text"] = Paint(Rgb(p.Text));
        res["Dim"] = Paint(Rgb(p.Dim));
        res["Accent"] = Paint(Accent);
        res["CardRadius"] = new CornerRadius(Look.Corners);

        Shell.CornerRadius = new CornerRadius(Look.Corners + 3);
        Shell.BorderThickness = new Thickness(Look.Frame ? 1 : 0);
        Shell.Opacity = Look.Window;
        TextElement.SetFontFamily(Shell, new FontFamily(Look.Font));
        Shell.LayoutTransform = Look.Scale == 1 ? Transform.Identity : new ScaleTransform(Look.Scale, Look.Scale);
        Topmost = Look.Topmost;

        var buttons = Tabs.Children.Cast<Button>().ToDictionary(b => (string)b.Tag);
        Tabs.Children.Clear();
        foreach (var name in Look.Tabs)
        {
            buttons[name].Visibility = Look.Hidden.Contains(name) ? Visibility.Collapsed : Visibility.Visible;
            Tabs.Children.Add(buttons[name]);
        }
        if (tab != Tab.Settings && Look.Hidden.Contains(tab.ToString())) tab = Enum.Parse<Tab>(Look.Shown.First());
        if (Look.Hidden.Contains(beforeSettings.ToString())) beforeSettings = Enum.Parse<Tab>(Look.Shown.First());
    }

    private TextBlock Note(string text) => Wrapped(Text(text, 11.5, dim: true));

    /// <summary>A choice that changes the look: it is put on at once.</summary>
    private Action Restyle(Action change) => () => { change(); ApplyLook(); };

    private void RenderLook()
    {
        Rows.Children.Add(Section("Вид", "", Accent));

        var accents = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        foreach (var (name, hex) in Accents) accents.Children.Add(Swatch(name, hex));
        Rows.Children.Add(Card(Stack(
            Text("Тема", 12.5, strong: true),
            Spaced(Chips(Palettes.Select(t => (t.Value.Name, Look.Theme == t.Key, Restyle(() => Look.Theme = t.Key))).ToArray()), 6),
            Text("Цвет акцента", 12.5, strong: true),
            Spaced(accents, 6),
            TextButton($"Свой цвет… (сейчас {Look.Accent})", "Любой цвет в виде #RRGGBB", PickAccent)), clickable: false));

        Rows.Children.Add(Card(Stack(
            Text("Прозрачность", 12.5, strong: true),
            Spaced(Slider("Фон окна", Look.Background, 0.05, 1, v => Look.Background = v), 6),
            Slider("Карточки", Look.Cards, 0, 1, v => Look.Cards = v),
            Slider("Всё окно вместе с текстом", Look.Window, 0.3, 1, v => Look.Window = v),
            Note("Чем прозрачнее фон, тем лучше видно игру под метром")), clickable: false));

        Rows.Children.Add(Card(Stack(
            Text("Размер", 12.5, strong: true),
            Spaced(Chips(Scales.Select(s => ($"{s * 100:0} %", Math.Abs(Look.Scale - s) < 0.001, Restyle(() => SetScale(s)))).ToArray()), 6),
            Text("Углы", 12.5, strong: true),
            Spaced(Chips(CornerChoices.Select(c => (c.Name, Look.Corners == c.Radius, Restyle(() => Look.Corners = c.Radius))).ToArray()), 6),
            Text("Карточки", 12.5, strong: true),
            Spaced(Chips(
                ("обычные", !Look.Compact, Restyle(() => Look.Compact = false)),
                ("плотнее", Look.Compact, Restyle(() => Look.Compact = true))), 6),
            Note("Масштаб меняет всё сразу: текст, числа, отступы. Окно растёт вместе с ним")), clickable: false));

        Rows.Children.Add(Section("Шрифт", "", Accent));
        var installed = Fonts.SystemFontFamilies.Select(f => f.Source).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var fonts = new List<(string Name, string Family)> { ("Обычный", Appearance.DefaultFont) };
        fonts.AddRange(FontChoices.Where(installed.Contains).Select(f => (f, f)));
        if (!fonts.Any(f => f.Family == Look.Font)) fonts.Add((Look.Font, Look.Font));
        var fontChips = Chips(fonts.Select(f => (f.Name, Look.Font == f.Family, Restyle(() => Look.Font = f.Family))).ToArray());
        for (int i = 0; i < fonts.Count; i++)
            if (fontChips.Children[i] is Border { Child: TextBlock label }) label.FontFamily = new FontFamily(fonts[i].Family);
        Rows.Children.Add(Card(Stack(
            fontChips,
            TextButton("Другой шрифт…", "Любой шрифт, установленный в Windows", PickFont),
            Note("Каждый вариант написан своим шрифтом")), clickable: false));

        Rows.Children.Add(Section("Вкладки", "", Accent));
        var tabs = Stack(Text("Порядок и какие показывать", 12.5, strong: true));
        foreach (var name in Look.Tabs) tabs.Children.Add(TabLine(name));
        tabs.Children.Add(Spaced(Text("Открывать при запуске", 12.5, strong: true), 10));
        tabs.Children.Add(Spaced(Chips(Look.Shown.Select(t => (TabNames[t], Look.Start == t, (Action)(() => Look.Start = t))).ToArray()), 6));
        Rows.Children.Add(Card(tabs, clickable: false));

        Rows.Children.Add(Card(Stack(
            Text("Что показывать", 12.5, strong: true),
            Spaced(Chips(
                ("значки классов", Look.Icons, Restyle(() => Look.Icons = !Look.Icons)),
                ("полоски урона", Look.Bars, Restyle(() => Look.Bars = !Look.Bars)),
                ("переключатель PvE / PvP", Look.Modes, Restyle(() => Look.Modes = !Look.Modes)),
                ("нижняя строка", Look.Status, Restyle(() => Look.Status = !Look.Status)),
                ("рамка окна", Look.Frame, Restyle(() => Look.Frame = !Look.Frame)),
                ("поверх всех окон", Look.Topmost, Restyle(() => Look.Topmost = !Look.Topmost))), 6),
            Note("Нажмите, чтобы включить или выключить. Нижняя строка всё равно появится, когда выйдет новая версия"),
            Spaced(TextButton("Вернуть вид по умолчанию", "Цвета, прозрачность, шрифт, размер и вкладки станут как сразу после установки", ResetLook), 4)), clickable: false));
    }

    private DockPanel TabLine(string name)
    {
        bool shown = !Look.Hidden.Contains(name);
        int at = Look.Tabs.IndexOf(name);
        var line = new DockPanel { Margin = new Thickness(0, 5, 0, 0) };
        var tools = new StackPanel { Orientation = Orientation.Horizontal };
        var toggle = Chips((shown ? "видна" : "скрыта", shown, () =>
        {
            if (!Look.Toggle(name)) MessageBox.Show(this, "Хотя бы одна вкладка должна остаться", Title);
            ApplyLook();
        }));
        toggle.Margin = new Thickness(0, 0, 4, 0);
        tools.Children.Add(toggle);
        tools.Children.Add(Arrow("←", at > 0, () => Look.Move(name, -1)));
        tools.Children.Add(Arrow("→", at < Look.Tabs.Count - 1, () => Look.Move(name, 1)));
        DockPanel.SetDock(tools, Dock.Right);
        line.Children.Add(tools);
        line.Children.Add(Text(TabNames[name], 12.5, dim: !shown));
        return line;

        Border Arrow(string sign, bool can, Action move)
        {
            var arrow = TextButton(sign, can ? (sign == "←" ? "Левее" : "Правее") : null, () =>
            {
                if (!can) return;
                move();
                ApplyLook();
                Save();
                Render();
            });
            arrow.Opacity = can ? 1 : 0.3;
            arrow.Padding = new Thickness(7, 2, 7, 4);
            return arrow;
        }
    }

    private Border Swatch(string name, string hex)
    {
        bool chosen = string.Equals(Look.Accent, hex, StringComparison.OrdinalIgnoreCase);
        var swatch = new Border
        {
            Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Margin = new Thickness(0, 0, 6, 4), Cursor = Cursors.Hand,
            Background = Paint(ColorOf(hex)), BorderThickness = new Thickness(chosen ? 2 : 0), BorderBrush = (Brush)FindResource("Text"), ToolTip = name
        };
        swatch.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            Look.Accent = hex;
            ApplyLook();
            Save();
            Render();
        };
        return swatch;
    }

    /// <summary>A bar to drag for a share from <paramref name="min"/> to <paramref name="max"/>; the window changes while it is dragged.</summary>
    private StackPanel Slider(string title, double value, double min, double max, Action<double> change)
    {
        var shown = Text("", 12, dim: true);
        (shown.Width, shown.TextAlignment) = (44, TextAlignment.Right);
        var head = new DockPanel();
        DockPanel.SetDock(shown, Dock.Right);
        head.Children.Add(shown);
        head.Children.Add(Text(title, 12.5));

        const double knob = 14;
        var area = new Grid { Height = 20, Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(0, 1, 0, 6) };
        area.Children.Add(new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = (Brush)FindResource("Line"), VerticalAlignment = VerticalAlignment.Center });
        var fill = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Paint(Accent), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        var dot = new Ellipse { Width = knob, Height = knob, Fill = (Brush)FindResource("Text"), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        area.Children.Add(fill);
        area.Children.Add(dot);

        void Place()
        {
            double room = Math.Max(0, area.ActualWidth - knob), part = (value - min) / (max - min);
            fill.Width = part * room + knob / 2;
            dot.Margin = new Thickness(part * room, 0, 0, 0);
            shown.Text = $"{value * 100:0} %";
        }
        void Set(double x)
        {
            double part = Math.Clamp((x - knob / 2) / Math.Max(1, area.ActualWidth - knob), 0, 1);
            double next = Math.Round(min + part * (max - min), 2);
            if (next == value) return;
            value = next;
            change(next);
            ApplyLook();
            Place();
        }
        area.SizeChanged += (_, _) => Place();
        area.MouseLeftButtonDown += (_, e) => { e.Handled = true; area.CaptureMouse(); Set(e.GetPosition(area).X); };
        area.MouseMove += (_, e) => { if (area.IsMouseCaptured) Set(e.GetPosition(area).X); };
        area.MouseLeftButtonUp += (_, e) =>
        {
            if (!area.IsMouseCaptured) return;
            e.Handled = true;
            area.ReleaseMouseCapture();
            Save();
        };
        Place();
        return Stack(head, area);
    }

    /// <summary>The window grows with the scale, so what fitted before still fits.</summary>
    private void SetScale(double scale)
    {
        double k = scale / Look.Scale;
        Look.Scale = scale;
        (Width, Height) = (Math.Max(MinWidth, Width * k), Math.Max(MinHeight, Height * k));
    }

    private void PickAccent()
    {
        if (RenameWindow.Ask(this, "Цвет акцента", Look.Accent, "Цвет в виде #RRGGBB, например #58CBB5. Пустое поле вернёт обычный") is not { } text) return;
        if (text.Length == 0) Look.Accent = Appearance.DefaultAccent;
        else if (Appearance.TryColor(text, out var rgb)) Look.Accent = "#" + rgb.ToString("X6");
        else { MessageBox.Show(this, "Не понял цвет. Напишите его как #RRGGBB, например #E8C872", Title); return; }
        ApplyLook();
        Save();
        Render();
    }

    private void PickFont()
    {
        if (RenameWindow.Ask(this, "Шрифт", Look.Font, "Название шрифта, как в Windows. Пустое поле вернёт обычный") is not { } name) return;
        if (name.Length == 0) name = Appearance.DefaultFont;
        else if (Fonts.SystemFontFamilies.FirstOrDefault(f => f.Source.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } font) name = font.Source;
        else { MessageBox.Show(this, $"Шрифт «{name}» не установлен", Title); return; }
        Look.Font = name;
        ApplyLook();
        Save();
        Render();
    }

    private void ResetLook()
    {
        SetScale(1);
        data.Look = new Appearance();
        ApplyLook();
        Save();
        Render();
    }
}
