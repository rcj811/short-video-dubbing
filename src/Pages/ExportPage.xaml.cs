using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace ShortVideoDubbing.Pages;

public partial class ExportPage : UserControl
{
    public ExportPage()
    {
        InitializeComponent();
        var lines = State.Project.Lines;
        int ready = lines.Count(l => l.HasAudio), stale = lines.Count(l => l.HasAudio && l.NeedsWork), missing = lines.Count - ready;
        Note.Text = $"會輸出 {ready} 句。" + (missing > 0 ? $"有 {missing} 句還沒產生聲音，會跳過。" : "")
                    + (stale > 0 ? $"有 {stale} 句台詞改過但聲音還是舊的，建議先按「全部產生」。" : "");
        GapBar.Value = State.Project.GapMs;
        FolderBox.Text = Directory.Exists(State.Settings.ExportFolder) ? State.Settings.ExportFolder
            : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        ShowGap();
    }

    private void OnGap(object s, RoutedPropertyChangedEventArgs<double> e) => ShowGap();
    private void ShowGap()
    {
        if (GapText != null && GapBar != null) GapText.Text = $"每句中間停 {GapBar.Value / 1000:0.00} 秒";
    }

    private void OnFolder(object s, RoutedEventArgs e)
    {
        var d = new OpenFolderDialog { Title = "選擇要存的資料夾", InitialDirectory = FolderBox.Text };
        if (d.ShowDialog() == true) FolderBox.Text = d.FolderName;
    }

    private async void OnRun(object s, RoutedEventArgs e)
    {
        var o = new ExportOptions(FolderBox.Text, (int)GapBar.Value, Each.IsChecked == true, Merged.IsChecked == true,
            Subtitle.IsChecked == true, RoleName.IsChecked == true);
        if (!o.Each && !o.Merged && !o.Subtitle) { MainWindow.Me.Say("請至少勾一種檔案。"); return; }
        State.Project.GapMs = o.GapMs;
        State.Settings.ExportFolder = o.Folder;
        State.Save();
        RunButton.IsEnabled = false;
        Wait.Visibility = Visibility.Visible;
        MainWindow.Me.Busy = true;
        try
        {
            var project = State.Project;
            var dir = await Task.Run(() => Exporter.Run(project, o));
            MainWindow.Me.Say("輸出完成", "打開資料夾", () => Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MainWindow.Me.Say("這個資料夾不能寫入，請換一個。");
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            MainWindow.Me.Say("這台 Windows 缺少 MP3 功能，請先安裝「媒體功能套件」。");
        }
        finally
        {
            MainWindow.Me.Busy = false;
            RunButton.IsEnabled = true;
            Wait.Visibility = Visibility.Hidden;
        }
    }

    private void OnBack(object s, RoutedEventArgs e) { if (!MainWindow.Me.Blocked()) MainWindow.Me.Home(); }
}
