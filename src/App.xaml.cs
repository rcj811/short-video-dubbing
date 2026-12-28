using System.Windows;

namespace ShortVideoDubbing;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, a) =>
        {
            a.Handled = true;
            Report(a.Exception);
        };
        try
        {
            State.Load();
            new MainWindow().Show();
        }
        catch (Exception ex)
        {
            Report(ex);
            Shutdown(1);
        }
    }

    private static void Report(Exception ex)
    {
        var dir = State.DataDir == "" ? Path.GetTempPath() : State.DataDir;
        var log = Path.Combine(dir, "error.log");
        try { File.AppendAllText(log, $"[{DateTime.Now}] v{State.Version}\r\n{ex}\r\n\r\n"); }
        catch (IOException) { log = "（記錄檔無法寫入）"; }
        MessageBox.Show($"程式遇到問題：{ex.Message}\n\n請把這個檔案傳給我檢查：\n{log}", "短影片配音", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
