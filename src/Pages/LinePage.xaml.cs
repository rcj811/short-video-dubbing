using System.Windows;
using System.Windows.Controls;

namespace ShortVideoDubbing.Pages;

public partial class LinePage : UserControl
{
    private readonly ScriptLine? _line;
    private string _triedStamp = "";
    private int _triedMs, _triedVolume;
    private int _seed;

    public LinePage(ScriptLine? line)
    {
        _line = line;
        _seed = line?.Seed ?? Random.Shared.Next(1, 1_000_000);
        InitializeComponent();
        Heading.Text = line == null ? "新增一句" : $"修改第 {line.Index} 句";
        RoleBox.ItemsSource = State.Settings.Roles;
        MoodBox.ItemsSource = Moods.All;
        RoleBox.SelectedItem = (line == null ? null : State.RoleOf(line)) ?? State.Settings.Roles.FirstOrDefault();
        MoodBox.SelectedItem = Moods.Find(line?.Mood ?? "一般");
        TextBox1.Text = line?.Text ?? "";
        RateBar.Value = line?.Rate ?? 0;
        PitchBar.Value = line?.Pitch ?? 0;
        VolumeBar.Value = line?.Volume ?? 0;
        ShowSlides();
        Loaded += (_, _) => TextBox1.Focus();
    }

    private Role? Role => RoleBox.SelectedItem as Role;
    private string MoodName => (MoodBox.SelectedItem as Mood)?.Name ?? "一般";

    private void OnRole(object s, SelectionChangedEventArgs e) => ShowMood();
    private void OnMood(object s, SelectionChangedEventArgs e) => ShowMood();
    private void OnSlide(object s, RoutedPropertyChangedEventArgs<double> e) => ShowSlides();
    private void OnReset(object s, RoutedEventArgs e) => RateBar.Value = PitchBar.Value = VolumeBar.Value = 0;
    private int Volume => (int)VolumeBar.Value;

    private void ShowSlides()
    {
        // 畫面還在建立時也會進來，等控制項都好了再顯示
        if (VolumeText == null || VolumeBar == null || PitchBar == null) return;
        PitchText.Text = $"音調高低 {(int)PitchBar.Value:+0;-0;0}%";
        VolumeText.Text = "輕重　" + Volume switch { <= -9 => "很輕", <= -6 => "輕", < 0 => "稍輕", 0 => "正常", <= 3 => "稍重", _ => "重" };
        RateText.Text = $"這一句的語速 {(int)RateBar.Value:+0;-0;0}%";
    }

    private void ShowMood()
    {
        if (MoodNote == null) return;
        var mood = Moods.Find(MoodName);
        MoodNote.Text = Role == null || mood.Name == "一般" ? ""
            : State.VoiceOf(Role).IsLocal ? State.VoiceOf(Role).Samples.ContainsKey(mood.Name) ? $"會照「{mood.Name}」樣本的語氣演。"
                : $"這個聲音還沒有「{mood.Name}」樣本，會用一般語氣。請到首頁左下角的「聲音庫」做一個。"
            : mood.Styles.Any(State.VoiceOf(Role).Styles.Contains) ? "這個聲音會真的演出這種情緒。"
            : "這個聲音沒有這種情緒，會用語速和音調來模擬，效果有限。";
    }

    private bool Check()
    {
        if (Role == null) MainWindow.Me.Say("請先選角色。");
        else if (TextBox1.Text.Trim() == "") MainWindow.Me.Say("請輸入台詞。");
        else return true;
        return false;
    }

    private SpeakJob Draft() => new(TextBox1.Text.Trim(), MoodName, (int)RateBar.Value, Role!, State.VoiceOf(Role!), _seed, (int)PitchBar.Value);

    private async void OnTry(object s, RoutedEventArgs e)
    {
        if (!Check()) return;
        // 本機聲音再按一次試聽，就換一種唸法；只改輕重就聽同一段
        if (_triedStamp != "" && _triedVolume == Volume && Draft().Stamp == _triedStamp && Draft().Voice.IsLocal) _seed = Random.Shared.Next(1, 1_000_000);
        var job = Draft();
        var file = State.TempFile("try.wav");
        SaveButton.IsEnabled = TryButton.IsEnabled = false;
        Wait.Visibility = Visibility.Visible;
        MainWindow.Me.Busy = true;
        try
        {
            if (job.Stamp != _triedStamp)
            {
                _triedMs = await State.SpeakAsync(job, file, null, CancellationToken.None);
                _triedStamp = job.Stamp;
            }
            _triedVolume = Volume;
            State.Player.Play(file, null, Loudness.OffsetOf(job.Mood) + Volume);
        }
        catch (SpeechException ex) { MainWindow.Me.Say(ex.Message); }
        catch (NAudio.MmException) { MainWindow.Me.Say("找不到喇叭或耳機，沒辦法播放。"); }
        finally
        {
            MainWindow.Me.Busy = false;
            MainWindow.Me.UpdateBar();
            SaveButton.IsEnabled = TryButton.IsEnabled = true;
            Wait.Visibility = Visibility.Hidden;
        }
    }

    private void OnSave(object s, RoutedEventArgs e)
    {
        if (!Check()) return;
        var l = _line ?? new ScriptLine();
        l.RoleId = Role!.Id;
        l.Text = TextBox1.Text.Trim();
        l.Mood = MoodName;
        l.Rate = (int)RateBar.Value;
        l.Pitch = (int)PitchBar.Value;
        l.Volume = Volume;
        l.Seed = _seed;
        if (_line == null) State.Project.Lines.Add(l);
        // 試聽過的就直接用，不用再花一次額度
        if (_triedStamp != "" && _triedStamp == State.JobOf(l).Stamp)
        {
            State.Player.Stop();
            File.Copy(State.TempFile("try.wav"), State.AudioFile(l), true);
            l.Stamp = _triedStamp;
            l.DurationMs = _triedMs;
            l.Imported = false;
        }
        State.Refresh();
        State.Save();
        MainWindow.Me.Home();
    }

    private void OnBack(object s, RoutedEventArgs e) { if (!MainWindow.Me.Blocked()) MainWindow.Me.Home(); }
}
