using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ShortVideoDubbing;

public static class Ssml
{
    // 好[ㄏㄠˇ] 或 重[蟲]：括號前一個字用括號裡的讀法
    private static readonly Regex Reading = new(@"(.)[\[［]([^\]］]+)[\]］]", RegexOptions.Compiled);
    private static readonly Regex Bopomofo = new(@"^[\u3105-\u312Fˉˊˇˋ˙\s]+$", RegexOptions.Compiled);

    public static string PlainText(string text) => Reading.Replace(Direction.Split(text).Say, "$1").Trim();

    public static bool HasBopomofo(string text) =>
        Reading.Matches(text).Any(m => Bopomofo.IsMatch(m.Groups[2].Value));

    public static string Build(string text, string moodName, int lineRate, Role role, VoiceInfo voice)
    {
        // Azure 不懂自由描述，挑最接近的語氣
        var (how, say) = Direction.Split(text);
        if (how != "") { text = say; moodName = Moods.FromHint(how); }
        var mood = Moods.Find(moodName);
        int rate = role.Rate + lineRate, pitch = role.Pitch, volume = 0;

        var style = mood.Styles.FirstOrDefault(voice.Styles.Contains);
        if (style == null) { rate += mood.Rate; pitch += mood.Pitch; volume += mood.Volume; }

        string? play = null;
        if (role.Age != "一般")
        {
            var wanted = role.Age == "老人"
                ? voice.Gender == "Male" ? new[] { "SeniorMale", "OlderAdultMale" } : new[] { "SeniorFemale", "OlderAdultFemale" }
                : voice.Gender == "Male" ? new[] { "Boy" } : new[] { "Girl" };
            play = wanted.FirstOrDefault(voice.Roles.Contains);
            // 扮演年齡必須搭配一種情緒，沒選情緒時用 calm
            if (play != null && style == null)
                style = voice.Styles.Contains("calm") ? "calm" : voice.Styles.FirstOrDefault();
            if (style == null) play = null;
            if (play == null)
            {
                if (role.Age == "老人") { rate -= 15; pitch -= 12; }
                else { rate += 5; pitch += 22; }
            }
        }

        rate = Math.Clamp(rate, -50, 100);
        pitch = Math.Clamp(pitch, -45, 45);

        var body = Body(text, voice);
        if (rate != 0 || pitch != 0 || volume != 0)
            body = $"<prosody rate=\"{rate:+0;-0;+0}%\" pitch=\"{pitch:+0;-0;+0}%\" volume=\"{volume:+0;-0;+0}%\">{body}</prosody>";
        if (style != null)
            body = $"<mstts:express-as style=\"{style}\"{(play != null ? $" role=\"{play}\"" : "")}>{body}</mstts:express-as>";

        return "<speak version=\"1.0\" xmlns=\"http://www.w3.org/2001/10/synthesis\" xmlns:mstts=\"https://www.w3.org/2001/mstts\" " +
               $"xml:lang=\"{voice.Locale}\"><voice name=\"{SecurityElement.Escape(voice.Id)}\">{body}</voice></speak>";
    }

    private static string Body(string text, VoiceInfo voice)
    {
        var sb = new StringBuilder();
        int at = 0;
        foreach (Match m in Reading.Matches(text))
        {
            sb.Append(SecurityElement.Escape(text[at..m.Index]));
            var word = SecurityElement.Escape(m.Groups[1].Value);
            var say = m.Groups[2].Value.Trim();
            if (!Bopomofo.IsMatch(say)) sb.Append($"<sub alias=\"{SecurityElement.Escape(say)}\">{word}</sub>");
            else if (voice.IsTaiwan) sb.Append($"<phoneme alphabet=\"sapi\" ph=\"{say}\">{word}</phoneme>");
            else sb.Append(word);
            at = m.Index + m.Length;
        }
        sb.Append(SecurityElement.Escape(text[at..]));
        return sb.ToString();
    }

    public static string Stamp(string ssml) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ssml)))[..16];

    /// <summary>估算計費字元：中文字算 2，其他算 1，speak 與 voice 標籤不算。</summary>
    public static int Billable(string ssml)
    {
        var inner = Regex.Replace(ssml, "</?(speak|voice)[^>]*>", "");
        return inner.Sum(c => c >= 0x2E80 && c <= 0x9FFF || c >= 0xF900 && c <= 0xFAFF ? 2 : 1);
    }
}
