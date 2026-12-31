using System.Windows;
using System.Windows.Controls;

namespace ShortVideoDubbing.Pages;

public partial class RolePage : UserControl
{
    private readonly Role? _role;
    private readonly Role _draft;

    public RolePage(Role? role)
    {
        _role = role;
        _draft = role?.Copy() ?? State.NewRole("");
        InitializeComponent();
        Heading.Text = role == null ? "新增角色" : "修改角色";
        DeleteButton.Visibility = role == null ? Visibility.Collapsed : Visibility.Visible;
        VoiceBox.ItemsSource = State.AllVoices.ToList();
        AgeBox.ItemsSource = Moods.Ages;
        NameBox.Text = _draft.Name;
        VoiceBox.SelectedItem = State.AllVoices.FirstOrDefault(v => v.Id == _draft.VoiceId);
        AgeBox.SelectedItem = _draft.Age;
        RateBar.Value = _draft.Rate;
        PitchBar.Value = _draft.Pitch;
        ShowSlides();
    }

    private void OnVoice(object s, SelectionChangedEventArgs e)
    {
        bool local = VoiceBox.SelectedItem is VoiceInfo { IsLocal: true };
        // 年紀和音調是 Azure 才有的；本機聲音要換年紀就換聲音
        AzurePanel.Visibility = PitchPanel.Visibility = local ? Visibility.Collapsed : Visibility.Visible;
        VoiceNote.Text = local
            ? "在你的電腦上產生，免費。想要更多聲音或情緒，請到首頁左下角的「聲音庫」。"
            : "用 Azure 產生，要先在「設定」填金鑰。標示「可演情緒」的能真的演出生氣、傷心，多半是大陸腔。";
    }

    private void OnSlide(object s, RoutedPropertyChangedEventArgs<double> e) => ShowSlides();

    private void ShowSlides()
    {
        if (RateText != null && RateBar != null) RateText.Text = $"語速 {(int)RateBar.Value:+0;-0;0}%";
        if (PitchText != null && PitchBar != null) PitchText.Text = $"音調 {(int)PitchBar.Value:+0;-0;0}%";
    }

    private bool Read()
    {
        if (VoiceBox.SelectedItem is not VoiceInfo voice) { MainWindow.Me.Say("請選一個聲音。"); return false; }
        _draft.Name = NameBox.Text.Trim();
        _draft.VoiceId = voice.Id;
        _draft.Age = AgeBox.SelectedItem as string ?? "一般";
        _draft.Rate = (int)RateBar.Value;
        _draft.Pitch = (int)PitchBar.Value;
        return true;
    }

    private async void OnTry(object s, RoutedEventArgs e)
    {
        if (!Read()) return;
        if (SampleBox.Text.Trim() == "") { MainWindow.Me.Say("請輸入試聽用的句子。"); return; }
        SaveButton.IsEnabled = TryButton.IsEnabled = DeleteButton.IsEnabled = false;
        Wait.Visibility = Visibility.Visible;
        MainWindow.Me.Busy = true;
        try
        {
            var file = State.TempFile("try.wav");
            await State.SpeakAsync(new SpeakJob(SampleBox.Text.Trim(), "一般", 0, _draft, State.VoiceOf(_draft), Random.Shared.Next(1, 1_000_000)), file, null, CancellationToken.None);
            State.Player.Play(file);
        }
        catch (SpeechException ex) { MainWindow.Me.Say(ex.Message); }
        catch (NAudio.MmException) { MainWindow.Me.Say("找不到喇叭或耳機，沒辦法播放。"); }
        finally
        {
            MainWindow.Me.Busy = false;
            MainWindow.Me.UpdateBar();
            SaveButton.IsEnabled = TryButton.IsEnabled = DeleteButton.IsEnabled = true;
            Wait.Visibility = Visibility.Hidden;
        }
    }

    private void OnSave(object s, RoutedEventArgs e)
    {
        if (!Read()) return;
        if (_draft.Name == "") { MainWindow.Me.Say("請輸入角色名字。"); return; }
        if (State.Settings.Roles.Any(r => r != _role && r.Name == _draft.Name)) { MainWindow.Me.Say("已經有同名的角色了。"); return; }
        if (_role == null) State.Settings.Roles.Add(_draft);
        else
        {
            _role.Name = _draft.Name;
            _role.VoiceId = _draft.VoiceId;
            _role.Age = _draft.Age;
            _role.Rate = _draft.Rate;
            _role.Pitch = _draft.Pitch;
        }
        State.Refresh();
        State.Save();
        MainWindow.Me.Home();
    }

    private void OnDelete(object s, RoutedEventArgs e)
    {
        int used = State.Project.Lines.Count(l => l.RoleId == _role!.Id);
        if (used > 0) { MainWindow.Me.Say($"這支影片有 {used} 句是這個角色，請先換成別的角色。"); return; }
        if (MessageBox.Show($"確定刪除「{_role!.Name}」？其他影片如果有用到這個角色，要重新選。", "刪除角色",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        State.Settings.Roles.Remove(_role);
        State.Save();
        MainWindow.Me.Home();
    }

    private void OnBack(object s, RoutedEventArgs e) { if (!MainWindow.Me.Blocked()) MainWindow.Me.Home(); }
}
