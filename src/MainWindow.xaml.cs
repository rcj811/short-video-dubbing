using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MaterialDesignThemes.Wpf;
using ShortVideoDubbing.Pages;

namespace ShortVideoDubbing;

public partial class MainWindow : Window
{
    public static MainWindow Me { get; private set; } = null!;
    /// <summary>「全部產生」進行中，暫時不能切換影片。</summary>
    public bool Busy { get; set; }

    public MainWindow()
    {
        InitializeComponent();
        Me = this;
        VersionText.Text = "v" + State.Version;
        Title = $"短影片配音 v{State.Version}";
        Snack.MessageQueue = new SnackbarMessageQueue(TimeSpan.FromSeconds(4));
        Home();
        Closing += (_, _) => { State.Player.Stop(); LocalVox.Stop(); State.Save(); };
    }

    public void Home() => Go(new HomePage());

    public void Go(UserControl page)
    {
        State.Player.Stop();
        Host.Content = page;
        UpdateBar();
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        Host.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        HostMove.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(18, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
    }

    public void UpdateBar()
    {
        ProjectText.Text = State.Project.Title;
        UsagePanel.Visibility = State.Settings.KeyProtected == "" ? Visibility.Collapsed : Visibility.Visible;
        var used = State.Usage;
        UsageText.Text = $"本月約用 {used:N0} / {State.FreeChars / 10000} 萬字元";
        UsageBar.Value = Math.Min(100, used * 100.0 / State.FreeChars);
    }

    public void PlayFile(string file)
    {
        if (!File.Exists(file)) { Say("聲音檔不見了，請重新產生或匯入。"); return; }
        try { State.Player.Play(file); }
        catch (NAudio.MmException) { Say("找不到喇叭或耳機，沒辦法播放。"); }
    }

    public void Say(string text) => Snack.MessageQueue!.Enqueue(text);
    public void Say(string text, string action, Action run) => Snack.MessageQueue!.Enqueue(text, action, run);

    private void OnProject(object sender, RoutedEventArgs e) { if (!Blocked()) Go(new ProjectPage()); }
    private void OnSettings(object sender, RoutedEventArgs e) { if (!Blocked()) Go(new SettingsPage()); }

    public bool Blocked()
    {
        if (Busy) Say("正在產生聲音，請等完成或先按「停止」。");
        return Busy;
    }
}
