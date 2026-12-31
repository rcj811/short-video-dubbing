using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace ShortVideoDubbing;

/// <summary>把台詞整理成 VoxCPM2 念得準的樣子：指定讀音換成 {拼音}，其他字轉簡體（模型幾乎只學過簡體）。</summary>
public static class LocalText
{
    private static readonly Regex Reading = new(@"(.)[\[［]([^\]］]+)[\]］]", RegexOptions.Compiled);

    // 台灣念法跟模型預設（大陸念法）不同的常用字
    private static readonly (string Word, string Say)[] Taiwan =
    {
        ("垃圾", "{le4}{se4}"), ("期", "{qi2}"), ("危", "{wei2}"), ("微", "{wei2}"), ("擊", "{ji2}"), ("究", "{jiu4}"),
        ("企", "{qi4}"), ("識", "{shi4}"), ("惜", "{xi2}"), ("昔", "{xi2}"), ("夕", "{xi4}"), ("帆", "{fan2}"),
        ("築", "{zhu2}"), ("息", "{xi2}"), ("液", "{yi4}"), ("亞", "{ya3}"), ("質", "{zhi2}"),
    };

    public static string Convert(string text)
    {
        text = Reading.Replace(text.Trim(), m => Pinyin(m.Groups[2].Value.Trim()) is { } py ? "{" + py + "}" : m.Groups[2].Value.Trim());
        var parts = Regex.Split(text, @"(\{[a-z]+[1-5]\})");
        for (int i = 0; i < parts.Length; i += 2)
        {
            var p = parts[i];
            foreach (var (word, say) in Taiwan) p = p.Replace(word, say);
            parts[i] = Simplify(p);
        }
        return string.Concat(parts);
    }

    public static string Simplify(string s)
    {
        if (s.Length == 0) return s;
        // 助詞的「著」簡體要寫「着」，不然會念成ㄓㄨˋ
        s = Regex.Replace(s, "(?<![名顯原編土巨專論合])著(?![名作稱])", "着");
        if (!OperatingSystem.IsWindows()) return s;
        var sb = new StringBuilder(s.Length + 1);
        int n = LCMapStringEx("zh-CN", 0x02000000, s, s.Length, sb, sb.Capacity, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        return n > 0 ? sb.ToString(0, n) : s;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int LCMapStringEx(string locale, uint flags, string src, int srcLen, StringBuilder dest, int destLen,
        IntPtr version, IntPtr reserved, IntPtr sort);

    private static readonly Dictionary<char, string> Initials = new()
    {
        ['ㄅ'] = "b", ['ㄆ'] = "p", ['ㄇ'] = "m", ['ㄈ'] = "f", ['ㄉ'] = "d", ['ㄊ'] = "t", ['ㄋ'] = "n", ['ㄌ'] = "l",
        ['ㄍ'] = "g", ['ㄎ'] = "k", ['ㄏ'] = "h", ['ㄐ'] = "j", ['ㄑ'] = "q", ['ㄒ'] = "x", ['ㄓ'] = "zh", ['ㄔ'] = "ch",
        ['ㄕ'] = "sh", ['ㄖ'] = "r", ['ㄗ'] = "z", ['ㄘ'] = "c", ['ㄙ'] = "s",
    };

    // 韻母 → (有聲母時, 沒有聲母時)
    private static readonly Dictionary<string, (string With, string Alone)> Finals = new()
    {
        [""] = ("i", ""), ["ㄚ"] = ("a", "a"), ["ㄛ"] = ("o", "o"), ["ㄜ"] = ("e", "e"), ["ㄝ"] = ("e", "e"), ["ㄞ"] = ("ai", "ai"),
        ["ㄟ"] = ("ei", "ei"), ["ㄠ"] = ("ao", "ao"), ["ㄡ"] = ("ou", "ou"), ["ㄢ"] = ("an", "an"), ["ㄣ"] = ("en", "en"),
        ["ㄤ"] = ("ang", "ang"), ["ㄥ"] = ("eng", "eng"), ["ㄦ"] = ("er", "er"), ["ㄧ"] = ("i", "yi"), ["ㄧㄚ"] = ("ia", "ya"),
        ["ㄧㄛ"] = ("io", "yo"), ["ㄧㄝ"] = ("ie", "ye"), ["ㄧㄠ"] = ("iao", "yao"), ["ㄧㄡ"] = ("iu", "you"), ["ㄧㄢ"] = ("ian", "yan"),
        ["ㄧㄣ"] = ("in", "yin"), ["ㄧㄤ"] = ("iang", "yang"), ["ㄧㄥ"] = ("ing", "ying"), ["ㄨ"] = ("u", "wu"), ["ㄨㄚ"] = ("ua", "wa"),
        ["ㄨㄛ"] = ("uo", "wo"), ["ㄨㄞ"] = ("uai", "wai"), ["ㄨㄟ"] = ("ui", "wei"), ["ㄨㄢ"] = ("uan", "wan"), ["ㄨㄣ"] = ("un", "wen"),
        ["ㄨㄤ"] = ("uang", "wang"), ["ㄨㄥ"] = ("ong", "weng"), ["ㄩ"] = ("v", "yu"), ["ㄩㄝ"] = ("ve", "yue"), ["ㄩㄢ"] = ("uan", "yuan"),
        ["ㄩㄣ"] = ("un", "yun"), ["ㄩㄥ"] = ("iong", "yong"),
    };

    /// <summary>ㄏㄠˇ → hao3；不是注音就回傳 null。</summary>
    public static string? Pinyin(string bopomofo)
    {
        int tone = 1;
        var body = new StringBuilder();
        foreach (var c in bopomofo)
        {
            if (c == 'ˊ') tone = 2;
            else if (c == 'ˇ' || c == 'ˬ') tone = 3;
            else if (c == 'ˋ') tone = 4;
            else if (c == '˙') tone = 5;
            else if (c == 'ˉ' || c == ' ') continue;
            else if (c == '一') body.Append('ㄧ');
            else body.Append(c);
        }
        var s = body.ToString();
        if (s.Length == 0) return null;
        var head = Initials.TryGetValue(s[0], out var ini) ? ini : "";
        if (!Finals.TryGetValue(head == "" ? s : s[1..], out var f)) return null;
        if (head == "") return f.Alone == "" ? null : f.Alone + tone;
        if (s.Length == 1 && head is not ("zh" or "ch" or "sh" or "r" or "z" or "c" or "s")) return null;
        var tail = head is "j" or "q" or "x" ? f.With.Replace('v', 'u') : f.With;
        return head + tail + tone;
    }
}
