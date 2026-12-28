using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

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
