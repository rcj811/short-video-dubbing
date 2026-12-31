using System.Windows;
using System.Windows.Controls;

namespace ShortVideoDubbing.Pages;

public partial class VoicesPage : UserControl
{
    public VoicesPage()
    {
        InitializeComponent();
        Items.ItemsSource = State.Settings.LocalVoices;
    }

    private static VoiceInfo Of(object s) => (VoiceInfo)((FrameworkElement)s).DataContext;
    private void OnOpen(object s, RoutedEventArgs e) => MainWindow.Me.Go(new VoicePage(Of(s)));
    private void OnImport(object s, RoutedEventArgs e) => MainWindow.Me.Go(new SamplePage(null, "一般"));
    private void OnPlay(object s, RoutedEventArgs e)
    {
        if (Of(s).Samples.GetValueOrDefault("一般") is { } sample) MainWindow.Me.PlayFile(State.VoiceFile(sample.File));
    }
    private void OnBack(object s, RoutedEventArgs e) => MainWindow.Me.Home();
}
