using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace ShortVideoDubbing.Pages;

public partial class HomePage : UserControl
{
    private static MainWindow W => MainWindow.Me;
    private CancellationTokenSource? _stop;
    private bool _playingAll, _syncing;

    public HomePage()
    {
        InitializeComponent();
        State.Refresh();
        Roles.ItemsSource = State.Settings.Roles;
        Lines.ItemsSource = State.Project.Lines;
        UnifyBox.ItemsSource = State.Settings.Roles;
        UpdateEmpty();
    }

    private static ScriptLine LineOf(object sender) => (ScriptLine)((FrameworkElement)sender).DataContext;

    private void UpdateEmpty()
    {
        bool any = State.Project.Lines.Count > 0;
        Empty.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        AllButton.IsEnabled = PlayAllButton.IsEnabled = ExportButton.IsEnabled = UnifyBox.IsEnabled = any;
        SyncUnify();
    }

    /// <summary>全部台詞同一個角色時顯示他，否則留白。</summary>
    private void SyncUnify()
    {
        var ids = State.Project.Lines.Select(l => l.RoleId).Distinct().ToList();
        _syncing = true;
        UnifyBox.SelectedItem = ids.Count == 1 ? State.Settings.Roles.FirstOrDefault(r => r.Id == ids[0]) : null;
        _syncing = false;
    }

    private void OnUnify(object s, SelectionChangedEventArgs e)
    {
        if (_syncing || UnifyBox.SelectedItem is not Role role) return;
        if (W.Blocked()) { SyncUnify(); return; }
        State.Player.Stop();
        var project = State.Project;
        var before = project.Lines.ToDictionary(l => l, l => l.RoleId);
        foreach (var l in project.Lines) l.RoleId = role.Id;
        Changed();
        W.Say($"全部 {before.Count} 句都改用「{role.Name}」，請按「全部產生」。", "復原", () =>
        {
            if (!ReferenceEquals(project, State.Project) || W.Busy) return;
            foreach (var (l, id) in before) l.RoleId = id;
            Changed();
        });
    }

    private void Changed()
    {
        State.Refresh();
        State.Save();
        UpdateEmpty();
    }

    private void OnScript(object s, RoutedEventArgs e) { if (!W.Blocked()) W.Go(new ScriptPage()); }
    private void OnAddLine(object s, RoutedEventArgs e) { if (!W.Blocked()) W.Go(new LinePage(null)); }
    private void OnEditLine(object s, RoutedEventArgs e) { if (!W.Blocked()) W.Go(new LinePage(LineOf(s))); }
    private void OnAddRole(object s, RoutedEventArgs e) { if (!W.Blocked()) W.Go(new RolePage(null)); }
    private void OnEditRole(object s, RoutedEventArgs e) { if (!W.Blocked()) W.Go(new RolePage((Role)((FrameworkElement)s).DataContext)); }

    private void OnExport(object s, RoutedEventArgs e)
    {
        if (W.Blocked()) return;
        State.Refresh();
        if (!State.Project.Lines.Any(l => l.HasAudio)) W.Say("還沒有聲音可以輸出，請先按「全部產生」。");
        else W.Go(new ExportPage());
    }

    private void OnUp(object s, RoutedEventArgs e) => Move(LineOf(s), -1);
    private void OnDown(object s, RoutedEventArgs e) => Move(LineOf(s), 1);

    private void Move(ScriptLine l, int step)
    {
        if (W.Blocked()) return;
        int from = State.Project.Lines.IndexOf(l), to = from + step;
        if (to < 0 || to >= State.Project.Lines.Count) return;
        State.Project.Lines.Move(from, to);
        Changed();
    }

    private void OnDelete(object s, RoutedEventArgs e)
    {
        if (W.Blocked()) return;
        State.Player.Stop();
        var project = State.Project;
        var l = LineOf(s);
        int at = project.Lines.IndexOf(l);
        project.Lines.RemoveAt(at);
        Changed();
        W.Say($"已刪除第 {at + 1} 句", "復原", () =>
        {
            if (!ReferenceEquals(project, State.Project) || W.Busy) return;
            project.Lines.Insert(Math.Min(at, project.Lines.Count), l);
            Changed();
        });
    }

    private void OnImport(object s, RoutedEventArgs e)
    {
        if (W.Blocked()) return;
        var l = LineOf(s);
        var dialog = new OpenFileDialog { Title = "選擇聲音檔", Filter = "聲音檔|*.mp3;*.wav;*.m4a;*.wma" };
        if (dialog.ShowDialog() != true) return;
        State.Player.Stop();
        try
        {
            l.DurationMs = AudioTools.Import(dialog.FileName, State.AudioFile(l));
            l.Imported = true;
            Changed();
            W.Say($"第 {l.Index} 句已改用你的聲音檔");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or FormatException or System.Runtime.InteropServices.COMException)
        {
            Changed();
            W.Say("這個聲音檔讀不出來，請換一個 MP3 或 WAV。");
        }
    }

    private void OnVoices(object s, RoutedEventArgs e) { if (!W.Blocked()) W.Go(new VoicesPage()); }

    private async void OnAgain(object s, RoutedEventArgs e)
    {
        if (W.Blocked()) return;
        var l = LineOf(s);
        State.Player.Stop();
        l.Imported = false;
        l.Seed = Random.Shared.Next(1, 1_000_000);
        State.Refresh();
        await PlayLine(l);
    }

    private async void OnPlay(object s, RoutedEventArgs e)
    {
        var l = LineOf(s);
        if (l.Playing) { State.Player.Stop(); return; }
        await PlayLine(l);
    }

    private static async Task PlayLine(ScriptLine l)
    {
        if (l.NeedsWork)
        {
            if (W.Blocked()) return;
            W.Busy = true;
            try { await State.GenerateAsync(l, CancellationToken.None); }
            catch (SpeechException ex) { W.Say(ex.Message); return; }
            finally { W.Busy = false; W.UpdateBar(); }
        }
        if (Play(State.AudioFile(l), () => l.Playing = false, l.OffsetDb)) l.Playing = true;
    }

    private static bool Play(string file, Action done, double offsetDb = 0, bool level = true)
    {
        try { State.Player.Play(file, done, offsetDb, level); return true; }
        catch (NAudio.MmException) { W.Say("找不到喇叭或耳機，沒辦法播放。"); return false; }
    }

    private async void OnAll(object s, RoutedEventArgs e)
    {
        if (_stop != null) { _stop.Cancel(); return; }
        if (W.Blocked()) return;
        State.Player.Stop();
        State.Refresh();
        var todo = State.Project.Lines.Where(l => l.NeedsWork).ToList();
        if (todo.Count == 0) { W.Say("每一句都已經做好了。"); return; }

        _stop = new CancellationTokenSource();
        W.Busy = true;
        SetAllButton("停止");
        ProgressPanel.Visibility = Visibility.Visible;
        Progress.Maximum = todo.Count;
        int done = 0;
        try
        {
            foreach (var l in todo)
            {
                Progress.Value = done;
                ProgressText.Text = $"正在產生第 {done + 1} / {todo.Count} 句";
                await State.GenerateAsync(l, _stop.Token);
                done++;
                W.UpdateBar();
            }
            W.Say($"完成 {done} 句，可以按「從頭試聽」。");
        }
        catch (OperationCanceledException) { W.Say($"已停止，完成了 {done} 句。"); }
        catch (SpeechException ex) { W.Say(ex.Message); }
        finally
        {
            _stop.Dispose();
            _stop = null;
            W.Busy = false;
            SetAllButton("全部產生");
            ProgressPanel.Visibility = Visibility.Collapsed;
        }
    }

    private void SetAllButton(string text) => ((TextBlock)((StackPanel)AllButton.Content).Children[1]).Text = text;

    private void OnPlayAll(object s, RoutedEventArgs e)
    {
        if (_playingAll) { State.Player.Stop(); return; }
        if (W.Blocked()) return;
        State.Refresh();
        var lines = State.Project.Lines.Where(l => l.HasAudio).ToList();
        if (lines.Count == 0) { W.Say("還沒有聲音，請先按「全部產生」。"); return; }
        var label = (TextBlock)((StackPanel)PlayAllButton.Content).Children[1];
        State.Player.Stop();
        var temp = State.TempFile("preview.wav");
        AudioTools.Merge(lines, State.Project.GapMs, temp);
        if (!Play(temp, () => { _playingAll = false; label.Text = "從頭試聽"; }, level: false)) return;
        _playingAll = true;
        label.Text = "停止試聽";
        if (lines.Count < State.Project.Lines.Count) W.Say($"有 {State.Project.Lines.Count - lines.Count} 句還沒做，先跳過。");
    }
}
