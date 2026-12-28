using NAudio.MediaFoundation;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace ShortVideoDubbing;

public static class AudioTools
{
    public static readonly WaveFormat Format = new(48000, 16, 1);

    /// <summary>去掉頭尾空白後存成 WAV，回傳長度（毫秒）。</summary>
    public static int SavePcm(byte[] pcm, string path)
    {
        int samples = pcm.Length / 2, first = 0, last = samples - 1;
        bool Loud(int i) => Math.Abs((int)BitConverter.ToInt16(pcm, i * 2)) > 180;
        while (first < samples && !Loud(first)) first++;
        while (last > first && !Loud(last)) last--;
        if (first >= samples) { first = 0; last = samples - 1; }
        first = Math.Max(0, first - 48 * 50);
        last = Math.Min(samples - 1, last + 48 * 120);
        int count = last - first + 1;
        using var w = new WaveFileWriter(path, Format);
        w.Write(pcm, first * 2, count * 2);
        return (int)(count / 48.0);
    }

    public static int Import(string source, string path)
    {
        using var reader = new AudioFileReader(source);
        ISampleProvider s = reader;
        if (s.WaveFormat.Channels == 2) s = new StereoToMonoSampleProvider(s);
        else if (s.WaveFormat.Channels != 1) throw new InvalidDataException("只支援單聲道或雙聲道的聲音檔。");
        if (s.WaveFormat.SampleRate != 48000) s = new WdlResamplingSampleProvider(s, 48000);
        WaveFileWriter.CreateWaveFile16(path, s);
        using var check = new WaveFileReader(path);
        return (int)check.TotalTime.TotalMilliseconds;
    }

    public static void Merge(IReadOnlyList<string> files, int gapMs, string path)
    {
        using var w = new WaveFileWriter(path, Format);
        var gap = new byte[gapMs * 48 * 2];
        for (int i = 0; i < files.Count; i++)
        {
            using var r = new WaveFileReader(files[i]);
            r.CopyTo(w);
            if (i < files.Count - 1) w.Write(gap, 0, gap.Length);
        }
    }

    public static void ToMp3(string wav, string mp3)
    {
        MediaFoundationApi.Startup();
        using var r = new WaveFileReader(wav);
        MediaFoundationEncoder.EncodeToMp3(r, mp3, 192000);
    }
}

public class Player
{
    private WaveOutEvent? _out;
    private Action? _done;

    public void Play(string file, Action? done = null)
    {
        Stop();
        // 先整個讀進記憶體，播放時檔案才不會被鎖住
        var reader = new WaveFileReader(new MemoryStream(File.ReadAllBytes(file)));
        var o = new WaveOutEvent();
        _out = o;
        _done = done;
        o.PlaybackStopped += (_, _) =>
        {
            o.Dispose();
            reader.Dispose();
            if (ReferenceEquals(_out, o)) { _out = null; Finish(); }
        };
        try
        {
            o.Init(reader);
            o.Play();
        }
        catch
        {
            _out = null;
            _done = null;
            o.Dispose();
            reader.Dispose();
            throw;
        }
    }

    public void Stop()
    {
        var o = _out;
        _out = null;
        o?.Stop();
        Finish();
    }

    private void Finish()
    {
        var d = _done;
        _done = null;
        d?.Invoke();
    }
}
