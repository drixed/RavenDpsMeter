using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RavenDpsMeter.Core.Combat;
using RavenDpsMeter.Core.Journal;

namespace RavenDpsMeter.App;

/// <summary>The journal tab and everything about keeping the history.</summary>
public partial class MainWindow
{
    private const int FightsShown = 100;

    private readonly History history = History.Load();
    private readonly HashSet<DateTime> openFights = [];
    private bool historyChanged;

    /// <summary>Moves what has ended from the trackers into the history.</summary>
    private void Collect(bool all = false)
    {
        foreach (var fight in tracker.TakeFinished(Now, all))
            historyChanged |= history.Add(fight, PlayerName);
        if (all) farm.End();
        foreach (var session in farm.TakeFinished(Now))
        {
            session.Place = PlaceOf(session);
            history.Put(session);
            historyChanged = true;
        }
    }

    /// <summary>The running session is saved too, so that a crash costs a minute at most.</summary>
    private void SaveHistory(bool tell = false)
    {
        if (CurrentSession() is { } current) { history.Put(current); historyChanged = true; }
        if (!historyChanged || capture is null) return; // a replay is not the user's own history
        try { history.Save(); historyChanged = false; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (tell) MessageBox.Show(this, "Не удалось сохранить history.json: " + e.Message, Title);
        }
    }

    private enum JournalFilter { All, Pve, Pvp }
    private enum JournalOrder { Date, Rate, Damage, Duration }
    private enum SkillOrder { Damage, Average, Hits, Crits }

    private JournalFilter journalFilter;
    private JournalOrder journalOrder;
    private SkillOrder skillOrder;
    private readonly HashSet<(DateTime, string)> openPlayers = [];
    private bool openSummary;

    private static readonly string[] OrderNames = ["по дате", "по DPS", "по урону", "по длительности"];

    private void RenderJournal()
    {
        Hint.Text = "Здесь появятся бои длиннее 10 секунд";
        if (history.Fights.Count == 0) { ShowHint(); return; }
        var shown = history.Fights.Where(f => journalFilter switch
        {
            JournalFilter.Pve => f.Kind == FightKind.Monsters, JournalFilter.Pvp => f.Kind == FightKind.Players, _ => true
        }).ToList();
        Clock.Text = $"Боёв: {shown.Count}";
        if (shown.Count > FightsShown) Total.Text = $" · показаны {FightsShown}";
        Sort.Visibility = Visibility.Visible;
        Sort.Content = (journalOrder == JournalOrder.Rate ? "по " + RateName : OrderNames[(int)journalOrder]) + " ↓";
        Sort.ToolTip = "Порядок боёв: по дате, " + RateName + ", урону или длительности";

        int pve = history.Fights.Count(f => f.Kind == FightKind.Monsters);
        Rows.Children.Add(Chips(
            ($"Все {history.Fights.Count}", journalFilter == JournalFilter.All, () => journalFilter = JournalFilter.All),
            ($"PvE {pve}", journalFilter == JournalFilter.Pve, () => journalFilter = JournalFilter.Pve),
            ($"PvP {history.Fights.Count - pve}", journalFilter == JournalFilter.Pvp, () => journalFilter = JournalFilter.Pvp)));

        var records = new List<UIElement>();
        if (history.BestDps > 0 && journalFilter != JournalFilter.Pvp)
        {
            var figure = Figure("Лучший " + RateName, Number((long)Rate(history.BestDps)), When(history.BestDpsTime), Gold);
            figure.ToolTip = "Ваш лучший " + RateName + " по монстрам в бою не короче 30 секунд";
            records.Add(Card(figure, clickable: false));
        }
        if (history.BiggestHit > 0)
        {
            var figure = Figure("Лучший удар", Number(history.BiggestHit), SkillName(history.BiggestHitSkill), Gold);
            figure.ToolTip = "Ваш самый сильный удар, бой " + When(history.BiggestHitTime);
            records.Add(Card(figure, clickable: false));
        }
        if (records.Count > 0) Rows.Children.Add(Beside([.. records]));
        if (shown.Count == 0) { Rows.Children.Add(Text("Таких боёв ещё нет", 12, dim: true)); return; }
        AddSummary(shown);

        IEnumerable<FightRecord> ordered = journalOrder switch
        {
            JournalOrder.Rate => shown.OrderByDescending(f => f.Me?.Dps ?? 0),
            JournalOrder.Damage => shown.OrderByDescending(f => f.Damage),
            JournalOrder.Duration => shown.OrderByDescending(f => f.Seconds),
            _ => Enumerable.Reverse(shown)
        };
        foreach (var fight in ordered.Take(FightsShown)) AddFight(fight);
    }

    /// <summary>Your skills over all the fights shown: what does the damage, and how.</summary>
    private void AddSummary(List<FightRecord> fights)
    {
        var mine = fights.Select(f => f.Me).OfType<FightPlayer>().Where(p => p.Skills.Count > 0).ToList();
        if (mine.Count == 0) return;
        double active = mine.Sum(p => p.ActiveSeconds);
        long damage = mine.Sum(p => p.Damage);
        var head = Head(null, "Ваши скиллы", $"{mine.Count} {Plural(mine.Count, "бой", "боя", "боёв")}",
            Text($"{Short(damage)} урона · бил {Time(active)}", 12, dim: true), Text(Number((long)Rate(damage / Math.Max(1, active))), 18, strong: true));
        head.ToolTip = $"Все ваши скиллы за показанные бои вместе. Справа – средний {RateName} за время, когда вы били\n" +
                       "Бои, записанные до обновления, без скиллов и сюда не входят\nЛевый клик – открыть";
        head.MouseLeftButtonDown += (_, _) => { openSummary = !openSummary; Render(); };
        var content = Stack(head);
        if (openSummary)
        {
            int hits = mine.Sum(p => p.Hits);
            content.Children.Add(Spaced(Wrapped(Text($"удары {Number(hits)} · крит {Percent(mine.Sum(p => p.Crits), hits)} · Bash {Percent(mine.Sum(p => p.Strong - p.DoubleStrong), hits)}" +
                $" · Double Bash {Percent(mine.Sum(p => p.DoubleStrong), hits)}", 11.5, dim: true)), 8));
            content.Children.Add(SkillTable(FightRecord.Sum(mine), Gold));
        }
        var card = Card(content, compact: true);
        card.BorderBrush = Paint(Gold, 0x60);
        Rows.Children.Add(card);
    }

    private void AddFight(FightRecord fight)
    {
        var me = fight.Me;
        double best = history.BestDps > 0 ? history.BestDps : 1;
        bool pvp = fight.Kind == FightKind.Players;
        var head = Head(null, When(fight.Start), pvp ? "PvP" : "PvE", Text($"{Time(fight.Seconds)} · {Short(fight.Damage)} урона", 12, dim: true),
            Text(Number((long)Rate(me?.Dps ?? 0)), 18, strong: true));
        head.ToolTip = $"{Full(fight.Start)} – {fight.End.ToLocalTime():HH:mm:ss}\nВаш {RateName}\nВесь урон: {Number(fight.Damage)}\nЛевый клик – игроки и скиллы";
        head.MouseLeftButtonDown += (_, _) => { if (!openFights.Remove(fight.Start)) openFights.Add(fight.Start); Render(); };
        var content = Stack(head, Track((me?.Dps ?? 0) / best, pvp ? ClassLook.Enemy : Accent, 3, 6));
        Rows.Children.Add(Card(content, compact: true));
        if (!openFights.Contains(fight.Start)) return;
        content.Children.Add(Spaced(Text($"{Full(fight.Start)} – {fight.End.ToLocalTime():HH:mm:ss} · бой {Time(fight.Seconds)}", 11.5, dim: true), 8));
        AddSide(pvp ? "Отряд" : "Игроки", RateName, fight.Players.Where(p => !p.Opponent).ToList());
        AddSide("Противники", "нанёс", fight.Players.Where(p => p.Opponent).ToList());

        // shares and bars compare the player with their own side
        void AddSide(string title, string column, List<FightPlayer> side)
        {
            if (side.Count == 0) return;
            var heading = TableLine(title, null, Accent, column, "доля");
            heading.Margin = new Thickness(0, 12, 0, 0);
            content.Children.Add(heading);
            double total = Math.Max(1, side.Sum(p => p.Damage)), most = Math.Max(1, side.Max(p => p.Damage));
            foreach (var p in side.OrderByDescending(p => p.Damage))
            {
                var color = p.Opponent ? ClassLook.Enemy : ClassLook.ColorOf(p.ClassId);
                var key = (fight.Start, p.Id);
                bool open = openPlayers.Contains(key);
                var line = TableLine((open ? "▾ " : "▸ ") + data.Players.GetValueOrDefault(p.Id, p.Name), p.Damage / most, color,
                    Number(p.Opponent ? p.Damage : (long)Rate(p.Dps)), Share(p.Damage / total));
                line.ToolTip = $"{ClassName(p.ClassId)}\nУрон: {Number(p.Damage)}".TrimStart() + "\nЛевый клик – скиллы";
                line.MouseLeftButtonDown += (_, e) => { e.Handled = true; if (!openPlayers.Remove(key)) openPlayers.Add(key); Render(); };
                content.Children.Add(line);
                if (open) content.Children.Add(PlayerDetail(p, color));
            }
        }
    }

    private StackPanel PlayerDetail(FightPlayer p, Color color)
    {
        var detail = new StackPanel { Margin = new Thickness(12, 6, 0, 6) };
        if (p.Skills.Count == 0)
        {
            detail.Children.Add(Text("Скиллы не записаны: бой был до обновления", 11.5, dim: true));
            return detail;
        }
        string active = p.Opponent ? "" : $" · бил {Time(p.ActiveSeconds)}";
        detail.Children.Add(Wrapped(Text($"урон {Number(p.Damage)} · удары {Number(p.Hits)} · крит {Percent(p.Crits, p.Hits)} · Bash {Percent(p.Strong - p.DoubleStrong, p.Hits)} · Double Bash {Percent(p.DoubleStrong, p.Hits)}{active}", 11.5, dim: true)));
        if (!p.Opponent) detail.Children.Add(Wrapped(Text($"получил {Number(p.Taken)}, щит поглотил {Number(p.Absorbed)}", 11.5, dim: true)));
        detail.Children.Add(SkillTable(p.Skills, color));
        return detail;
    }

    /// <summary>Skills with the column they are sorted by; a click on the heading picks the next column.</summary>
    private StackPanel SkillTable(List<FightSkill> skills, Color color)
    {
        string[] names = ["урон", "сред.", "удары", "крит", "дальн."];
        names[(int)skillOrder] += " ↓";
        var heading = TableLine("Скилл", null, color, 2, names, range: 4);
        heading.Cursor = System.Windows.Input.Cursors.Hand;
        heading.ToolTip = "Нажмите, чтобы сортировать по другому столбцу: урон, средний удар, число ударов, доля критов\n\n" + RangeHelp;
        heading.MouseLeftButtonDown += (_, e) => { e.Handled = true; skillOrder = (SkillOrder)(((int)skillOrder + 1) % 4); Render(); };
        var table = Stack(heading);
        table.Margin = new Thickness(0, 10, 0, 0);
        var sorted = skillOrder switch
        {
            SkillOrder.Average => skills.OrderByDescending(s => s.Average),
            SkillOrder.Hits => skills.OrderByDescending(s => s.Hits),
            SkillOrder.Crits => skills.OrderByDescending(s => s.Hits == 0 ? 0 : (double)s.Crits / s.Hits),
            _ => skills.OrderByDescending(s => s.Damage)
        };
        double total = Math.Max(1, skills.Sum(s => s.Damage));
        foreach (var skill in sorted)
        {
            var kinds = Kinds(skill.Damage, skill.CritDamage, skill.StrongDamage, skill.BothDamage, skill.DoubleDamage);
            bool split = skill.CritDamage + skill.StrongDamage + skill.BothDamage > 0; // older fights did not count it
            var line = TableLine(SkillName(skill.Skill), skill.Damage / total, color, 2,
                [Short(skill.Damage), skill.Hits == 0 ? "–" : Short(skill.Average), $"×{skill.Hits}", Percent(skill.Crits, skill.Hits),
                 Range(skill.Range, skill.MaxRange, skill.Casts)], range: 4, kinds: split ? kinds : null);
            line.ToolTip = $"{SkillName(skill.Skill)}\nУрон: {Number(skill.Damage)}, доля {Share(skill.Damage / total)}\n" +
                           $"Средний удар: {Number((long)skill.Average)}, самый сильный: {Number(skill.Biggest)}\n" +
                           $"Ударов: {skill.Hits}, крит: {Percent(skill.Crits, skill.Hits)}\n" +
                           $"Bash: {Percent(skill.Strong - skill.DoubleStrong, skill.Hits)}, Double Bash: {Percent(skill.DoubleStrong, skill.Hits)}\n" +
                           (split ? KindsTip(kinds) + "\n" : "") +
                           $"{RangeTip(skill.Range, skill.MaxRange, skill.Casts)}\n" +
                           $"Номер в игре: {skill.Skill}\nПравый клик – назвать скилл";
            line.MouseRightButtonUp += (_, _) => RenameSkill(skill.Skill);
            table.Children.Add(line);
        }
        return table;
    }

    private static TextBlock Wrapped(TextBlock text)
    {
        text.TextWrapping = TextWrapping.Wrap;
        return text;
    }

    private static T Spaced<T>(T element, double above) where T : FrameworkElement
    {
        element.Margin = new Thickness(0, above, 0, 0);
        return element;
    }

    private static string Plural(int n, string one, string few, string many) =>
        (n % 100 is >= 11 and <= 14) ? many : (n % 10) switch { 1 => one, >= 2 and <= 4 => few, _ => many };

    private static string Full(DateTime utc) => utc.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss", Ru);

    private static string When(DateTime utc) =>
        utc.ToLocalTime() is var t && t.Date == DateTime.Today ? t.ToString("HH:mm", Ru) : t.ToString("dd.MM HH:mm", Ru);
}
