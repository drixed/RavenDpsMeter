using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RavenDpsMeter.Core.Farm;

namespace RavenDpsMeter.App;

/// <summary>The farming tabs: the session that is going on and the comparison of places.</summary>
public partial class MainWindow
{
    private const int KillsToPlace = 5; // the centre of a session is too rough before that

    private readonly FarmTracker farm = new();
    private readonly LevelProgress level = new();
    private readonly HashSet<string> openPlaces = [];
    private (DateTime Start, string Name) herePlace;
    private bool byGold;

    private FarmSession? CurrentSession()
    {
        if (farm.Current(Now) is not { } session) return null;
        session.Place = PlaceOf(session);
        return session;
    }

    private string PlaceOf(FarmSession session)
    {
        if (herePlace.Start == session.Start) return herePlace.Name;
        string name = PlaceTotals.NameFor(session, history.Farm);
        if (session.Kills >= KillsToPlace) herePlace = (session.Start, name);
        return name;
    }

    private void RenderFarm()
    {
        Hint.Text = "Убейте монстра, и здесь появятся опыт, золото и убийства за час";
        if (CurrentSession() is not { } s) { ShowHint(); return; }
        ShowAction("Новая сессия", "Закончить эту сессию и считать заново. Она останется во вкладке «Места»");
        Clock.Text = Time(s.Seconds);
        Total.Text = farm.IsPaused(Now) ? " · пауза" : " · чистое время";

        var place = Head(null, s.Place, "", Text("текущее место", 12, dim: true), Text("назвать", 12, dim: true));
        place.ToolTip = "Нажмите, чтобы назвать место";
        place.MouseLeftButtonDown += (_, _) => RenameCurrentPlace(s.Place);
        Rows.Children.Add(Card(place));

        var rates = Rates(s).Select(figure => Card(figure, clickable: false)).ToArray();
        Rows.Children.Add(Beside(rates));
        if (s.OtherExperience > 0) Rows.Children.Add(OtherExperience(s));
        AddLevel(s);
    }

    private StackPanel[] Rates(FarmSession s)
    {
        return [Rate("Опыт в час", s.Experience, Accent), Rate("Золото в час", s.Gold, Gold), Rate("Убийств в час", s.Kills, null)];

        StackPanel Rate(string name, long total, Color? color)
        {
            var figure = Figure(name, Short(s.PerHour(total)), "всего " + Short(total), color);
            figure.Background = Brushes.Transparent;
            figure.ToolTip = $"Всего: {Number(total)}\nВ час: {Number((long)s.PerHour(total))}";
            return figure;
        }
    }

    private TextBlock OtherExperience(FarmSession s)
    {
        var line = Text($"Прочий опыт: {Short(s.OtherExperience)}, в час не входит", 12, dim: true);
        line.Margin = new Thickness(3, 0, 0, 7);
        return line;
    }

    private void AddLevel(FarmSession s)
    {
        string text = level.Left(farm.Gained, s.PerHour(s.Experience)) is { } left ? Span(left)
            : level.HasReading ? "введите % ещё раз" : "введите %";
        string now = level.PercentNow(farm.Gained) is { } percent ? "сейчас " + percent.ToString("0.####", Ru) + " %" : "по проценту опыта с экрана игры";
        var head = Head(null, "До уровня", "", Text(now, 12, dim: true), Text(text, level.HasReading ? 18 : 13, dim: !level.HasReading, strong: level.HasReading));
        head.ToolTip = "Размер уровня игра не присылает. Введите процент опыта с экрана игры сейчас и ещё раз,\n" +
                       "когда он подрастёт: по двум числам метр посчитает время до уровня";
        head.MouseLeftButtonDown += (_, _) => AskPercent();
        Rows.Children.Add(Card(head));
    }

    private void AskPercent()
    {
        long gained = farm.Gained; // what the number on the screen stands for
        if (RenameWindow.Ask(this, "Сколько % уровня набрано", "", "Как на экране игры, например 34,5678") is not { Length: > 0 } text) return;
        if (double.TryParse(text.Replace("%", "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double percent)
            && percent is >= 0 and <= 100) level.Read(percent, gained);
        else MessageBox.Show(this, "Нужно число от 0 до 100, например 34,5678", Title);
        Render();
    }

    private void RenderPlaces()
    {
        Hint.Text = "Пофармите хотя бы минуту, и место появится здесь";
        var sessions = history.Farm.ToList();
        if (CurrentSession() is { Seconds: >= 60 } current)
        {
            sessions.RemoveAll(s => s.Start == current.Start);
            sessions.Add(current);
        }
        double Rate(FarmSession s) => s.PerHour(byGold ? s.Gold : s.Experience);
        var places = PlaceTotals.Sum(sessions).OrderByDescending(Rate).ToList();
        if (places.Count == 0) { ShowHint(); return; }
        ShowAction(byGold ? "по золоту ↓" : "по опыту ↓", "Нажмите, чтобы сменить порядок");
        Clock.Text = $"Мест: {places.Count}";
        Total.Text = $" · фарма {Span(TimeSpan.FromSeconds(places.Sum(p => p.Seconds)))}";

        double best = Math.Max(1, Rate(places[0]));
        foreach (var place in places)
        {
            var color = byGold ? Gold : Accent;
            var head = Head(null, place.Place, "", Text($"{Span(TimeSpan.FromSeconds(place.Seconds))} фарма · {Short(place.PerHour(place.Kills))} убийств в час", 12, dim: true),
                Text(Short(Rate(place)), 18, strong: true));
            head.ToolTip = (byGold ? "Золото" : "Опыт") + " в час. Левый клик – подробности, правый – переименовать.\nДва места с одинаковым именем складываются в одно";
            head.MouseLeftButtonDown += (_, _) => { if (!openPlaces.Remove(place.Place)) openPlaces.Add(place.Place); Render(); };
            head.MouseRightButtonUp += (_, _) => RenamePlace(place.Place);
            var content = Stack(head, Track(Rate(place) / best, color, 4, 9));
            Rows.Children.Add(Card(content));
            if (!openPlaces.Contains(place.Place)) continue;
            var rates = Beside(Rates(place));
            rates.Margin = new Thickness(-3.5, 14, -3.5, 4);
            content.Children.Add(rates);
            if (place.OtherExperience > 0) content.Children.Add(OtherExperience(place));
            if (history.Farm.Any(s => s.Place == place.Place)) content.Children.Add(TextButton("Удалить из истории…", null, () => DeletePlace(place.Place)));
        }
    }

    private string? AskPlace(string current) =>
        RenameWindow.Ask(this, "Название места", current, "Одинаковое имя объединит места") is { Length: > 0 } name && name != current ? name : null;

    private void RenameCurrentPlace(string current)
    {
        if (AskPlace(current) is not { } name) return;
        // a name given by hand can be wrong only for this session: another map may have the same coordinates
        if (current.StartsWith("Место ") && int.TryParse(current.AsSpan(6), out _)) RenameEverywhere(current, name);
        if (farm.Current(Now) is { } session)
        {
            herePlace = (session.Start, name);
            foreach (var s in history.Farm) if (s.Start == session.Start) s.Place = name;
        }
        PlacesChanged();
    }

    private void RenamePlace(string current)
    {
        if (AskPlace(current) is not { } name) return;
        RenameEverywhere(current, name);
        PlacesChanged();
    }

    private void RenameEverywhere(string from, string to)
    {
        foreach (var s in history.Farm) if (s.Place == from) s.Place = to;
        if (herePlace.Name == from) herePlace.Name = to;
        if (openPlaces.Remove(from)) openPlaces.Add(to);
    }

    private void DeletePlace(string place)
    {
        if (MessageBox.Show(this, $"Удалить «{place}» и всю его статистику? Вернуть её будет нельзя.", Title,
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        history.Farm.RemoveAll(s => s.Place == place);
        PlacesChanged();
    }

    private void PlacesChanged()
    {
        historyChanged = true;
        SaveHistory(tell: true);
        Render();
    }
}
