using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace ShortVideoDubbing;

/// <summary>在背景啟動 audio.cpp，用自己電腦的顯卡跑 VoxCPM2。</summary>
public static class LocalVox
{
    private const string Exe = "audiocpp_server.exe";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };
    private static Process? _process;
    private static int _port;
    private static string _backend = "";
    private static bool _warm;

    private static string PidFile => State.TempFile("voxcpm.pid");

    /// <summary>找出 audio.cpp 的資料夾：先用設定的，再找常見位置。</summary>
    public static string? FindFolder()
    {
        var set = State.Settings.LocalFolder;
        if (set != "" && File.Exists(Path.Combine(set, Exe))) return set;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var roots = new List<string> { Path.GetDirectoryName(Environment.ProcessPath)!, Path.Combine(home, "Downloads"), Path.Combine(home, "Desktop") };
        roots.AddRange(DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => d.RootDirectory.FullName));
        foreach (var root in roots)
        {
            try
            {
                foreach (var dir in Directory.EnumerateDirectories(root, "audio*"))
                {
                    if (File.Exists(Path.Combine(dir, Exe))) return Remember(dir);
                    foreach (var sub in Directory.EnumerateDirectories(dir))
                        if (File.Exists(Path.Combine(sub, Exe))) return Remember(sub);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return null;
    }

    private static string Remember(string dir)
    {
        State.Settings.LocalFolder = dir;
        return dir;
    }

    public static string? FindModel(string folder)
    {
        var models = Path.Combine(folder, "models");
        if (!Directory.Exists(models)) return null;
        try
        {
            return Directory.EnumerateFiles(models, "voxcpm2-*.gguf", SearchOption.AllDirectories)
                .Where(f => new FileInfo(f).Length > 500_000_000)
                .OrderBy(f => f.Contains("q8", StringComparison.OrdinalIgnoreCase) ? 0 : 1).FirstOrDefault();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private static async Task EnsureAsync(Action<string>? note, CancellationToken ct)
    {
        if (_process is { HasExited: false } && _backend == State.Settings.LocalBackend) return;
        Stop();

        var folder = FindFolder() ?? throw new SpeechException("找不到 audio.cpp。請到「設定」選它的資料夾（裡面有 audiocpp_server.exe）。");
        var model = FindModel(folder) ?? throw new SpeechException("audio.cpp 裡找不到 VoxCPM2 模型，請先在它的「模型」頁下載 VoxCPM2 的 Q8 版。");

        // 上次沒關乾淨的自己收掉；使用者自己開的不要動，請他關
        int old = File.Exists(PidFile) && int.TryParse(File.ReadAllText(PidFile), out var id) ? id : -1;
        foreach (var p in Process.GetProcessesByName("audiocpp_server"))
        {
            if (p.Id != old) throw new SpeechException("你開的 audio.cpp 黑色視窗還在執行，顯示記憶體會不夠用。請先關掉它，再試一次。");
            p.Kill();
            await p.WaitForExitAsync(ct);
        }

        note?.Invoke("正在啟動語音引擎…");
        _port = FreePort();
        _backend = State.Settings.LocalBackend;
        var config = new Dictionary<string, object>
        {
            ["host"] = "127.0.0.1", ["port"] = _port, ["backend"] = _backend, ["lazy_load"] = true, ["max_loaded_models"] = 1,
            ["idle_unload_ms"] = 600_000, ["ui"] = false,
            ["models"] = new[]
            {
                new Dictionary<string, object>
                {
                    ["id"] = "voxcpm2", ["family"] = "voxcpm2", ["path"] = model, ["task"] = "tts", ["mode"] = "offline",
                    // 樣本錄音上限：16 kHz × 20 秒（引擎預設 15 秒，內建聲音有的比較長）
                    ["session_options"] = new Dictionary<string, string> { ["voxcpm2.audiovae_encoder_sample_capacity"] = "320000" },
                },
            },
        };
        File.WriteAllText(State.TempFile("voxcpm.json"), JsonSerializer.Serialize(config));
        // 用相對檔名，資料夾有中文也不會出錯
        var info = new ProcessStartInfo(Path.Combine(folder, Exe)) { WorkingDirectory = State.DataDir, UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in new[] { "--config", "voxcpm.json", "--log", "--log-file", "voxcpm.log" }) info.ArgumentList.Add(a);
        _process = Process.Start(info) ?? throw new SpeechException("語音引擎啟動失敗。");
        File.WriteAllText(PidFile, _process.Id.ToString());
        _warm = false;

        for (int i = 0; i < 120; i++)
        {
            if (_process.HasExited) throw new SpeechException("語音引擎啟動後就關閉了。請把 data 資料夾裡的 voxcpm.log 傳給我看。");
            try
            {
                using var ping = new CancellationTokenSource(2000);
                using var res = await Http.GetAsync($"http://127.0.0.1:{_port}/health", ping.Token);
                if (res.IsSuccessStatusCode) return;
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { }
            await Task.Delay(500, ct);
        }
        throw new SpeechException("語音引擎太久沒有回應，請再試一次。");
    }

    /// <param name="continueFrom">true：接著樣本往下唸（腔調最穩）；false：只學音色，讓括號描述決定語氣。</param>
    public static async Task<byte[]> SynthesizeAsync(string text, string refWav, string refText, bool continueFrom, int seed,
        Action<string>? note, CancellationToken ct)
    {
        await EnsureAsync(note, ct);
        note?.Invoke(_warm ? "產生中…" : "第一次要載入模型，請等一下…");
        var body = new Dictionary<string, object>
        {
            ["model"] = "voxcpm2", ["input"] = text, ["seed"] = seed,
            ["voice_ref"] = new { type = "base64", data = Convert.ToBase64String(File.ReadAllBytes(refWav)) },
        };
        if (continueFrom)
        {
            body["reference_text"] = refText;
            body["options"] = new { ultimate_clone = true };
        }
        try
        {
            using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            using var res = await Http.PostAsync($"http://127.0.0.1:{_port}/v1/audio/speech", content, ct);
            var bytes = await res.Content.ReadAsByteArrayAsync(ct);
            if (!res.IsSuccessStatusCode) throw new SpeechException(Explain(Encoding.UTF8.GetString(bytes)));
            _warm = true;
            return AudioTools.WavToPcm(bytes);
        }
        catch (HttpRequestException)
        {
            Stop();
            throw new SpeechException("語音引擎中途停止了，可能是顯示記憶體不夠。請關掉遊戲或影片再試，或到「設定」改用 CPU。");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new SpeechException("這句等太久了，請縮短台詞再試。"); }
    }

    private static string Explain(string body)
    {
        var message = body;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var e))
                message = e.ValueKind == JsonValueKind.Object && e.TryGetProperty("message", out var m) ? m.GetString() ?? body : e.ToString();
        }
        catch (JsonException) { }
        if (message.Contains("capacity exceeded", StringComparison.OrdinalIgnoreCase)) return "這個聲音的樣本錄音太長，請換 18 秒以內的。";
        if (message.Contains("memory", StringComparison.OrdinalIgnoreCase) || message.Contains("device lost", StringComparison.OrdinalIgnoreCase))
            return "顯示記憶體不夠。請關掉遊戲或影片再試，或到「設定」改用 CPU。";
        return "語音引擎回報錯誤：" + (message.Length > 200 ? message[..200] : message);
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    public static void Stop()
    {
        var p = _process;
        _process = null;
        if (p == null) return;
        try
        {
            if (!p.HasExited) { p.Kill(); p.WaitForExit(5000); }
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        File.Delete(PidFile);
        p.Dispose();
    }
}
