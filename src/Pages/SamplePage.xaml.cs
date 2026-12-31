using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace ShortVideoDubbing.Pages;

/// <summary>匯入錄音：voice 是 null 時建立新聲音，否則存成它的某種情緒。</summary>
public partial class SamplePage : UserControl
{
    private static MainWindow W => MainWindow.Me;
    private readonly VoiceInfo? _voice;
    private readonly string _mood;

    public SamplePage(VoiceInfo? voice, string mood)
    {
        _voice = voice;
        _mood = mood;
        InitializeComponent();
        Heading.Text = voice == null ? "匯入新聲音" : $"{voice.Name}・{mood}錄音";
        NewPanel.Visibility = voice == null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnFile(object s, RoutedEventArgs e)
    {
        var d = new OpenFileDialog { Title = "選擇錄音", Filter = "聲音檔|*.wav;*.mp3;*.m4a;*.wma" };
        if (d.ShowDialog() == true) FileBox.Text = d.FileName;
    }

    private void OnSave(object s, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        var text = TextBox1.Text.Trim();
        if (_voice == null && name == "") { W.Say("請輸入聲音名稱。"); return; }
        if (FileBox.Text == "") { W.Say("請選錄音檔。"); return; }
        if (text == "") { W.Say("請輸入錄音裡講的話。"); return; }
        if (Consent.IsChecked != true) { W.Say("請先確認聲音本人已經同意。"); return; }

        var file = Guid.NewGuid().ToString("N") + ".wav";
        int ms;
        try { ms = AudioTools.Import(FileBox.Text, State.VoiceFile(file)); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or FormatException or System.Runtime.InteropServices.COMException)
        {
            W.Say("這個錄音讀不出來，請換成 MP3 或 WAV。");
            return;
        }
        if (ms is < 3000 or > 18000)
        {
            File.Delete(State.VoiceFile(file));
            W.Say($"錄音長度是 {ms / 1000.0:0.0} 秒，請用 3～18 秒的。");
            return;
        }

        var voice = _voice;
        if (voice == null)
        {
            voice = new VoiceInfo { Id = "local:" + Guid.NewGuid().ToString("N"), Name = name, Gender = Male.IsChecked == true ? "Male" : "Female" };
            State.Settings.LocalVoices.Add(voice);
        }
        State.SetSample(voice, _mood, new VoiceSample { File = file, Text = text });
        W.Go(new VoicePage(voice));
    }

    private void OnBack(object s, RoutedEventArgs e) => W.Go(_voice == null ? new VoicesPage() : new VoicePage(_voice));
}
