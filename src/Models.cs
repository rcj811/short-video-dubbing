using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace ShortVideoDubbing;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string name = "")
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Raise(name);
        return true;
    }
}

public class VoiceInfo
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Gender { get; set; } = "Female";
    public string Locale { get; set; } = "zh-TW";
    public List<string> Styles { get; set; } = new();
    public List<string> Roles { get; set; } = new();

    /// <summary>本機聲音的語氣樣本：語氣名稱 → 錄音與文字稿。</summary>
    public Dictionary<string, VoiceSample> Samples { get; set; } = new();
    public bool Builtin { get; set; }

    [JsonIgnore] public bool IsLocal => Id.StartsWith("local:");
    [JsonIgnore] public string Icon => Gender == "Male" ? "FaceMan" : "FaceWoman";
    [JsonIgnore]
    public string MoodText
    {
        get
        {
            var made = Samples.Keys.Where(k => k != "一般").ToList();
            return made.Count == 0 ? "還沒有情緒樣本" : "可演：" + string.Join("、", made);
        }
    }
    [JsonIgnore] public bool IsTaiwan => Locale == "zh-TW";
    [JsonIgnore]
    public string Display => IsLocal
        ? $"{Name}（本機免費{(Samples.Count > 1 ? "・可演" + string.Join("、", Samples.Keys.Where(k => k != "一般")) : "")}）"
        : "Azure・" + $"{Name}（{(Gender == "Male" ? "男" : "女")}・{(IsTaiwan ? "台灣" : Locale == "zh-HK" ? "香港" : "大陸腔")}{(Styles.Count > 0 ? "・可演情緒" : "")}）";
}

public class VoiceSample
{
    public string File { get; set; } = "";
    public string Text { get; set; } = "";
}

public class Role : Observable
{
    private string _name = "", _voiceId = "zh-TW-HsiaoYuNeural", _color = "#B4552D", _age = "一般";
    private int _rate, _pitch;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get => _name; set { if (Set(ref _name, value)) Raise(nameof(Initial)); } }
    public string VoiceId { get => _voiceId; set => Set(ref _voiceId, value); }
    public string Color { get => _color; set => Set(ref _color, value); }
    public string Age { get => _age; set => Set(ref _age, value); }
    public int Rate { get => _rate; set => Set(ref _rate, value); }
    public int Pitch { get => _pitch; set => Set(ref _pitch, value); }

    [JsonIgnore] public string Initial => Name.Length > 0 ? Name[..1] : "?";
    [JsonIgnore] public string VoiceName { get; private set; } = "";

    public void RefreshVoice(IEnumerable<VoiceInfo> voices)
    {
        var name = voices.FirstOrDefault(v => v.Id == VoiceId)?.Name ?? VoiceId;
        VoiceName = Age == "一般" ? name : $"{name}・{Age}";
        Raise(nameof(VoiceName));
    }

    public Role Copy() => new()
    {
        Id = Id, Name = Name, VoiceId = VoiceId, Color = Color, Age = Age, Rate = Rate, Pitch = Pitch
    };
}

public class ScriptLine : Observable
{
    private string _text = "", _mood = "一般", _roleId = "", _roleName = "", _roleColor = "#8A7F73", _statusText = "還沒產生", _statusColor = "#8A7F73";
    private int _rate, _pitch, _volume, _index;
    private bool _hasAudio, _working, _playing, _isLocal;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string RoleId { get => _roleId; set => Set(ref _roleId, value); }
    public string Text { get => _text; set => Set(ref _text, value); }
    public string Mood { get => _mood; set { if (Set(ref _mood, value)) Raise(nameof(MoodIcon)); } }
    public int Rate { get => _rate; set => Set(ref _rate, value); }
    /// <summary>這一句的音調，百分比，正數比較高。</summary>
    public int Pitch { get => _pitch; set => Set(ref _pitch, value); }
    /// <summary>這一句的輕重，分貝。播放和匯出時才套用，改了不用重做。</summary>
    public int Volume { get => _volume; set => Set(ref _volume, value); }
    /// <summary>產生聲音時的設定指紋，用來判斷台詞改過沒有。</summary>
    public string Stamp { get; set; } = "";
    /// <summary>聲音是使用者自己匯入的，不會被「全部產生」蓋掉。</summary>
    public bool Imported { get; set; }
    public int DurationMs { get; set; }
    /// <summary>本機聲音每次唸都不同，換一個數字就是重唸。</summary>
    public int Seed { get; set; } = Random.Shared.Next(1, 1_000_000);

    [JsonIgnore] public int Index { get => _index; set => Set(ref _index, value); }
    [JsonIgnore] public string RoleName { get => _roleName; set => Set(ref _roleName, value); }
    [JsonIgnore] public string RoleColor { get => _roleColor; set => Set(ref _roleColor, value); }
    [JsonIgnore] public string StatusText { get => _statusText; set => Set(ref _statusText, value); }
    [JsonIgnore] public string StatusColor { get => _statusColor; set => Set(ref _statusColor, value); }
    [JsonIgnore] public bool HasAudio { get => _hasAudio; set => Set(ref _hasAudio, value); }
    [JsonIgnore] public bool IsLocal { get => _isLocal; set => Set(ref _isLocal, value); }
    [JsonIgnore] public bool Working { get => _working; set => Set(ref _working, value); }
    [JsonIgnore] public bool Playing { get => _playing; set { if (Set(ref _playing, value)) Raise(nameof(PlayIcon)); } }
    [JsonIgnore] public string PlayIcon => Playing ? "Stop" : "Play";
    [JsonIgnore] public string MoodIcon => Moods.Find(Mood).Icon;
    [JsonIgnore] public double OffsetDb => Loudness.OffsetOf(Mood) + Volume;
    [JsonIgnore] public bool NeedsWork { get; set; } = true;
}

public class VideoProject
{
    public string Title { get; set; } = "我的影片";
    public int GapMs { get; set; } = 300;
    public ObservableCollection<ScriptLine> Lines { get; set; } = new();
}

public class AppSettings
{
    public string Region { get; set; } = "eastasia";
    public string KeyProtected { get; set; } = "";
    public string UsageMonth { get; set; } = "";
    public long UsageChars { get; set; }
    public string LastProject { get; set; } = "我的影片";
    public string ExportFolder { get; set; } = "";
    public ObservableCollection<Role> Roles { get; set; } = new();
    public List<VoiceInfo> Voices { get; set; } = new();
    public ObservableCollection<VoiceInfo> LocalVoices { get; set; } = new();
    public string LocalFolder { get; set; } = "";
    public string LocalBackend { get; set; } = "vulkan";
}
