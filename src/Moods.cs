namespace ShortVideoDubbing;

/// <summary>語氣。聲音有支援情緒就用真的情緒，沒有就用語速和音調模擬。</summary>
public record Mood(string Name, string Icon, string[] Styles, int Rate, int Pitch, int Volume, string[] Words)
{
    public override string ToString() => Name;
}

public static class Moods
{
    public static readonly Mood[] All =
    {
        new("一般", "EmoticonNeutralOutline", Array.Empty<string>(), 0, 0, 0, Array.Empty<string>()),
        new("開心", "EmoticonHappyOutline", new[] { "cheerful", "excited", "happy" }, 8, 8, 0, new[] { "開心", "高興", "興奮", "笑" }),
        new("生氣", "EmoticonAngryOutline", new[] { "angry", "disgruntled", "shouting" }, 16, 6, 0, new[] { "生氣", "怒", "罵", "吼", "火大", "不爽" }),
        new("傷心", "EmoticonCryOutline", new[] { "sad", "depressed", "disappointed" }, -20, -8, -15, new[] { "傷心", "難過", "哭", "委屈", "失望" }),
        new("害怕", "EmoticonFrownOutline", new[] { "fearful", "nervous" }, 14, 12, -10, new[] { "害怕", "怕", "緊張", "驚恐", "發抖" }),
        new("悄悄話", "VolumeLow", new[] { "whispering", "whisper", "gentle" }, -10, -4, -45, new[] { "悄悄", "小聲", "低語", "偷偷" }),
    };

    /// <summary>做情緒樣本用的描述和台詞（都用簡體，念得比較準）。</summary>
    public static readonly Dictionary<string, (string Style, string Line)> Acting = new()
    {
        ["開心"] = ("非常开心，兴奋大笑", "太棒了！我们终于成功了，今天真是最开心的一天！"),
        ["生氣"] = ("非常生气，大声怒吼", "你到底在搞什么！我说过多少次了，你怎么就是听不懂！"),
        ["傷心"] = ("非常难过，带着哭腔", "为什么会变成这样，我真的好难过，我不知道该怎么办。"),
        ["害怕"] = ("非常害怕，声音发抖", "那边好像有人，我好害怕，我们快点离开这里吧！"),
        ["悄悄話"] = ("压低声音，小声耳语", "嘘，小声一点，这件事情千万不要让别人知道。"),
    };

    public static readonly string[] Ages = { "一般", "老人", "小孩" };

    public static Mood Find(string name) => All.FirstOrDefault(m => m.Name == name) ?? All[0];

    /// <summary>只寫了一種語氣或年紀，不是一段描述。</summary>
    public static bool IsPlain(string hint) =>
        All.Any(m => m.Name == hint || m.Words.Contains(hint)) || AgeFromHint(hint) != "一般";

    public static string FromHint(string hint) =>
        All.FirstOrDefault(m => m.Words.Any(hint.Contains))?.Name ?? "一般";

    public static string AgeFromHint(string hint)
    {
        if (new[] { "老人", "阿伯", "阿公", "阿嬤", "爺", "奶奶", "老先生", "老太太" }.Any(hint.Contains)) return "老人";
        if (new[] { "小孩", "小朋友", "弟弟", "妹妹", "兒子", "女兒" }.Any(hint.Contains)) return "小孩";
        return "一般";
    }
}
