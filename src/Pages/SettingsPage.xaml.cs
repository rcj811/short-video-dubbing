using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace ShortVideoDubbing.Pages;

public partial class SettingsPage : UserControl
{
    private static readonly string[] Regions =
    {
        "eastasia", "southeastasia", "japaneast", "japanwest", "koreacentral", "eastus", "eastus2", "westus", "westus2", "westus3", "westeurope",
    };

    public SettingsPage()
    {
        InitializeComponent();
        RegionBox.ItemsSource = Regions;
        RegionBox.Text = State.Settings.Region;
        KeyBox.Password = State.Key;
        CpuBox.IsChecked = State.Settings.LocalBackend == "cpu";
        ShowFolder();
    }

    private void ShowFolder()
    {
        var folder = LocalVox.FindFolder();
        FolderBox.Text = folder ?? "";
        LocalResult.Text = folder == null ? "還沒找到 audio.cpp，請按「選資料夾」。"
            : LocalVox.FindModel(folder) == null ? "找到 audio.cpp，但裡面沒有 VoxCPM2 模型，請先用它下載 Q8 版。"
            : "已找到 audio.cpp 和 VoxCPM2 模型。";
    }

    private void OnFolder(object s, RoutedEventArgs e)
    {
        if (MainWindow.Me.Blocked()) return;
        var d = new OpenFolderDialog { Title = "選 audio.cpp 的資料夾" };
        if (d.ShowDialog() != true) return;
        if (!File.Exists(Path.Combine(d.FolderName, "audiocpp_server.exe"))) { LocalResult.Text = "這個資料夾裡沒有 audiocpp_server.exe，請再選一次。"; return; }
        LocalVox.Stop();
        State.Settings.LocalFolder = d.FolderName;
        State.Save();
        ShowFolder();
    }

    private void OnCpu(object s, RoutedEventArgs e)
    {
        State.Settings.LocalBackend = CpuBox.IsChecked == true ? "cpu" : "vulkan";
        State.Save();
    }

    private async void OnLocalTest(object s, RoutedEventArgs e)
    {
        if (MainWindow.Me.Blocked()) return;
        MainWindow.Me.Busy = true;
        LocalTestButton.IsEnabled = false;
        LocalWait.Visibility = Visibility.Visible;
        try
        {
            var voice = State.Settings.LocalVoices[0];
            var file = State.TempFile("try.wav");
            var clock = Stopwatch.StartNew();
            int ms = await State.SpeakAsync(new SpeakJob("你好，本機聲音可以用了。", "一般", 0, new Role { VoiceId = voice.Id }, voice, Random.Shared.Next(1, 1_000_000)),
                file, t => LocalResult.Text = t, CancellationToken.None);
            LocalResult.Text = $"成功！花了 {clock.Elapsed.TotalSeconds:0} 秒，做出 {ms / 1000.0:0.0} 秒的聲音。";
            MainWindow.Me.PlayFile(file);
        }
        catch (SpeechException ex) { LocalResult.Text = ex.Message; }
        finally
        {
            MainWindow.Me.Busy = false;
            LocalTestButton.IsEnabled = true;
            LocalWait.Visibility = Visibility.Hidden;
        }
    }

    private async void OnTest(object s, RoutedEventArgs e)
    {
        var key = KeyBox.Password.Trim();
        // 也接受從 Azure 複製的「East Asia」寫法
        var region = RegionBox.Text.Replace(" ", "").ToLowerInvariant();
        if (key == "") { Result.Text = "請先貼上金鑰。"; return; }
        if (!Regex.IsMatch(region, "^[a-z0-9]{3,30}$")) { Result.Text = "區域格式不對，例如 eastasia。"; return; }

        State.Key = key;
        State.Settings.Region = region;
        State.Save();
        TestButton.IsEnabled = false;
        Wait.Visibility = Visibility.Visible;
        MainWindow.Me.Busy = true;
        Result.Text = "";
        try
        {
            var voices = await AzureSpeech.GetVoicesAsync(region, key, CancellationToken.None);
            if (voices.Count == 0) { Result.Text = "連線成功，但這個區域沒有中文聲音，請換一個區域。"; return; }
            State.Settings.Voices = voices;
            State.Refresh();
            State.Save();
            Result.Text = $"連線成功！共有 {voices.Count} 個中文聲音，其中 {voices.Count(v => v.IsTaiwan)} 個台灣聲音、{voices.Count(v => v.Styles.Count > 0)} 個能演情緒。";
        }
        catch (SpeechException ex) { Result.Text = ex.Message; }
        finally
        {
            MainWindow.Me.Busy = false;
            TestButton.IsEnabled = true;
            Wait.Visibility = Visibility.Hidden;
        }
    }

    private void OnPortal(object s, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("https://portal.azure.com/") { UseShellExecute = true });

    private void OnBack(object s, RoutedEventArgs e) { if (!MainWindow.Me.Blocked()) MainWindow.Me.Home(); }
}
