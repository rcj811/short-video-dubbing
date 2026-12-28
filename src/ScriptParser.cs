using System.Text.RegularExpressions;

namespace ShortVideoDubbing;

public record ParsedLine(string RoleName, string Hint, string Text);

public static class ScriptParser
{
    private static readonly Regex Head = new(
        @"^\s*(?<role>[^：:（()）\[\]，。！？,!?\s]{1,12})\s*(?:[（(](?<hint>[^）)]*)[）)])?\s*[：:]\s*(?<text>.+)$", RegexOptions.Compiled);

    public static List<ParsedLine> Parse(string script)
    {
        var result = new List<ParsedLine>();
        foreach (var raw in script.Replace("\r", "").Split('\n'))
        {
            var line = raw.Trim().TrimStart('-', '•', '・').Trim();
            if (line.Length == 0) continue;
            var m = Head.Match(line);
            if (m.Success && !m.Groups["role"].Value.All(char.IsDigit))
                result.Add(new(m.Groups["role"].Value, m.Groups["hint"].Value, m.Groups["text"].Value.Trim()));
            else
                result.Add(new("旁白", "", line));
        }
        return result;
    }
}
