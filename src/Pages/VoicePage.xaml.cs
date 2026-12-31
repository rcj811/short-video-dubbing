using System.Windows;
using System.Windows.Controls;

namespace ShortVideoDubbing.Pages;

public class MoodRow : Observable
{
    private string _status = "";
    private bool _working, _hasCandidate, _adopted;
    public string Mood { get; init; } = "";
    public string Icon => Moods.Find(Mood).Icon;
    public string Status { get => _status; set => Set(ref _status, value); }
    public bool Working { get => _working; set => Set(ref _working, value); }
    /// <summary>剛產生、還沒決定要不要用的樣本。</summary>
    public bool HasCandidate { get => _hasCandidate; set { if (Set(ref _hasCandidate, value)) RaiseState(); } }
    /// <summary>已採用：鎖住，要重做得先刪除。</summary>
    public bool Adopted { get => _adopted; set { if (Set(ref _adopted, value)) RaiseState(); } }
    public bool CanMake => !Adopted;
    public bool HasSound => Adopted || HasCandidate;
    public string MakeText => HasCandidate ? "重做" : "AI 產生";
    private void RaiseState() { Raise(nameof(CanMake)); Raise(nameof(HasSound)); Raise(nameof(MakeText)); }
}

public partial class VoicePage : UserControl
{
    private static MainWindow W => MainWindow.Me;
    private readonly VoiceInfo _voice;
    private readonly List<MoodRow> _rows;
    private CancellationTokenSource? _all;

    public VoicePage(VoiceInfo voice)
    {
        _voice = voice;
        InitializeComponent();
        Heading.Text = voice.Name;
        NameBox.Text = voice.Name;
        DeleteButton.Visibility = voice.Builtin ? Visibility.Collapsed : Visibility.Visible;
        _rows = Moods.Acting.Keys.Select(m => new MoodRow { Mood = m }).ToList();
        foreach (var r in _rows)
        {
            // 上次產生、還沒決定的樣本留著，回來可以繼續聽
            r.HasCandidate = !voice.Samples.ContainsKey(r.Mood) && File.Exists(Candidate(r));
            ShowStatus(r);
        }
        Rows.ItemsSource = _rows;
    }

    private static MoodRow Of(object s) => (MoodRow)((FrameworkElement)s).DataContext;
    private void ShowStatus(MoodRow r)
    {
        r.Adopted = _voice.Samples.ContainsKey(r.Mood);
        r.Status = r.Adopted ? "台詞會用這個語氣唸"
            : r.HasCandidate ? "先試聽，滿意按「採用」" : "還沒有樣本，會用一般語氣唸";
        CountText.Text = $"已採用 {_rows.Count(x => _voice.Samples.ContainsKey(x.Mood))}／{_rows.Count}";
    }
    private string Candidate(MoodRow r) => State.TempFile($"mood-{_voice.Id.Replace(':', '-')}-{_rows.IndexOf(r)}.wav");
    private void DropCandidate(MoodRow r) { File.Delete(Candidate(r)); r.HasCandidate = false; }

    private void OnPlayBase(object s, RoutedEventArgs e)
    {
        if (_voice.Samples.GetValueOrDefault("一般") is { } sample) W.PlayFile(State.VoiceFile(sample.File));
    }

    private void OnPlay(object s, RoutedEventArgs e)
    {
        var r = Of(s);
        if (r.HasCandidate) W.PlayFile(Candidate(r));
        else if (_voice.Samples.GetValueOrDefault(r.Mood) is { } sample) W.PlayFile(State.VoiceFile(sample.File));
        else W.Say("還沒有樣本，請先按「AI 產生」。");
    }

    private async void OnMake(object s, RoutedEventArgs e)
    {
        if (W.Blocked()) return;
        var r = Of(s);
        State.Player.Stop();
        W.Busy = true;
        try { if (await MakeAsync(r, CancellationToken.None)) W.PlayFile(Candidate(r)); }
        catch (SpeechException ex) { W.Say(ex.Message); }
        finally { W.Busy = false; }
    }

    /// <summary>把還沒採用的情緒全部做一遍；進行中再按一次就停止。</summary>
    private async void OnMakeAll(object s, RoutedEventArgs e)
    {
        if (_all != null) { _all.Cancel(); AllButton.IsEnabled = false; return; }
        if (W.Blocked()) return;
        var todo = _rows.Where(r => !r.Adopted).ToList();
        if (todo.Count == 0) { W.Say("全部都採用了。想重做哪一個，先按它的垃圾桶刪除。"); return; }
        using var cts = _all = new CancellationTokenSource();
        W.Busy = true;
        AllIcon.Kind = MaterialDesignThemes.Wpf.PackIconKind.Stop;
        int done = 0;
        try
        {
            for (int i = 0; i < todo.Count; i++)
            {
                AllText.Text = $"停止（{i + 1}／{todo.Count}）";
                if (await MakeAsync(todo[i], cts.Token)) done++;
            }
            W.Say($"做好 {done} 個，請逐個試聽，喜歡的按「採用」。");
        }
        catch (OperationCanceledException) { W.Say("已停止，做好的都還在。"); }
        catch (SpeechException ex) { W.Say(ex.Message); }
        finally
        {
            _all = null;
            W.Busy = false;
            AllButton.IsEnabled = true;
            AllIcon.Kind = MaterialDesignThemes.Wpf.PackIconKind.AutoFix;
            AllText.Text = "一鍵產生";
        }
    }

    /// <summary>產生一個待採用的樣本。已採用的不動，回傳 false。</summary>
    private async Task<bool> MakeAsync(MoodRow r, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (_voice.Samples.ContainsKey(r.Mood) || _voice.Samples.GetValueOrDefault("一般") is not { } sample) return false;
        r.Working = true;
        try
        {
            var (style, line) = Moods.Acting[r.Mood];
            // 這一步只學音色，讓括號裡的描述決定語氣
            var pcm = await LocalVox.SynthesizeAsync($"({style}){line}", State.VoiceFile(sample.File), sample.Text, false,
                Random.Shared.Next(1, 1_000_000), t => r.Status = t, ct);
            if (_voice.Samples.ContainsKey(r.Mood)) return false;
            AudioTools.SavePcm(pcm, Candidate(r));
            r.HasCandidate = true;
            return true;
        }
        finally { r.Working = false; ShowStatus(r); State.Save(); }
    }

    private void OnKeep(object s, RoutedEventArgs e)
    {
        var r = Of(s);
        // 一鍵產生時可以邊聽邊採用，只有正在重做的那個要等
        if (r.Working) { W.Say("這個正在重做，請等它完成。"); return; }
        State.Player.Stop();
        var file = Guid.NewGuid().ToString("N") + ".wav";
        File.Copy(Candidate(r), State.VoiceFile(file), true);
        State.SetSample(_voice, r.Mood, new VoiceSample { File = file, Text = Moods.Acting[r.Mood].Line });
        DropCandidate(r);
        ShowStatus(r);
        W.Say($"「{r.Mood}」已採用。");
    }

    private void OnRecord(object s, RoutedEventArgs e)
    {
        if (W.Blocked()) return;
        SaveName();
        W.Go(new SamplePage(_voice, Of(s).Mood));
    }

    private void OnClear(object s, RoutedEventArgs e)
    {
        if (W.Blocked()) return;
        var r = Of(s);
        if (r.Adopted && MessageBox.Show($"確定刪除已採用的「{r.Mood}」樣本？刪了就找不回來，要重新產生。", "刪除樣本", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        State.Player.Stop();
        if (r.Adopted) State.SetSample(_voice, r.Mood, null);
        DropCandidate(r);
        ShowStatus(r);
    }

    private void OnDelete(object s, RoutedEventArgs e)
    {
        if (W.Blocked()) return;
        var used = State.Settings.Roles.Where(r => r.VoiceId == _voice.Id).Select(r => r.Name).ToList();
        if (used.Count > 0) { W.Say($"「{string.Join("、", used)}」還在用這個聲音，請先換掉。"); return; }
        if (MessageBox.Show($"確定刪除「{_voice.Name}」和它的樣本？刪了就找不回來。", "刪除聲音", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        State.Player.Stop();
        foreach (var r in _rows) DropCandidate(r);
        foreach (var m in _voice.Samples.Keys.ToList()) State.SetSample(_voice, m, null);
        State.Settings.LocalVoices.Remove(_voice);
        State.Save();
        W.Go(new VoicesPage());
    }

    private void SaveName()
    {
        if (NameBox.Text.Trim() != "") _voice.Name = NameBox.Text.Trim();
        State.Refresh();
        State.Save();
    }

    private void OnBack(object s, RoutedEventArgs e)
    {
        if (W.Blocked()) return;
        SaveName();
        W.Go(new VoicesPage());
    }
}
