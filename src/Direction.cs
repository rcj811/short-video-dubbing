using System.Text.RegularExpressions;

namespace ShortVideoDubbing;

/// <summary>寫在台詞最前面的演法，例如「（生氣並大聲）我要打你哦！」。括號裡的字不會唸出來。</summary>
public static class Direction
{
    private static readonly Regex Head = new(@"^\s*[（(](?<how>[^（）()]{1,40})[）)]\s*(?<say>.*\S)\s*$", RegexOptions.Compiled | RegexOptions.Singleline);

    /// <summary>拆成「怎麼演」和「唸什麼」，沒寫演法時 How 是空字串。</summary>
    public static (string How, string Say) Split(string text)
    {
        var m = Head.Match(text);
        return m.Success ? (m.Groups["how"].Value.Trim(), m.Groups["say"].Value) : ("", text);
    }

    /// <summary>這句要比平常大聲或小聲多少（分貝）。</summary>
    public static double OffsetDb(string mood, string text)
    {
        var how = Split(text).How;
        if (new[] { "小聲", "輕聲", "低聲", "悄悄", "耳語", "偷偷" }.Any(how.Contains)) return -5;
        if (new[] { "大聲", "大喊", "大叫", "吼", "咆哮" }.Any(how.Contains)) return 4;
        return mood == "悄悄話" ? -5 : 0;
    }
}
