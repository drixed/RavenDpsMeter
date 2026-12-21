using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using RavenDpsMeter.Core.Combat;

namespace RavenDpsMeter.App;

/// <summary>The fight tab.</summary>
public partial class MainWindow
{
    private const int RoomyPlayers = 3; // more of them get smaller cards

    private readonly HashSet<ulong> expanded = [];
    private readonly HashSet<(ulong Player, ulong Skill)> openSkills = [];
    private FightKind kind = FightKind.Monsters;
    private bool showOutsiders, sortByTaken;
    private static readonly Color Grey = Color.FromRgb(0x94, 0x9C, 0xA5);

    private void RenderFight()
    {
        var now = Now;
        bool pvp = kind == FightKind.Players;
        ShowAction("Сброс", pvp ? "Начать бой заново и убрать драки рядом" : "Начать бой заново");
        Sort.Visibility = Visibility.Visible;
        Sort.Content = sortByTaken ? "по полученному ↓" : $"по {RateName} ↓";
        Sort.ToolTip = "Порядок игроков: по нанесённому или по полученному урону";
        // among players the others are shown as fights of their own below yours
        var fight = tracker.Snapshot(now, kind, showOutsiders && !pvp);
        ShowMode(Pve, "PvE", FightKind.Monsters, now);
        ShowMode(Pvp, "PvP", FightKind.Players, now);
        var ours = fight.Players.Select(p => p.Id).ToHashSet();
        var others = pvp ? tracker.Brawls(now).Where(b => !b.Players.Any(p => p.IsMe || ours.Contains(p.Id))).ToList() : [];
        Hint.Text = pvp ? "Ударьте игрока или получите от него, и бой появится здесь.\nНиже будут драки других игроков рядом"
            : "Ударьте монстра, и бой появится здесь";
        Clock.Text = Time(fight.Duration.TotalSeconds);
        Total.Text = fight.TotalDamage == 0 ? fight.Players.Count == 0 && others.Count > 0 ? " · вы не в бою" : ""
            : $" · {Number(fight.TotalDamage)} урона" + (fight.Active ? "" : " · бой окончен");
        if (fight.Players.Count == 0 && others.Count == 0) { ShowHint(); return; }
        if (fight.Players.Count > 0) AddOwnFight(fight);
        foreach (var brawl in others) AddBrawl(brawl, now);
    }

    private void AddOwnFight(FightSnapshot fight)
    {

        bool compact = fight.Players.Count + fight.Opponents.Count > RoomyPlayers;
        if (kind == FightKind.Players)
            Rows.Children.Add(Section(fight.Players.Any(p => p.Side == Side.Outsider) ? "Отряд и чужие" : "Ваш отряд", sortByTaken ? "получил" : RateName, Accent));
        AddPlayers(fight.Players, compact);
        if (fight.Opponents.Count > 0)
        {
            Rows.Children.Add(Section("Противники", sortByTaken ? "получил от вас" : "нанёс вам", ClassLook.Enemy));
            AddPlayers(fight.Opponents, compact);
        }
        if (fight.Outsiders > 0 && kind == FightKind.Monsters)
            Rows.Children.Add(TextButton(showOutsiders ? "Скрыть игроков не из отряда" : $"Рядом бьют и чужие: {fight.Outsiders} – показать",
                "Игра присылает удары всех, кто рядом. Чужие не входят в общий урон и время боя", () => { showOutsiders = !showOutsiders; Render(); }));
    }

    /// <summary>A fight among other players nearby, sorted into the parties of its players.</summary>
    private void AddBrawl(BrawlSnapshot brawl, DateTime now)
    {
        {
            string when = brawl.Active ? "идёт" : now - brawl.Last < TimeSpan.FromMinutes(1) ? "только что закончилась" : $"закончилась {Span(now - brawl.Last)} назад";
            Rows.Children.Add(Section("Драка рядом · " + when, $"{Time(brawl.Duration.TotalSeconds)} · {Short(brawl.Players.Sum(p => p.Damage))} урона",
                brawl.Active ? Accent : Grey));
            Rows.Children.Add(WhoHitWhom(brawl, now));
            double best = Math.Max(1, brawl.Players.Max(Measure));
            int number = 0;
            foreach (var group in brawl.Groups)
            {
                string name = group.Mine ? "Ваш отряд" : !group.Known ? "Отряд неизвестен" : group.Party == 0 ? "Без отряда" : $"Отряд {++number}";
                var line = new DockPanel { Margin = new Thickness(3, 3, 14, 5), Background = Brushes.Transparent };
                var right = Text($"{group.Players.Count} · урон {Short(group.Players.Sum(p => p.Damage))}", 11.5, dim: true);
                DockPanel.SetDock(right, Dock.Right);
                line.Children.Add(right);
                line.Children.Add(Text(name, 12, strong: true));
                line.ToolTip = !group.Known ? "Игра не прислала, в каком отряде эти игроки. Номер отряда виден в эффектах их скиллов"
                    : group.Party == 0 ? "Эти игроки не в отряде, каждый сам по себе" : "Игроки одного отряда";
                Rows.Children.Add(line);
                foreach (var player in group.Players.OrderByDescending(Measure)) Rows.Children.Add(PlayerCard(player, best, compact: true));
            }
        }
    }

    private bool wasPve, wasPvp;
    private DateTime newestBrawl;

    /// <summary>
    /// Shows the mode where the action is: a fight of yours that starts, PvP before PvE; when you fight nobody, PvP for a
    /// new fight nearby. It happens only when a fight starts, so a mode chosen by hand stays until your next fight.
    /// </summary>
    private void FollowFight(DateTime now)
    {
        bool pve = tracker.Snapshot(now, FightKind.Monsters) is { Active: true, Players.Count: > 0 };
        bool pvp = tracker.Snapshot(now, FightKind.Players) is { Active: true, Players.Count: > 0 };
        var brawl = tracker.Brawls(now).FirstOrDefault(b => b.Active);
        bool newBrawl = brawl is not null && brawl.First > newestBrawl;
        if (newBrawl) newestBrawl = brawl!.First;

        if (pvp && !wasPvp) kind = FightKind.Players;
        else if (pve && !wasPve && !pvp) kind = FightKind.Monsters;
        else if (newBrawl && !pve && !pvp) kind = FightKind.Players;
        (wasPve, wasPvp) = (pve, pvp);
    }

    private const int PairsShown = 6;

    /// <summary>One line for each attacker and target; the arrow is lit while the attacker is still hitting.</summary>
    private Border WhoHitWhom(BrawlSnapshot brawl, DateTime now)
    {
        var players = brawl.Players.ToDictionary(p => p.Id);
        var list = Stack(TableLine("Кто кого бил", null, Grey, "урон ↓", "удары"));
        foreach (var hit in brawl.Hits.Take(PairsShown))
        {
            bool now_ = brawl.Active && now - hit.Last <= CombatTracker.ActiveGap;
            var line = new DockPanel { Margin = new Thickness(0, 5, 0, 0), Background = Brushes.Transparent };
            foreach (string column in new[] { $"×{hit.Hits}", Number(hit.Damage) })
            {
                var cell = Text(column, 12.5, dim: column.StartsWith('×'));
                (cell.Width, cell.TextAlignment) = (column.StartsWith('×') ? 44 : 66, TextAlignment.Right);
                DockPanel.SetDock(cell, Dock.Right);
                line.Children.Add(cell);
            }
            var who = Text("", 12.5);
            who.Inlines.Add(Name(hit.Attacker));
            who.Inlines.Add(new Run(now_ ? "  бьёт  " : "  →  ") { Foreground = now_ ? Paint(Hurt) : (Brush)FindResource("Dim"), FontWeight = now_ ? FontWeights.SemiBold : FontWeights.Normal });
            who.Inlines.Add(Name(hit.Target));
            line.Children.Add(who);
            line.ToolTip = $"{PlayerName(hit.Attacker)} {(now_ ? "бьёт" : "бил")} {PlayerName(hit.Target)}: {Number(hit.Damage)} урона за {hit.Hits} ударов";
            list.Children.Add(line);
        }
        if (brawl.Hits.Count > PairsShown) list.Children.Add(Text($"и ещё {brawl.Hits.Count - PairsShown}", 11.5, dim: true));
        return Card(list, compact: true, clickable: false);

        Run Name(ulong id) => new(PlayerName(id)) { FontWeight = FontWeights.SemiBold,
            Foreground = players.TryGetValue(id, out var p) && p.ClassId > 0 ? Paint(ClassLook.ColorOf(p.ClassId)) : (Brush)FindResource("Text") };
    }

    private double Measure(PlayerRow player) => sortByTaken ? player.TakenDamage : player.Damage;

    private void AddPlayers(IReadOnlyList<PlayerRow> players, bool compact)
    {
        var sorted = players.OrderByDescending(Measure).ToList();
        double best = Math.Max(1, Measure(sorted[0]));
        foreach (var player in sorted) Rows.Children.Add(PlayerCard(player, best, compact));
    }

    private Border PlayerCard(PlayerRow player, double best, bool compact)
    {
        compact |= Look.Compact;
        bool opponent = player.Side == Side.Opponent;
        var color = opponent ? ClassLook.Enemy : ClassLook.ColorOf(player.ClassId);
        string dealt = Number(opponent ? player.Damage : (long)Rate(player.Dps));

        // the number the players are sorted by is the big one, the other goes under the name
        var value = Text(sortByTaken ? Number(player.TakenDamage) : dealt, compact ? 18 : 22, strong: true);
        if (sortByTaken) value.Foreground = Paint(Hurt);
        var under = Text("", 12, dim: true);
        under.Inlines.Add($"{Share(player.Share)} урона{(opponent ? " по вам" : "")} · {(sortByTaken ? opponent ? "нанёс " : RateName + " " : "получил ")}");
        under.Inlines.Add(new Run(sortByTaken ? dealt : Number(player.TakenDamage)) { Foreground = sortByTaken ? (Brush)FindResource("Text") : Paint(Hurt) });

        string name = PlayerName(player);
        var head = Head(Look.Icons ? Tile(ClassLook.SignOf(player.ClassId), color, compact ? 28 : 36) : null, name, ClassName(player.ClassId), under, value);
        head.ToolTip = (opponent ? $"Нанёс вашему отряду: {Number(player.Damage)}" : $"Нанёс: {Number(player.Damage)}") +
                       (opponent ? "" : $"\n{RateName} считается по времени, когда бил: {Time(player.ActiveTime.TotalSeconds)}. За весь бой с паузами – {Number((long)Rate(player.FightDps))}") +
                       $"\nУдаров: {player.Hits}, криты: {Percent(player.Crits, player.Hits)}" +
                       $"\nПолучил{(opponent ? " от вашего отряда" : "")}: {Number(player.TakenDamage)}, ещё {Number(player.Absorbed)} поглотил щит" +
                       (player.Side == Side.Outsider ? "\nНе из вашего отряда" : "") + "\nЛевый клик – подробности, правый – переименовать";
        head.MouseLeftButtonDown += (_, _) => { if (!expanded.Remove(player.Id)) expanded.Add(player.Id); Render(); };
        head.MouseRightButtonUp += (_, _) => Rename("Имя игрока", data.Players, Key(player.Id), name);

        var content = Stack(head, Track(Measure(player) / best, color, compact ? 3 : 4, compact ? 6 : 9));
        if (expanded.Contains(player.Id))
        {
            if (player.Skills.Count > 0) content.Children.Add(Skills(player, color));
            if (player.Taken.Count > 0) content.Children.Add(Sources(player));
        }
        var card = Card(content, compact);
        if (player.IsMe) card.BorderBrush = Paint(color, 0x80);
        if (player.Side == Side.Outsider) card.Opacity = 0.55;
        return card;
    }

    private StackPanel Skills(PlayerRow player, Color color)
    {
        var summary = Text($"удары: крит {Percent(player.Crits, player.Hits)} · Bash {Percent(player.Strong - player.DoubleStrong, player.Hits)} · Double Bash {Percent(player.DoubleStrong, player.Hits)}", 11.5, dim: true);
        summary.ToolTip = "Доля ударов. Bash добавляет к урону постоянную прибавку, Double Bash – две.\nКрит считается отдельно: удар может быть и критом, и Bash сразу";
        var heading = TableLine("Чем бил", null, color, 1, ["урон ↓", "удары", "крит", "дальн.", "доля"], range: 3);
        heading.ToolTip = RangeHelp;
        var all = Kinds(player.Damage, player.Skills.Sum(s => s.CritDamage), player.Skills.Sum(s => s.StrongDamage), player.Skills.Sum(s => s.BothDamage),
            player.Skills.Sum(s => s.DoubleDamage));
        var table = Stack(heading, summary, Spaced(KindsLegend(all), 2));
        if (player.Side != Side.Opponent)
        {
            var time = Text($"бил {Time(player.ActiveTime.TotalSeconds)} · {RateName} за весь бой с паузами {Number((long)Rate(player.FightDps))}", 11.5, dim: true);
            time.ToolTip = $"В {RateName} входит только время, когда игрок бил. Пауза между ударами дольше {CombatTracker.ActiveGap.TotalSeconds:0} с\n(бег, контроль, ожидание) засчитывается как {CombatTracker.ActiveGap.TotalSeconds:0} с";
            table.Children.Add(time);
        }
        table.Margin = new Thickness(0, 14, 0, 0);
        double best = Math.Max(1, player.Skills[0].Damage);
        foreach (var skill in player.Skills)
        {
            var kinds = Kinds(skill.Damage, skill.CritDamage, skill.StrongDamage, skill.BothDamage, skill.DoubleDamage);
            var line = TableLine(SkillName(skill.SkillId), skill.Damage / best, color, 1,
                [Number(skill.Damage), $"×{skill.Hits}", Percent(skill.Crits, skill.Hits), Range(skill.Range, skill.MaxRange, skill.Casts), Share(skill.Share)], range: 3, kinds: kinds);
            line.ToolTip = $"Попаданий: {skill.Hits}\nКрит: {Percent(skill.Crits, skill.Hits)}\n" +
                           $"Bash: {Percent(skill.Strong - skill.DoubleStrong, skill.Hits)}, Double Bash: {Percent(skill.DoubleStrong, skill.Hits)}\n" +
                           $"Самый сильный: {Number(skill.Biggest)}\n{KindsTip(kinds)}\n{RangeTip(skill.Range, skill.MaxRange, skill.Casts, skill.LastRange)}\nНомер в игре: {skill.SkillId}\nЛевый клик – цифры по видам удара и последние касты, правый – назвать скилл";
            line.MouseRightButtonUp += (_, _) => RenameSkill(skill.SkillId);
            var key = (player.Id, skill.SkillId);
            line.MouseLeftButtonDown += (_, e) => { e.Handled = true; if (!openSkills.Remove(key)) openSkills.Add(key); Render(); };
            table.Children.Add(line);
            if (openSkills.Contains(key)) table.Children.Add(SkillDetail(skill));
        }
        return table;
    }

    /// <summary>Under an opened skill: what each kind of hit dealt, and the last casts one by one.</summary>
    private Border SkillDetail(SkillRow skill)
    {
        var table = Stack(TableLine("Вид удара", null, HitKinds[0].Color, 3, ["урон", "средний", "макс.", "удары"]));
        for (int k = 0; k < skill.ByKind.Count; k++)
        {
            var kind = skill.ByKind[k];
            if (kind.Damage == 0 && kind.Hits == 0) continue;
            var line = TableLine(HitKinds[k].Name, kind.Damage / Math.Max(1.0, skill.Damage), HitKinds[k].Color, 3,
                [Number(kind.Damage), kind.Hits == 0 ? "–" : Number((long)kind.Average), kind.Hits == 0 ? "–" : Number(kind.Biggest), $"×{kind.Hits}"]);
            line.ToolTip = $"{HitKinds[k].Name}: {Number(kind.Damage)} урона, {Share(kind.Damage / Math.Max(1.0, skill.Damage))} урона скилла\n" +
                           $"Ударов: {kind.Hits}, в среднем {Number((long)kind.Average)}, самый сильный {Number(kind.Biggest)}\n" +
                           "Средний – урон вместе с тиками и добавками, делённый на число ударов этого вида";
            line.Cursor = null;
            table.Children.Add(line);
        }
        if (skill.Recent.Count > 0)
        {
            var title = Text($"Последние касты (до {CombatTracker.RecentKept})", 11.5, strong: true);
            title.Margin = new Thickness(0, 12, 0, 2);
            table.Children.Add(title);
            foreach (var cast in skill.Recent.Reverse().Take(10)) table.Children.Add(CastLine(cast));
        }
        return new Border
        {
            Child = table, Margin = new Thickness(10, 6, 0, 6), Padding = new Thickness(10, 2, 0, 4),
            BorderThickness = new Thickness(2, 0, 0, 0), BorderBrush = (Brush)FindResource("Line")
        };
    }

    private DockPanel CastLine(SkillCast cast)
    {
        var line = new DockPanel { Margin = new Thickness(0, 3, 0, 0) };
        var damage = Text(Number(cast.Damage), 12.5);
        damage.Foreground = Paint(HitKinds[cast.Kind].Color);
        DockPanel.SetDock(damage, Dock.Right);
        line.Children.Add(damage);
        var time = Text(cast.Time.ToLocalTime().ToString("HH:mm:ss", Ru) + "  ", 11.5, dim: true);
        line.Children.Add(time);
        string[] tags =
        [
            .. cast.Hits == 0 ? ["урон со временем"] : (string[])[],
            .. cast.Critical ? ["крит"] : (string[])[],
            .. cast.Bash switch { 1 => ["Bash"], 2 => ["Double Bash"], _ => (string[])[] },
            .. cast.Hits > 0 && !cast.Critical && cast.Bash == 0 ? ["обычный"] : (string[])[],
            .. cast.Targets > 1 ? [$"{cast.Targets} {Plural(cast.Targets, "цель", "цели", "целей")}"] : (string[])[],
            .. cast.Distance is { } d ? [$"{Metres(d)} м"] : (string[])[]
        ];
        line.Children.Add(Text(string.Join(" · ", tags), 12));
        line.ToolTip = $"Каст в {cast.Time.ToLocalTime():HH:mm:ss}: {Number(cast.Damage)} урона" +
                       (cast.Hits > 0 ? $", {cast.Hits} {Plural(cast.Hits, "удар", "удара", "ударов")} по {cast.Targets} {Plural(cast.Targets, "цели", "целям", "целям")}" : "") +
                       "\nЦвет числа – вид удара: серый – обычный, золотой – крит, фиолетовый – Bash, розовый – Double Bash, оранжевый – крит + Bash";
        return line;
    }

    /// <summary>Who hit the player: monsters by kind, players by name and skill.</summary>
    private StackPanel Sources(PlayerRow player)
    {
        var table = Stack(TableLine("От кого получил", null, Hurt, "урон ↓", "удары", "макс.", "доля"),
            Text($"щит поглотил ещё {Number(player.Absorbed)}", 11.5, dim: true));
        table.Margin = new Thickness(0, 16, 0, 0);
        double best = Math.Max(1, player.Taken[0].Damage);
        foreach (var skill in player.Taken)
        {
            var line = TableLine((skill.Source == 0 ? "" : PlayerName(skill.Source) + ": ") + SkillName(skill.SkillId), skill.Damage / best, Hurt,
                Number(skill.Damage), $"×{skill.Hits}", Number(skill.Biggest), Share(skill.Share));
            line.ToolTip = $"Попаданий: {skill.Hits}\nМакс. удар: {Number(skill.Biggest)}\nПоглотил щит: {Number(skill.Absorbed)}\n" +
                           $"Крит: {Percent(skill.Crits, skill.Hits)}\nBash: {Percent(skill.Strong - skill.DoubleStrong, skill.Hits)}, Double Bash: {Percent(skill.DoubleStrong, skill.Hits)}\n" +
                           $"Номер в игре: {skill.SkillId}\nПравый клик – назвать";
            line.MouseRightButtonUp += (_, _) => RenameSkill(skill.SkillId);
            table.Children.Add(line);
        }
        return table;
    }

    private void ShowMode(Button button, string name, FightKind of, DateTime now)
    {
        // the dot says that a fight is going on in the mode that is not shown
        button.Content = name + (kind != of && tracker.Snapshot(now, of) is { Active: true, Players.Count: > 0 } ? " •" : "");
        Choose(button, kind == of, filled: true);
    }

    private void Mode_Click(object sender, RoutedEventArgs e)
    {
        kind = sender == Pvp ? FightKind.Players : FightKind.Monsters;
        Render();
        Scroller.ScrollToTop();
    }

    private void Sort_Click(object sender, RoutedEventArgs e)
    {
        if (tab == Tab.Journal) journalOrder = (JournalOrder)(((int)journalOrder + 1) % 4);
        else sortByTaken = !sortByTaken;
        Render();
    }

    private static string Share(double part) => part.ToString("P0", Ru);
}
