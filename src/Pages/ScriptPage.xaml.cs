using System.Windows;
using System.Windows.Controls;

namespace ShortVideoDubbing.Pages;

public partial class ScriptPage : UserControl
{
    public ScriptPage()
    {
        InitializeComponent();
        Replace.Visibility = State.Project.Lines.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        OnChanged(this, null);
        Loaded += (_, _) => Script.Focus();
    }

    private void OnChanged(object s, TextChangedEventArgs? e)
    {
        var lines = ScriptParser.Parse(Script.Text);
        SaveButton.IsEnabled = lines.Count > 0;
        Found.Text = lines.Count == 0 ? "" : $"找到 {lines.Count} 句，角色：{string.Join("、", lines.Select(l => l.RoleName).Distinct())}";
    }

    private void OnSample(object s, RoutedEventArgs e) => Script.Text =
        "旁白：打工人最恐怖的事，就是下班前五分鐘。\n老闆（生氣）：這份報告誰做的！\n杏鮑菇（委屈）：是你叫我這樣改的……\n阿伯（老人）：少年欸，看開一點啦。";

    private void OnSave(object s, RoutedEventArgs e)
    {
        if (Replace.IsChecked == true) State.Project.Lines.Clear();
        int created = State.AddScript(ScriptParser.Parse(Script.Text));
        State.Refresh();
        State.Save();
        MainWindow.Me.Home();
        if (created > 0) MainWindow.Me.Say($"自動建立了 {created} 個新角色，點左邊的角色可以換聲音。");
    }

    private void OnBack(object s, RoutedEventArgs e) => MainWindow.Me.Home();
}
