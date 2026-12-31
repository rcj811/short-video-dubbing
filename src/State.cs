using System.Collections.ObjectModel;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace ShortVideoDubbing;

/// <summary>整個程式共用的資料與動作。</summary>
public static class State
{
    public const long FreeChars = 500_000;
    public static readonly string Version = Assembly.GetExecutingAssembly().GetName().Version!.ToString(3);
    public static readonly string[] Palette = { "#B4552D", "#2F7D6B", "#4A5FA5", "#A33B5E", "#8A6A1F", "#6B4C9A", "#3B7A9E", "#5E7D2F" };

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    public static string DataDir { get; private set; } = "";
    public static AppSettings Settings { get; private set; } = new();
    public static VideoProject Project { get; private set; } = new();
    public static Player Player { get; } = new();

    private static string SettingsFile => Path.Combine(DataDir, "settings.json");
    private static string ProjectsDir => Path.Combine(DataDir, "projects");
    private static string ProjectDir => Path.Combine(ProjectsDir, SafeName(Project.Title));
    public static string AudioFile(ScriptLine l) => Path.Combine(ProjectDir, "audio", l.Id + ".wav");
    public static string TempFile(string name) => Path.Combine(DataDir, name);

    public static void Load()
    {
        DataDir = PickDataDir();
        Settings = Read<AppSettings>(SettingsFile) ?? new();
        if (Settings.Voices.Count == 0)
            Settings.Voices = new()
            {
                new() { Id = "zh-TW-HsiaoChenNeural", Name = "曉臻" },
                new() { Id = "zh-TW-HsiaoYuNeural", Name = "曉雨" },
                new() { Id = "zh-TW-YunJheNeural", Name = "雲哲", Gender = "Male" },
            };
        AddBuiltinVoices();
        if (Settings.Roles.Count == 0)
        {
            Settings.Roles.Add(new Role { Name = "杏鮑菇", VoiceId = "local:tw3", Color = Palette[0] });
            Settings.Roles.Add(new Role { Name = "旁白", VoiceId = "local:tw1", Color = Palette[1] });
        }
        OpenProject(Settings.LastProject);
    }

    // ---- 本機聲音 ----
    public static string VoiceFile(string name) => Path.Combine(DataDir, "voices", name);
    public static IEnumerable<VoiceInfo> AllVoices => Settings.LocalVoices.Concat(Settings.Voices);

    /// <summary>設定或移除（null）某種語氣的樣本，舊檔案一起清掉。</summary>
    public static void SetSample(VoiceInfo voice, string mood, VoiceSample? sample)
    {
        if (voice.Samples.Remove(mood, out var old) && old.File != sample?.File) File.Delete(VoiceFile(old.File));
        if (sample != null) voice.Samples[mood] = sample;
        Refresh();
        Save();
    }

    private static void AddBuiltinVoices()
    {
        const string text = "大家好，歡迎使用語音朗讀。今天的會議有三個重點：第一，確認下週二的上線時程；第二，整理使用者的回饋；第三，安排教育訓練。有任何問題，歡迎隨時提出來討論。";
        string[] names = { "溫柔女聲", "主播女聲", "活潑女聲", "沉穩女聲", "低沉男聲", "清爽男聲", "主播男聲", "溫和長者" };
        Directory.CreateDirectory(Path.Combine(DataDir, "voices"));
        for (int i = 0; i < names.Length; i++)
        {
            string key = $"tw{i + 1}", file = key + ".wav";
            if (!File.Exists(VoiceFile(file)))
            {
                using var from = Assembly.GetExecutingAssembly().GetManifestResourceStream(file)!;
                using var to = File.Create(VoiceFile(file));
                from.CopyTo(to);
            }
            if (Settings.LocalVoices.All(v => v.Id != "local:" + key))
                Settings.LocalVoices.Add(new VoiceInfo
                {
                    Id = "local:" + key, Name = names[i], Gender = i < 4 ? "Female" : "Male", Builtin = true,
                    Samples = new() { ["一般"] = new VoiceSample { File = file, Text = text } },
                });
        }
    }

    private static string PickDataDir()
    {
        var beside = Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!, "data");
        try
        {
            Directory.CreateDirectory(beside);
            var probe = Path.Combine(beside, ".write");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return beside;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            var local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShortVideoDubbing");
            Directory.CreateDirectory(local);
            return local;
        }
    }

    private static T? Read<T>(string file) where T : class
    {
        if (!File.Exists(file)) return null;
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(file)); }
        catch (JsonException)
        {
            File.Copy(file, file + ".bad", true); // 留一份壞掉的檔案，不直接蓋掉
            return null;
        }
    }

    private static void Write(string file, object value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(value, value.GetType(), Json));
        File.Move(file + ".tmp", file, true);
    }

    public static void Save()
    {
        Write(SettingsFile, Settings);
        Write(Path.Combine(ProjectDir, "project.json"), Project);
    }

    // ---- 影片 ----
    public static List<string> ProjectNames() =>
        Directory.Exists(ProjectsDir)
            ? new DirectoryInfo(ProjectsDir).GetDirectories().OrderByDescending(d => d.LastWriteTime).Select(d => d.Name).ToList()
            : new();

    public static void OpenProject(string title)
    {
        title = SafeName(title);
        Project = Read<VideoProject>(Path.Combine(ProjectsDir, title, "project.json")) ?? new();
        Project.Title = title;
        Settings.LastProject = title;
        Directory.CreateDirectory(Path.Combine(ProjectDir, "audio"));
        Refresh();
        Save();
    }

    public static string SafeName(string s)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, ' ');
        s = s.Trim().TrimEnd('.');
        return s.Length == 0 ? "未命名" : s.Length > 60 ? s[..60].Trim() : s;
    }

    // ---- 金鑰（只存在這台電腦，用 Windows 帳號加密）----
    public static string Key
    {
        get
        {
            if (Settings.KeyProtected == "") return "";
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(Settings.KeyProtected), null, DataProtectionScope.CurrentUser)); }
            catch (Exception e) when (e is CryptographicException or FormatException) { return ""; }
        }
        set => Settings.KeyProtected = value == "" ? "" :
            Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser));
    }

    // ---- 用量 ----
    public static long Usage => Settings.UsageMonth == DateTime.Now.ToString("yyyy-MM") ? Settings.UsageChars : 0;
    private static void AddUsage(int chars)
    {
        var used = Usage;
        Settings.UsageMonth = DateTime.Now.ToString("yyyy-MM");
        Settings.UsageChars = used + chars;
    }

    // ---- 台詞 ----
    public static Role? RoleOf(ScriptLine l) => Settings.Roles.FirstOrDefault(r => r.Id == l.RoleId);
    public static VoiceInfo VoiceOf(Role r) =>
        AllVoices.FirstOrDefault(v => v.Id == r.VoiceId) ?? new VoiceInfo { Id = r.VoiceId, Name = r.VoiceId, Locale = r.VoiceId.Length > 5 ? r.VoiceId[..5] : "zh-TW" };

    public static SpeakJob JobOf(ScriptLine l)
    {
        var role = RoleOf(l) ?? throw new SpeechException("這句台詞還沒有選角色。");
        return new SpeakJob(l.Text, l.Mood, l.Rate, role, VoiceOf(role), l.Seed);
    }

    /// <summary>更新編號、角色名稱和狀態文字。</summary>
    public static void Refresh()
    {
        foreach (var r in Settings.Roles) r.RefreshVoice(AllVoices);
        int i = 1;
        foreach (var l in Project.Lines)
        {
            l.Index = i++;
            var role = RoleOf(l);
            l.RoleName = role?.Name ?? "未選角色";
            l.RoleColor = role?.Color ?? "#8A7F73";
            l.IsLocal = role != null && VoiceOf(role).IsLocal;
            l.HasAudio = File.Exists(AudioFile(l));
            var time = $"{l.DurationMs / 1000.0:0.0} 秒";
            if (!l.HasAudio) Mark(l, "還沒產生", "#8A7F73", true);
            else if (l.Imported) Mark(l, $"自己匯入 {time}", "#4A5FA5", false);
            else if (role == null || JobOf(l).Stamp != l.Stamp) Mark(l, "改過，要重做", "#B7791F", true);
            else Mark(l, $"完成 {time}", "#2F7D6B", false);
        }
    }

    private static void Mark(ScriptLine l, string text, string color, bool needs)
    {
        l.StatusText = text; l.StatusColor = color; l.NeedsWork = needs;
    }

    /// <summary>依台詞稿加入句子，遇到新角色自動建立。回傳新角色數量。</summary>
    public static int AddScript(IEnumerable<ParsedLine> lines)
    {
        int created = 0;
        foreach (var p in lines)
        {
            var role = Settings.Roles.FirstOrDefault(r => r.Name == p.RoleName);
            if (role == null)
            {
                role = NewRole(p.RoleName, p.Hint);
                Settings.Roles.Add(role);
                created++;
            }
            // 「老闆（生氣並大聲）：」這種不是單一語氣的寫法，整段當成演法
            var text = p.Hint == "" || Moods.IsPlain(p.Hint) || Direction.Split(p.Text).How != "" ? p.Text : $"（{p.Hint}）{p.Text}";
            Project.Lines.Add(new ScriptLine { RoleId = role.Id, Text = text, Mood = Moods.FromHint(p.Hint) });
        }
        return created;
    }

    public static Role NewRole(string name, string hint = "")
    {
        var all = name + hint;
        bool male = new[] { "老闆", "主管", "經理", "阿伯", "阿公", "爺", "先生", "爸", "哥", "弟", "叔", "男", "兒子" }.Any(all.Contains);
        var age = Moods.AgeFromHint(all);
        string[] pool = male && age == "老人" ? new[] { "tw8" } : male ? new[] { "tw6", "tw5", "tw7", "tw8" } : new[] { "tw3", "tw1", "tw4", "tw2" };
        // 挑最少角色在用的聲音，才分得出來
        var voice = "local:" + pool.OrderBy(p => Settings.Roles.Count(r => r.VoiceId == "local:" + p)).First();
        return new Role
        {
            Name = name, VoiceId = voice, Age = age,
            Color = Palette[Settings.Roles.Count % Palette.Length],
        };
    }

    public static async Task<int> SpeakAsync(SpeakJob job, string file, Action<string>? note, CancellationToken ct)
    {
        if (job.Voice.IsLocal)
        {
            var sample = job.Sample ?? throw new SpeechException("找不到這個角色的聲音，請重新選一個。");
            var wav = VoiceFile(sample.File);
            if (!File.Exists(wav)) throw new SpeechException("這個聲音的樣本檔不見了，請到「聲音庫」重新匯入。");
            // 有寫演法就照括號裡的描述演；沒寫就沿用樣本的語氣
            var (how, say) = Direction.Split(job.Text);
            var text = how == "" ? LocalText.Convert(say) : $"({LocalText.Simplify(how)}){LocalText.Convert(say)}";
            var voice = await LocalVox.SynthesizeAsync(text, wav, sample.Text, how == "", job.Seed, note, ct);
            return AudioTools.SavePcm(AudioTools.ChangeSpeed(voice, 1 + job.TotalRate / 100.0), file);
        }
        var ssml = job.BuildSsml();
        var key = Key;
        if (key == "") throw new SpeechException("還沒填 Azure 金鑰，請先到右上角「設定」。");
        var pcm = await AzureSpeech.SynthesizeAsync(Settings.Region, key, ssml, note, ct);
        AddUsage(Ssml.Billable(ssml));
        return AudioTools.SavePcm(pcm, file);
    }

    public static async Task GenerateAsync(ScriptLine l, CancellationToken ct)
    {
        l.Working = true;
        l.StatusText = "產生中…";
        l.StatusColor = "#B4552D";
        try
        {
            var job = JobOf(l);
            l.DurationMs = await SpeakAsync(job, AudioFile(l), s => l.StatusText = s, ct);
            l.Stamp = job.Stamp;
            l.Imported = false;
        }
        finally { l.Working = false; Refresh(); Save(); }
    }
}

/// <summary>要唸的一句話，加上角色、語氣等設定。</summary>
public record SpeakJob(string Text, string Mood, int LineRate, Role Role, VoiceInfo Voice, int Seed)
{
    public int TotalRate => Math.Clamp(Role.Rate + LineRate, -50, 100);

    /// <summary>有這種語氣的樣本就用它，沒有就用一般的。</summary>
    public VoiceSample? Sample => 
        Voice.Samples.GetValueOrDefault(Direction.Split(Text).How is { Length: > 0 } how ? Moods.FromHint(how) : Mood) ?? Voice.Samples.GetValueOrDefault("一般");

    public string BuildSsml() => Ssml.Build(Text, Mood, LineRate, Role, Voice);

    public string Stamp => Ssml.Stamp(Voice.IsLocal ? $"local|{Text}|{Sample?.File}|{TotalRate}|{Seed}{(Direction.Split(Text).How == "" ? "" : "|d")}" : BuildSsml());
}
