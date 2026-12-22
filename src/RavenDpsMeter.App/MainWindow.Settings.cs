using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using RavenDpsMeter.Core.Updates;

namespace RavenDpsMeter.App;

/// <summary>The settings tab and the updates.</summary>
public partial class MainWindow
{
    private static readonly int[] IdleChoices = [10, 15, 20, 30, 60];

    private ReleaseInfo? newRelease;
    private string updateState = "";
    private bool updating;

    private string RateName => data.PerMinute ? "DPM" : "DPS";
    private double Rate(double perSecond) => data.PerMinute ? perSecond * 60 : perSecond;

    private void RenderSettings()
    {
        Clock.Text = "Настройки";
        Total.Text = " · версия " + Updater.CurrentText;
        RenderLook();

        Rows.Children.Add(Section("Урон", "", Accent));
        Rows.Children.Add(Card(Stack(
            Text("Показывать урон", 12.5, strong: true),
            Spaced(Chips(
                ("в секунду (DPS)", !data.PerMinute, () => data.PerMinute = false),
                ("в минуту (DPM)", data.PerMinute, () => data.PerMinute = true)), 6),
            Note("Меняет числа во всех вкладках и в журнале")), clickable: false));

        Rows.Children.Add(Card(Stack(
            Text("Бой заканчивается после", 12.5, strong: true),
            Spaced(Chips(IdleChoices.Select(n => ($"{n} с", data.IdleSeconds == n, (Action)(() =>
            {
                data.IdleSeconds = n;
                tracker.IdleLimit = TimeSpan.FromSeconds(n);
            }))).ToArray()), 6),
            Note("Столько секунд без урона – и начинается новый бой")), clickable: false));

        if (capture is not null) RenderRecording();

        Rows.Children.Add(Section("Обновления", "", Accent));
        var update = Stack(Text($"У вас версия {Updater.CurrentText}", 12.5, strong: true));
        if (updateState.Length > 0) update.Children.Add(Spaced(Text(updateState, 12, dim: newRelease is null), 4));
        if (newRelease is { } release)
        {
            if (release.Notes.Length > 0)
            {
                var notes = Text(release.Notes.Length > 700 ? release.Notes[..700] + "…" : release.Notes, 11.5, dim: true);
                notes.TextWrapping = TextWrapping.Wrap;
                update.Children.Add(Spaced(notes, 6));
            }
            if (!updating) update.Children.Add(Spaced(Chips(($"Обновить до {release.Version.ToString(3)}", true, () => _ = InstallUpdate())), 8));
        }
        else if (!updating) update.Children.Add(Spaced(Chips(("Проверить обновления", false, () => _ = CheckUpdates(quiet: false))), 8));
        update.Children.Add(Chips(
            ("Проверять при запуске", data.CheckUpdates, () => data.CheckUpdates = true),
            ("Не проверять", !data.CheckUpdates, () => data.CheckUpdates = false)));
        update.Children.Add(TextButton("Страница релизов на GitHub", Updater.Page, () => Updater.Open(Updater.Page)));
        update.Children.Add(Note("Журнал, имена и настройки при обновлении остаются"));
        Rows.Children.Add(updateCard = Card(update, clickable: false));
    }

    private string? lastRecording;

    /// <summary>A recording of a place where the meter shows no damage is what it takes to teach the meter that place.</summary>
    private void RenderRecording()
    {
        Rows.Children.Add(Section("Запись для разбора", "", Accent));
        var card = Stack(Text("Записать бой в файл", 12.5, strong: true));
        var note = Note("Если где-то метр не показывает урон, включите запись, побейте там монстра минуту-две и остановите. " +
                        "Файл можно отправить разработчику. В нём сетевые пакеты игры за это время: удары, имена и чат рядом с вами");
        card.Children.Add(Spaced(note, 4));
        if (capture!.RecordingPath is { } path)
        {
            card.Children.Add(Spaced(Text($"Идёт запись: {capture.RecordedBytes / 1024:N0} КБ", 12), 6));
            card.Children.Add(Spaced(Chips(("Остановить запись", true, () => { lastRecording = capture.StopRecording(); })), 6));
        }
        else
        {
            if (capture.RecordingProblem is { } problem) card.Children.Add(Spaced(Text("Запись остановлена: " + problem, 12), 6));
            card.Children.Add(Spaced(Chips(("Начать запись", false, StartRecording)), 6));
        }
        if (lastRecording is { } done && File.Exists(done))
            card.Children.Add(TextButton("Показать файл " + Path.GetFileName(done), done,
                () => Process.Start("explorer.exe", $"/select,\"{done}\"")));
        Rows.Children.Add(Card(card, clickable: false));
    }

    private void StartRecording()
    {
        string name = $"raven-{DateTime.Now:yyyy-MM-dd-HH-mm-ss}.bin";
        foreach (string folder in new[] { Path.Combine(AppContext.BaseDirectory, "Записи"), Path.Combine(Path.GetTempPath(), "RavenDpsMeter") })
        {
            try
            {
                Directory.CreateDirectory(folder);
                capture!.StartRecording(Path.Combine(folder, name));
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* the next folder */ }
        }
        RenameWindow.Tell(this, "Не удалось создать файл записи ни рядом с метром, ни во временной папке");
    }

    /// <summary>On start the check is quiet: only a new version is worth a word.</summary>
    private async Task CheckUpdates(bool quiet)
    {
        if (updating) return;
        updating = true;
        updateState = "Проверяю…";
        Refresh();
        try
        {
            var latest = await Updater.Latest();
            newRelease = latest is not null && latest.IsNewerThan(Updater.Current) && latest.Program is not null ? latest : null;
            updateState = newRelease is { } r ? $"Вышла версия {r.Version.ToString(3)}" : "У вас последняя версия";
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            updateState = quiet ? "" : "Не удалось проверить: " + e.Message;
        }
        finally { updating = false; }
        ShowUpdate();
        Refresh();
    }

    private async Task InstallUpdate()
    {
        if (newRelease is not { } release || updating) return;
        updating = true;
        updateState = $"Скачиваю версию {release.Version.ToString(3)}…";
        Refresh();
        try
        {
            await Updater.Install(release);
            updateState = "Готово, перезапускаю";
            Refresh();
            restartAfterClose = true;
            Close();
        }
        catch (Exception e) when (e is UpdateException or HttpRequestException or TaskCanceledException or System.IO.IOException or UnauthorizedAccessException)
        {
            updateState = "Не удалось обновить: " + e.Message;
            updating = false;
            Refresh();
        }
    }

    private bool restartAfterClose;

    private void Refresh()
    {
        if (tab == Tab.Settings) Render();
    }

    private void ShowUpdate()
    {
        UpdateButton.Visibility = newRelease is null ? Visibility.Collapsed : Visibility.Visible;
        if (newRelease is { } r) UpdateButton.Content = $"Новая версия {r.Version.ToString(3)}";
    }

    private void UpdateButton_Click(object sender, RoutedEventArgs e)
    {
        if (tab != Tab.Settings) beforeSettings = tab;
        tab = Tab.Settings;
        Render();
        // the update card is at the bottom, under the look
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => updateCard?.BringIntoView());
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        if (tab != Tab.Settings) beforeSettings = tab;
        tab = tab == Tab.Settings ? beforeSettings : Tab.Settings;
        Render();
        Scroller.ScrollToTop();
    }
}
