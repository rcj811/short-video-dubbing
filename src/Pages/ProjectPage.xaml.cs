using System.Windows;
using System.Windows.Controls;

namespace ShortVideoDubbing.Pages;

public partial class ProjectPage : UserControl
{
    public ProjectPage()
    {
        InitializeComponent();
        Items.ItemsSource = State.ProjectNames();
    }

    private void OnCreate(object s, RoutedEventArgs e)
    {
        if (NameBox.Text.Trim() == "") { MainWindow.Me.Say("請輸入影片名稱。"); return; }
        var name = State.SafeName(NameBox.Text);
        if (State.ProjectNames().Contains(name, StringComparer.OrdinalIgnoreCase)) { MainWindow.Me.Say("已經有同名的影片了，請從下面打開。"); return; }
        Open(name);
    }

    private void OnOpen(object s, RoutedEventArgs e) => Open((string)((FrameworkElement)s).DataContext);

    private static void Open(string name)
    {
        State.Save();
        State.OpenProject(name);
        MainWindow.Me.Home();
    }

    private void OnBack(object s, RoutedEventArgs e) => MainWindow.Me.Home();
}
