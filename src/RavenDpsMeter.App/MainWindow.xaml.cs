using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using RavenDpsMeter.App.Capture;
using RavenDpsMeter.Core;
using RavenDpsMeter.Core.Combat;
using RavenDpsMeter.Core.Protocol;

namespace RavenDpsMeter.App;

public partial class MainWindow : Window
{
    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");
    private readonly UserData data = UserData.Load();
    private readonly CombatTracker tracker;
    private readonly LiveCapture? capture;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly DispatcherTimer nameTimer = new() { Interval = TimeSpan.FromMinutes(1) };
    private readonly DateTime? replayEnd;
    private int savedNames;
    private Tab tab = Tab.Fight;

    private enum Tab { Fight, Farm, Places, Journal, Defense, Settings }

    private DateTime Now => replayEnd ?? DateTime.UtcNow;

    public MainWindow(string? replay)
    {
        InitializeComponent();
        tab = beforeSettings = Enum.Parse<Tab>(data.Look.Start);
        ApplyLook();
        tracker = new CombatTracker(TimeSpan.FromSeconds(Math.Clamp(data.IdleSeconds, 3, 600)));
        PlaceWindow();

        if (replay is null)
        {
            capture = new LiveCapture(tracker, farm);
            capture.Start();
        }
        else
        {
            var pipeline = new MeterPipeline(tracker, farm);
            foreach (var segment in CaptureFile.Read(replay)) { pipeline.Accept(segment); replayEnd = segment.Time; }
            if (tracker.Snapshot(replayEnd ?? DateTime.UtcNow).Players is [var top, ..]) expanded.Add(top.Id);
        }

        timer.Tick += (_, _) => Tick();
        nameTimer.Tick += (_, _) => { KeepNames(); SaveHistory(); };
        nameTimer.Start();
        timer.Start();
        Collect();
        Render();
        if (capture is not null)
        {
            Updater.CleanUp();
            if (data.CheckUpdates) _ = CheckUpdates(quiet: true);
        }
    }

    private void Tick()
    {
        int fights = history.Fights.Count;
        Collect();
        FollowFight(Now);
        // the journal changes only with a new fight, so it is not redrawn all the time
        if (tab is not (Tab.Journal or Tab.Settings) || tab == Tab.Journal && history.Fights.Count != fights) Render();
        else ShowStatus();
    }

    private void PlaceWindow()
    {
        (Width, Height) = (Math.Max(MinWidth, data.Width), Math.Max(MinHeight, data.Height));
        if (data.Left is not { } left || data.Top is not { } top) return;
        double right = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth;
        double bottom = SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight;
        if (left > right - 60 || top > bottom - 40 || left + Width < SystemParameters.VirtualScreenLeft + 60
            || top < SystemParameters.VirtualScreenTop) return; // a monitor was unplugged
        WindowStartupLocation = WindowStartupLocation.Manual;
        (Left, Top) = (left, top);
    }

    private void Render()
    {
        Rows.Children.Clear();
        (Clock.Text, Total.Text) = ("", "");
        Hint.Visibility = Visibility.Collapsed;
        TabAction.Visibility = Sort.Visibility = Visibility.Collapsed;
        Modes.Visibility = tab == Tab.Fight && Look.Modes ? Visibility.Visible : Visibility.Collapsed;
        foreach (Button button in Tabs.Children)
            Choose(button, (string)button.Tag == tab.ToString(), filled: false);
        Choose(SettingsButton, tab == Tab.Settings, filled: false);
        ShowStatus();
        switch (tab)
        {
            case Tab.Farm: RenderFarm(); break;
            case Tab.Places: RenderPlaces(); break;
            case Tab.Journal: RenderJournal(); break;
            case Tab.Defense: RenderDefense(); break;
            case Tab.Settings: RenderSettings(); break;
            default: RenderFight(); break;
        }
    }

    private static void Choose(Button button, bool chosen, bool filled)
    {
        button.FontWeight = chosen ? FontWeights.SemiBold : FontWeights.Normal;
        if (chosen) button.SetResourceReference(ForegroundProperty, "Text"); else button.ClearValue(ForegroundProperty);
        if (chosen && filled) button.SetResourceReference(BackgroundProperty, "Line"); else button.ClearValue(BackgroundProperty);
    }

    private void ShowHint() => Hint.Visibility = Visibility.Visible;

    private void ShowAction(string text, string? tip)
    {
        (TabAction.Content, TabAction.ToolTip, TabAction.Visibility) = (text, tip, Visibility.Visible);
    }

    private void ShowStatus()
    {
        // who the meter takes for you: if it is someone else, your hits count as a stranger's
        var me = tracker.Me;
        StatusText.Text = (capture?.Status ?? "Просмотр записи") + (capture?.RecordingPath is not null ? " · идёт запись" : "") + (me is { } id ? " · вы: " + (tracker.NameOf(id) ?? data.SeenNames.GetValueOrDefault(Key(id)) ?? $"Игрок {Key(id)[^3..]}") : " · ищу вас");
        StatusText.ToolTip = (capture is { Ok: false } c ? c.Status + "\n\n" : "") + (me is not { } who ? "Метр ещё не знает, кто из игроков вы. Узнает по вашим первым ударам"
            : $"Метр считает вами: {tracker.NameOf(who) ?? data.SeenNames.GetValueOrDefault(Key(who)) ?? "имя не пришло"} ({Key(who)})\n" +
              $"Отряд: {tracker.PartyOf(who) switch { null => "игра ещё не прислала", 0 => "без отряда", var p => p.Value.ToString("X") }}");
        Light.Fill = (Brush)FindResource(capture is null || capture.Ok ? "Accent" : "Dim");
        Bottom.Visibility = Look.Status || newRelease is not null ? Visibility.Visible : Visibility.Collapsed;
        LastSkill.Visibility = tab == Tab.Fight && tracker.LastOwnSkill is not null ? Visibility.Visible : Visibility.Collapsed;
        if (tracker.LastOwnSkill is { } own) LastSkill.Content = "Последний: " + SkillName(own);
    }

    private string PlayerName(PlayerRow player)
    {
        if (data.Players.TryGetValue(Key(player.Id), out var name)) return name;
        if (player.IsMe) return "Вы";
        return player.Name ?? PlayerName(player.Id);
    }

    private string PlayerName(ulong id)
    {
        string key = Key(id);
        return data.Players.GetValueOrDefault(key) ?? (id == tracker.Me ? "Вы" : null) ?? tracker.NameOf(id) ?? data.SeenNames.GetValueOrDefault(key) ?? $"Игрок {key[^3..]}";
    }

    private string ClassName(int classId) => classId == 0 ? "" :
        data.Classes.GetValueOrDefault(classId.ToString(), ClassNames.Of(classId) ?? $"класс {classId}");

    private string SkillName(ulong id) =>
        data.Skills.GetValueOrDefault(SkillNumber.Of(id).ToString(), SkillNumber.DefaultName(id));

    private void RenameSkill(ulong id) => Rename("Название скилла", data.Skills, SkillNumber.Of(id).ToString(), SkillName(id));

    private void LastSkill_Click(object sender, RoutedEventArgs e)
    {
        if (tracker.LastOwnSkill is { } id) RenameSkill(id);
    }

    private void Rename(string title, Dictionary<string, string> names, string key, string current)
    {
        if (RenameWindow.Ask(this, title, current) is not { } name) return;
        if (name.Length == 0) names.Remove(key); else names[key] = name;
        Save();
        Render();
    }

    private static string Time(double seconds)
    {
        var t = TimeSpan.FromSeconds(seconds);
        return (t.TotalHours >= 1 ? (int)t.TotalHours + ":" : "") + t.ToString(@"mm\:ss");
    }

    private static string Span(TimeSpan t) => t.TotalDays >= 1 ? $"{(int)t.TotalDays} д {t.Hours} ч"
        : t.TotalHours >= 1 ? $"{t.Hours} ч {t.Minutes} мин" : $"{Math.Max(1, (int)t.TotalMinutes)} мин";

    private static string Short(double n) => n switch
    {
        >= 999.5e9 => (n / 1e12).ToString("0.##", Ru) + " трлн",
        >= 999.5e6 => (n / 1e9).ToString("0.##", Ru) + " млрд",
        >= 999.5e3 => (n / 1e6).ToString("0.##", Ru) + " млн",
        >= 10_000 => (n / 1e3).ToString("0.#", Ru) + " тыс",
        _ => n.ToString(n is > 0 and < 10 ? "0.#" : "N0", Ru)
    };

    private static string Key(ulong id) => id.ToString("X16");
    private static string Number(long n) => n.ToString("N0", Ru);
    private static string Percent(int part, int whole) => whole == 0 ? "0 %" : ((double)part / whole).ToString("P0", Ru);

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DragMove();

    private void Tab_Click(object sender, RoutedEventArgs e)
    {
        tab = Enum.Parse<Tab>((string)((Button)sender).Tag);
        Render();
        Scroller.ScrollToTop();
    }

    private void TabAction_Click(object sender, RoutedEventArgs e)
    {
        switch (tab)
        {
            case Tab.Fight: tracker.Reset(kind); if (kind == FightKind.Players) tracker.ResetBrawls(); break;
            case Tab.Farm: farm.End(); Collect(); SaveHistory(); break;
            case Tab.Places: byGold = !byGold; break;
            case Tab.Defense: ToggleProbe(); break;
        }
        Render();
    }

    /// <summary>The game sends a name only when a player comes into view, so every name met is worth keeping.</summary>
    private void KeepNames()
    {
        CollectNames();
        if (data.SeenNames.Count == savedNames) return;
        try { data.Save(); savedNames = data.SeenNames.Count; }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { /* tried again in a minute */ }
    }

    private void CollectNames()
    {
        foreach (var (id, name) in tracker.Names()) data.SeenNames[Key(id)] = name;
    }
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Save()
    {
        try { data.Save(); }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            RenameWindow.Tell(this, "Не удалось сохранить user-data.json: " + e.Message);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        timer.Stop();
        nameTimer.Stop();
        CollectNames();
        capture?.Dispose();
        Collect(all: true);
        SaveHistory();
        (data.Left, data.Top, data.Width, data.Height) = (Left, Top, Width, Height);
        try { data.Save(); } catch (Exception x) when (x is System.IO.IOException or UnauthorizedAccessException) { /* closing anyway */ }
        base.OnClosed(e);
        if (restartAfterClose) Updater.Restart(); // after the files are saved, so the new version reads them
    }

    /// <summary>Clicks on the meter must not take the keyboard away from the game.</summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = new WindowInteropHelper(this).Handle;
        const int exStyle = -20, noActivate = 0x08000000;
        SetWindowLong(handle, exStyle, GetWindowLong(handle, exStyle) | noActivate);
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong(IntPtr window, int index, int value);
}
