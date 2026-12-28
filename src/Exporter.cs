using System.Text;

namespace ShortVideoDubbing;

public record ExportOptions(string Folder, int GapMs, bool Each, bool Merged, bool Subtitle, bool RoleInSubtitle);

public static class Exporter
{
    public static string Run(VideoProject project, ExportOptions o)
    {
        var name = State.SafeName(project.Title);
        var dir = Path.Combine(o.Folder, $"{name}_配音_{DateTime.Now:yyyyMMdd_HHmmss}");
        Directory.CreateDirectory(dir);
        var lines = project.Lines.Where(l => l.HasAudio).ToList();
        var files = lines.Select(State.AudioFile).ToList();

        if (o.Each)
            for (int i = 0; i < lines.Count; i++)
                AudioTools.ToMp3(files[i], Path.Combine(dir, $"{lines[i].Index:00}_{State.SafeName(lines[i].RoleName)}.mp3"));

        if (o.Merged)
        {
            var wav = Path.Combine(dir, "merge.tmp.wav");
            AudioTools.Merge(files, o.GapMs, wav);
            AudioTools.ToMp3(wav, Path.Combine(dir, $"{name}_完整版.mp3"));
            File.Delete(wav);
        }

        if (o.Subtitle)
            File.WriteAllText(Path.Combine(dir, $"{name}_字幕.srt"), Srt(lines, o), new UTF8Encoding(true));
        return dir;
    }

    private static string Srt(List<ScriptLine> lines, ExportOptions o)
    {
        var sb = new StringBuilder();
        long at = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            var l = lines[i];
            var text = Ssml.PlainText(l.Text);
            if (o.RoleInSubtitle) text = $"{l.RoleName}：{text}";
            sb.Append($"{i + 1}\r\n{Time(at)} --> {Time(at + l.DurationMs)}\r\n{text}\r\n\r\n");
            at += l.DurationMs + o.GapMs;
        }
        return sb.ToString();
    }

    private static string Time(long ms) => TimeSpan.FromMilliseconds(ms).ToString(@"hh\:mm\:ss\,fff");
}
