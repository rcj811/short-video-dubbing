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

    /// <summary>取出 WAV 裡的聲音，必要時轉成 48 kHz 單聲道。</summary>
    public static byte[] WavToPcm(byte[] wav)
    {
        using (var r = new WaveFileReader(new MemoryStream(wav)))
            if (r.WaveFormat.SampleRate == 48000 && r.WaveFormat.Channels == 1 && r.WaveFormat.BitsPerSample == 16)
                return ReadAll(r);
        string a = State.TempFile("convert-in.wav"), b = State.TempFile("convert-out.wav");
        File.WriteAllBytes(a, wav);
        Import(a, b);
        using var c = new WaveFileReader(b);
        return ReadAll(c);
    }

    private static byte[] ReadAll(WaveFileReader r)
    {
        using var m = new MemoryStream();
        r.CopyTo(m);
        return m.ToArray();
    }

    /// <summary>改變語速但不改音調（1.2 = 快兩成）。</summary>
    public static byte[] ChangeSpeed(byte[] pcm, double speed)
    {
        const int Win = 1920, Hop = 960, Seek = 480; // 40、20、10 毫秒
        int n = pcm.Length / 2;
        if (Math.Abs(speed - 1) < 0.01 || n < Win * 4) return pcm;
        var x = new short[n];
        Buffer.BlockCopy(pcm, 0, x, 0, n * 2);
        int frames = (int)((n - Win - Seek * 2) / (Hop * speed));
        var y = new float[frames * Hop + Win];
        int prev = 0;
        for (int f = 0; f < frames; f++)
        {
            int at = f == 0 ? 0 : (int)(f * Hop * speed), best = at;
            if (f > 0)
            {
                // 找跟上一段最接得起來的位置
                double top = double.MinValue;
                int want = prev + Hop;
                for (int d = -Seek; d <= Seek; d += 8)
                {
                    int p = at + d;
                    if (p < 0 || p + Hop >= n || want + Hop >= n) continue;
                    double dot = 0, e = 1;
                    for (int i = 0; i < Hop; i += 4) { dot += (double)x[want + i] * x[p + i]; e += (double)x[p + i] * x[p + i]; }
                    double score = dot / Math.Sqrt(e);
                    if (score > top) { top = score; best = p; }
                }
            }
            for (int i = 0; i < Win && best + i < n; i++)
            {
                float w = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / Win));
                if (f == 0 && i < Hop) w = 1;
                y[f * Hop + i] += x[best + i] * w;
            }
            prev = best;
        }
        var result = new byte[y.Length * 2];
        for (int i = 0; i < y.Length; i++) BitConverter.TryWriteBytes(result.AsSpan(i * 2), (short)Math.Clamp(y[i], short.MinValue, short.MaxValue));
        return result;
    }

    /// <summary>改變語速和音調（pitch 1.1 = 高一成），兩個互不影響。</summary>
    public static byte[] Shape(byte[] pcm, double speed, double pitch)
    {
        if (Math.Abs(pitch - 1) < 0.005) return ChangeSpeed(pcm, speed);
        // 先拉長或縮短，再用不同速度重新取樣：長度補回來，音調就變了
        var src = ChangeSpeed(pcm, speed / pitch);
        int n = src.Length / 2, count = (int)((n - 1) / pitch);
        if (count < 1) return pcm;
        var x = new short[n];
        Buffer.BlockCopy(src, 0, x, 0, n * 2);
        var result = new byte[count * 2];
        for (int i = 0; i < count; i++)
        {
            double at = i * pitch;
            int k = (int)at;
            double t = at - k, a = x[Math.Max(0, k - 1)], b = x[k], c = x[Math.Min(n - 1, k + 1)], d = x[Math.Min(n - 1, k + 2)];
            double v = b + 0.5 * t * (c - a + t * (2 * a - 5 * b + 4 * c - d + t * (3 * (b - c) + d - a)));
            BitConverter.TryWriteBytes(result.AsSpan(i * 2), (short)Math.Clamp(v, short.MinValue, short.MaxValue));
        }
        return result;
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

    /// <summary>讀出一句的聲音，調到正常音量。</summary>
    public static byte[] ReadLevel(string file, double offsetDb = 0)
    {
        using var r = new WaveFileReader(file);
        return Loudness.Level(ReadAll(r), offsetDb);
    }

    public static void Merge(IReadOnlyList<ScriptLine> lines, int gapMs, string path)
    {
        using var w = new WaveFileWriter(path, Format);
        var gap = new byte[gapMs * 48 * 2];
        for (int i = 0; i < lines.Count; i++)
        {
            w.Write(ReadLevel(State.AudioFile(lines[i]), lines[i].OffsetDb));
            if (i < lines.Count - 1) w.Write(gap, 0, gap.Length);
        }
    }

    public static void ToMp3(string wav, string mp3)
    {
        using var r = new WaveFileReader(wav);
        ToMp3(r, mp3);
    }

    public static void ToMp3(ScriptLine line, string mp3)
    {
        var pcm = ReadLevel(State.AudioFile(line), line.OffsetDb);
        using var r = new RawSourceWaveStream(new MemoryStream(pcm), Format);
        ToMp3(r, mp3);
    }

    private static void ToMp3(IWaveProvider r, string mp3)
    {
        MediaFoundationApi.Startup();
        MediaFoundationEncoder.EncodeToMp3(r, mp3, 192000);
    }
}

public class Player
{
    private WaveOutEvent? _out;
    private Action? _done;

    /// <param name="level">已經調過音量的檔案傳 false。</param>
    public void Play(string file, Action? done = null, double offsetDb = 0, bool level = true)
    {
        Stop();
        // 先整個讀進記憶體，播放時檔案才不會被鎖住
        WaveStream reader = level
            ? new RawSourceWaveStream(new MemoryStream(AudioTools.ReadLevel(file, offsetDb)), AudioTools.Format)
            : new WaveFileReader(new MemoryStream(File.ReadAllBytes(file)));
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
