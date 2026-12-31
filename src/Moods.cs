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
        // 新的情緒一律加在後面，聲音庫暫存檔是照順序命名的
        new("驚訝", "EmoticonExcitedOutline", new[] { "excited" }, 10, 14, 0, new[] { "驚訝", "吃驚", "震驚", "不敢相信" }),
        new("嚴肅", "AccountTieOutline", new[] { "serious" }, -6, -8, 0, new[] { "嚴肅", "認真", "命令", "威嚴" }),
        new("溫柔", "HeartOutline", new[] { "gentle", "affectionate", "calm" }, -10, 2, -10, new[] { "溫柔", "安慰", "關心" }),
        new("撒嬌", "EmoticonKissOutline", new[] { "affectionate" }, -4, 12, 0, new[] { "撒嬌", "拜託" }),
        new("疲累", "Sleep", new[] { "depressed" }, -18, -8, -10, new[] { "疲累", "疲憊", "好累", "很累", "無力", "嘆氣" }),
    };

    /// <summary>做情緒樣本用的描述和台詞（都用簡體，念得比較準）。</summary>
    public static readonly Dictionary<string, (string Style, string Line)> Acting = new()
    {
        ["開心"] = ("非常开心，兴奋大笑", "太棒了！我们终于成功了，今天真是最开心的一天！"),
        ["生氣"] = ("非常生气，大声怒吼", "你到底在搞什么！我说过多少次了，你怎么就是听不懂！"),
        ["傷心"] = ("非常难过，带着哭腔", "为什么会变成这样，我真的好难过，我不知道该怎么办。"),
        ["害怕"] = ("非常害怕，声音发抖", "那边好像有人，我好害怕，我们快点离开这里吧！"),
        ["悄悄話"] = ("压低声音，小声耳语", "嘘，小声一点，这件事情千万不要让别人知道。"),
        ["驚訝"] = ("非常惊讶，难以置信", "什么？真的假的！这怎么可能，我完全不敢相信！"),
        ["嚴肅"] = ("严肃有力，语气坚定", "所有人听好，这件事情非常重要，绝对不可以出错。"),
        ["溫柔"] = ("温柔体贴，轻声安慰", "没关系，慢慢来就好，我会一直在这里陪着你。"),
        ["撒嬌"] = ("撒娇，语气甜美", "拜托拜托嘛，你就帮我这一次，好不好啦？"),
        ["疲累"] = ("非常疲惫，有气无力", "我真的好累，已经没有力气了，让我休息一下吧。"),
    };

    public static readonly string[] Ages = { "一般", "老人", "小孩" };

    public static Mood Find(string name) => All.FirstOrDefault(m => m.Name == name) ?? All[0];

    public static string FromHint(string hint) =>
        All.FirstOrDefault(m => m.Words.Any(hint.Contains))?.Name ?? "一般";

    public static string AgeFromHint(string hint)
    {
        if (new[] { "老人", "阿伯", "阿公", "阿嬤", "爺", "奶奶", "老先生", "老太太" }.Any(hint.Contains)) return "老人";
        if (new[] { "小孩", "小朋友", "弟弟", "妹妹", "兒子", "女兒" }.Any(hint.Contains)) return "小孩";
        return "一般";
    }
}
