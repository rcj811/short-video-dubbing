using System.Windows;
using System.Windows.Controls;

namespace ShortVideoDubbing.Pages;

public class MoodRow : Observable
{
    private string _status = "";
    private bool _working, _hasCandidate;
    public string Mood { get; init; } = "";
    public string Icon => Moods.Find(Mood).Icon;
    public string Status { get => _status; set => Set(ref _status, value); }
    public bool Working { get => _working; set => Set(ref _working, value); }
    /// <summary>剛產生、還沒決定要不要用的樣本。</summary>
    public bool HasCandidate { get => _hasCandidate; set => Set(ref _hasCandidate, value); }
}

public partial class VoicePage : UserControl
{
    private static MainWindow W => MainWindow.Me;
    private readonly VoiceInfo _voice;
    private readonly List<MoodRow> _rows;

    public VoicePage(VoiceInfo voice)
    {
        _voice = voice;
        InitializeComponent();
        Heading.Text = voice.Name;
        NameBox.Text = voice.Name;
        DeleteButton.Visibility = voice.Builtin ? Visibility.Collapsed : Visibility.Visible;
        _rows = Moods.Acting.Keys.Select(m => new MoodRow { Mood = m }).ToList();
        foreach (var r in _rows) ShowStatus(r);
        Rows.ItemsSource = _rows;
    }

    private static MoodRow Of(object s) => (MoodRow)((FrameworkElement)s).DataContext;
    private void ShowStatus(MoodRow r) =>
        r.Status = r.HasCandidate ? "滿意就按「採用」，不滿意再按一次「AI 產生」"
            : _voice.Samples.ContainsKey(r.Mood) ? "已有樣本" : "還沒有樣本，會用一般語氣唸";
    private string Candidate(MoodRow r) => State.TempFile($"mood{_rows.IndexOf(r)}.wav");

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
        if (_voice.Samples.GetValueOrDefault("一般") is not { } sample) return;
        State.Player.Stop();
        W.Busy = r.Working = true;
        try
        {
            var (style, line) = Moods.Acting[r.Mood];
            // 這一步只學音色，讓括號裡的描述決定語氣
            var pcm = await LocalVox.SynthesizeAsync($"({style}){line}", State.VoiceFile(sample.File), sample.Text, false,
                Random.Shared.Next(1, 1_000_000), t => r.Status = t, CancellationToken.None);
            AudioTools.SavePcm(pcm, Candidate(r));
            r.HasCandidate = true;
            W.PlayFile(Candidate(r));
        }
        catch (SpeechException ex) { W.Say(ex.Message); }
        finally { W.Busy = r.Working = false; ShowStatus(r); State.Save(); }
    }

    private void OnKeep(object s, RoutedEventArgs e)
    {
        if (W.Blocked()) return;
        var r = Of(s);
        State.Player.Stop();
        var file = Guid.NewGuid().ToString("N") + ".wav";
        File.Copy(Candidate(r), State.VoiceFile(file), true);
        State.SetSample(_voice, r.Mood, new VoiceSample { File = file, Text = Moods.Acting[r.Mood].Line });
        r.HasCandidate = false;
        ShowStatus(r);
        W.Say($"「{r.Mood}」樣本存好了。");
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
        State.Player.Stop();
        if (r.HasCandidate) r.HasCandidate = false;
        else if (_voice.Samples.ContainsKey(r.Mood)) State.SetSample(_voice, r.Mood, null);
        ShowStatus(r);
    }

    private void OnDelete(object s, RoutedEventArgs e)
    {
        if (W.Blocked()) return;
        var used = State.Settings.Roles.Where(r => r.VoiceId == _voice.Id).Select(r => r.Name).ToList();
        if (used.Count > 0) { W.Say($"「{string.Join("、", used)}」還在用這個聲音，請先換掉。"); return; }
        if (MessageBox.Show($"確定刪除「{_voice.Name}」和它的樣本？刪了就找不回來。", "刪除聲音", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        State.Player.Stop();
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
