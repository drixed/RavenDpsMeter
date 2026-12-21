using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RavenDpsMeter.Core.Defense;

namespace RavenDpsMeter.App;

/// <summary>
/// The defence tab: the user measures the damage taken, changes one thing (a stone, a piece of armour, the stats) and
/// measures again; the meter tells how much the plain hit changed and whether the change is more than chance.
/// </summary>
public partial class MainWindow
{
    /// <summary>About this many plain hits from one source make an average good to a few per cent.</summary>
    private const int GoodPlainHits = 50;

    /// <summary>The starts of the two measurements compared; empty means the latest two.</summary>
    private readonly List<DateTime> chosenProbes = [];

    private void RenderDefense()
    {
        Hint.Text = "Нажмите «Начать замер» и получите 50–100 ударов от одних и тех же монстров или игрока, затем «Закончить».\n" +
                    "Поменяйте одну вещь – камень, броню, статы – и сделайте второй замер: метр сравнит, стало ли меньше урона";
        var running = tracker.Defense.Current(Now);
        ShowAction(running is null ? "Начать замер" : "Закончить замер",
            running is null ? "Считать удары по вам, пока не нажмёте «Закончить замер»" : "Закончить и сохранить замер под своим названием");
        if (running is not null) AddRunning(running);
        else if (history.Probes.Count == 0) { ShowHint(); return; }
        if (running is null) Clock.Text = $"Замеров: {history.Probes.Count}";
        var legend = Note(Legend);
        legend.Margin = new Thickness(3, 0, 6, 9);
        Rows.Children.Add(legend);

        var pair = ChosenPair();
        if (pair is var (before, after)) AddComparison(DefenseMeter.Compare(before, after));
        foreach (var probe in Enumerable.Reverse(history.Probes)) AddProbe(probe, pair);
    }

    private void AddRunning(Probe probe)
    {
        Clock.Text = Time(probe.Seconds);
        Total.Text = " · идёт замер";
        int best = probe.Sources.Count == 0 ? 0 : probe.Sources.Max(s => s.Plain);
        var head = Head(null, "Идёт замер", "", Text($"{probe.Hits} ударов · обычных {probe.Plain}", 12, dim: true),
            Text(best >= GoodPlainHits ? "хватит" : $"{best}/{GoodPlainHits}", 18, strong: true));
        head.ToolTip = $"Справа – сколько обычных ударов (без крита и без Bash) от самого частого источника.\n" +
                       $"Около {GoodPlainHits} дают средний удар с точностью в несколько процентов";
        var content = Stack(head);
        if (probe.Sources.Count > 0) content.Children.Add(SourceTable(probe));
        var card = Card(content);
        card.BorderBrush = Paint(Hurt, 0x80);
        Rows.Children.Add(card);
    }

    private StackPanel SourceTable(Probe probe)
    {
        var table = Stack(TableLine("От кого", null, Hurt, 1, ["обычный", "удары", "крит", "Bash"]));
        table.Margin = new Thickness(0, 12, 0, 0);
        double most = Math.Max(1, probe.Sources.Max(s => s.Hits));
        foreach (var source in probe.Sources.Take(8))
        {
            var line = TableLine(SourceName(source), source.Hits / most, Hurt, 1,
                [source.Plain == 0 ? "–" : Number((long)source.PlainAverage), $"×{source.Hits}", Percent(source.Crits, source.Hits), Percent(source.Strong, source.Hits)]);
            line.ToolTip = SourceTip(source);
            table.Children.Add(line);
        }
        return table;
    }

    private string SourceTip(ProbeSource s) =>
        $"{SourceName(s)}\nУдаров: {s.Hits}, из них обычных: {s.Plain}\n" +
        $"Обычный удар в среднем: {Number((long)s.PlainAverage)} (разброс ±{Number((long)s.PlainSpread)})\n" +
        $"Крит: {Percent(s.Crits, s.Hits)}, Bash: {Percent(s.Strong - s.DoubleStrong, s.Hits)}, Double Bash: {Percent(s.DoubleStrong, s.Hits)}\n" +
        $"Всего урона: {Number(s.Damage)}, щит поглотил: {Number(s.Absorbed)}\n" +
        "Обычный удар считается вместе с тем, что взял щит, чтобы щит не путал сравнение брони";

    private string SourceName(ProbeSource s) =>
        s.Attacker.Length == 0 ? SkillName(s.Skill)
        : (ulong.TryParse(s.Attacker, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong id) ? PlayerName(id) : s.Attacker) + ": " + SkillName(s.Skill);

    private (Probe Before, Probe After)? ChosenPair()
    {
        chosenProbes.RemoveAll(start => history.Probes.All(p => p.Start != start));
        var chosen = chosenProbes.Count == 2
            ? history.Probes.Where(p => chosenProbes.Contains(p.Start)).ToList()
            : history.Probes.TakeLast(2).ToList();
        return chosen.Count == 2 ? (chosen[0], chosen[1]) : null;
    }

    private void AddComparison(ProbeComparison comparison)
    {
        var (before, after) = (comparison.Before, comparison.After);
        TextBlock value, under;
        if (comparison.Overall is { } overall)
        {
            value = Text(Signed(overall.Change), 20, strong: true);
            value.Foreground = !overall.Sure ? (Brush)FindResource("Dim") : Paint(overall.Change < 0 ? Accent : Hurt);
            under = Text(!overall.Sure ? $"±{Points(overall.Error)}: может быть случайностью, нужно больше ударов"
                : overall.Change < 0 ? $"урона по вам меньше, надёжно (±{Points(overall.Error)})" : $"урона по вам больше, надёжно (±{Points(overall.Error)})", 12, dim: true);
        }
        else
        {
            value = Text("–", 20, strong: true);
            under = Text($"нет источника с {DefenseMeter.MinPlainHits}+ обычными ударами в обоих замерах", 12, dim: true);
        }
        var head = Head(null, $"{before.Name} → {after.Name}", "", Wrapped(under), value);
        head.ToolTip = "Насколько изменился обычный удар по вам (без крита и без Bash, вместе со щитом) от первого замера ко второму.\n" +
                       "Сравниваются только источники, которые били вас в обоих замерах. Минус – урона меньше.\n" +
                       "± – погрешность: разница меньше неё может быть случайной. Чтобы выбрать другие замеры, нажмите на два из них ниже";
        var content = Stack(head);

        var common = comparison.Sources;
        if (common.Count > 0)
        {
            int hitsBefore = common.Sum(c => c.Before.Hits), hitsAfter = common.Sum(c => c.After.Hits);
            var rates = Text($"криты по вам {Percent(common.Sum(c => c.Before.Crits), hitsBefore)} → {Percent(common.Sum(c => c.After.Crits), hitsAfter)} · " +
                             $"Bash и Double Bash {Percent(common.Sum(c => c.Before.Strong), hitsBefore)} → {Percent(common.Sum(c => c.After.Strong), hitsAfter)}", 11.5, dim: true);
            rates.ToolTip = "Доля критов и ударов с Bash по вам у тех же источников: так видна защита от крита и от Bash";
            content.Children.Add(Spaced(Wrapped(rates), 8));

            var table = Stack(TableLine("Источник", null, Hurt, 2, ["было", "стало", "изм."]));
            double most = Math.Max(1, common.Max(c => c.After.Plain));
            table.Margin = new Thickness(0, 10, 0, 0);
            foreach (var c in common.Take(8))
            {
                var line = TableLine(SourceName(c.Before), c.After.Plain / most, Hurt, 2,
                    [Number((long)c.Before.PlainAverage), Number((long)c.After.PlainAverage), Signed(c.Plain.Change)]);
                line.ToolTip = $"{SourceName(c.Before)}\nОбычных ударов: {c.Before.Plain} → {c.After.Plain}\n" +
                               $"Разница {Signed(c.Plain.Change)} ±{Points(c.Plain.Error)}" + (c.Plain.Sure ? ", надёжно" : ", может быть случайностью");
                table.Children.Add(line);
            }
            content.Children.Add(table);
        }
        Rows.Children.Add(Card(content, clickable: false));
    }

    private void AddProbe(Probe probe, (Probe Before, Probe After)? pair)
    {
        string mark = pair is var (a, b) ? probe == a ? "1" : probe == b ? "2" : "" : "";
        var head = Head(null, probe.Name, When(probe.Start), Text($"{probe.Hits} ударов · обычных {probe.Plain} · {Time(probe.Seconds)}", 12, dim: true),
            Text(mark, 18, strong: true));
        head.ToolTip = "Левый клик – выбрать для сравнения (сравниваются два выбранных, по умолчанию последние)\nПравый клик – переименовать или удалить";
        head.MouseLeftButtonDown += (_, _) =>
        {
            if (!chosenProbes.Remove(probe.Start))
            {
                if (chosenProbes.Count == 0 && pair is var (x, y)) chosenProbes.AddRange([x.Start, y.Start]);
                chosenProbes.Remove(probe.Start);
                chosenProbes.Add(probe.Start);
                while (chosenProbes.Count > 2) chosenProbes.RemoveAt(0);
            }
            Render();
        };
        head.MouseRightButtonUp += (_, _) => RenameProbe(probe);
        var content = Stack(head);
        if (mark.Length > 0 && probe.Sources.Count > 0) content.Children.Add(SourceTable(probe));
        var card = Card(content);
        if (mark.Length > 0) card.BorderBrush = Paint(Accent, 0x60);
        Rows.Children.Add(card);
    }

    private void ToggleProbe()
    {
        if (!tracker.Defense.Running)
        {
            tracker.Defense.Start(Now, $"Замер {history.Probes.Count + 1}");
            return;
        }
        var probe = tracker.Defense.Stop(Now);
        if (probe is null || probe.Hits == 0) return; // nothing hit you: nothing to compare
        string? name = RenameWindow.Ask(this, "Название замера", probe.Name, "Например: «без камня», «+20 защиты». Что поменяли, то и напишите");
        if (!string.IsNullOrWhiteSpace(name)) probe.Name = name;
        history.Probes.Add(probe);
        if (history.Probes.Count > History.MaxProbes) history.Probes.RemoveRange(0, history.Probes.Count - History.MaxProbes);
        chosenProbes.Clear();
        historyChanged = true;
        SaveHistory(tell: true);
    }

    private void RenameProbe(Probe probe)
    {
        string? name = RenameWindow.Ask(this, "Название замера", probe.Name, "Пустое поле удалит замер");
        if (name is null) return;
        if (name.Length > 0) probe.Name = name;
        else if (MessageBox.Show(this, $"Удалить замер «{probe.Name}»?", Title, MessageBoxButton.YesNo) == MessageBoxResult.Yes) history.Probes.Remove(probe);
        else return;
        historyChanged = true;
        SaveHistory(tell: true);
        Render();
    }

    private const string Legend =
        "обычный – средний удар по вам без крита и без Bash: по нему видно, сколько срезает броня\n" +
        "крит – доля ударов по вам, которые были критами (примерно вдвое сильнее)\n" +
        "Bash – доля ударов с Bash или Double Bash: к урону добавлена постоянная прибавка\n" +
        "изм. – насколько изменился обычный удар; минус – урона по вам стало меньше";

    private static string Signed(double change) => (change * 100).ToString("+0.0;−0.0;0.0", Ru) + " %";

    private static string Points(double error) => (error * 100).ToString("0.0", Ru) + " %";
}
