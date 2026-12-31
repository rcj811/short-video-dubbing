namespace ShortVideoDubbing;

/// <summary>把每段聲音調到一樣大聲。播放和匯出時才套用，不會改到原本的檔案。</summary>
public static class Loudness
{
    private const double Target = -16, Ceiling = 0.89; // 平均 -16 dB，最高點約 -1 dB
    private const int Frame = 1200, Block = 48;        // 25 毫秒、1 毫秒（48 kHz）

    /// <summary>悄悄話要保留小聲的感覺。</summary>
    public static double OffsetOf(string mood) => mood == "悄悄話" ? -5 : 0;

    public static byte[] Level(byte[] pcm, double offsetDb = 0)
    {
        int n = pcm.Length / 2;
        if (n < Frame) return pcm;
        var x = new short[n];
        Buffer.BlockCopy(pcm, 0, x, 0, n * 2);

        // 只算有講話的部分，停頓不算
        var power = new double[n / Frame];
        for (int f = 0; f < power.Length; f++)
        {
            double sum = 0;
            for (int i = f * Frame; i < (f + 1) * Frame; i++) sum += (double)x[i] * x[i];
            power[f] = sum / Frame / (32768.0 * 32768.0);
        }
        double top = power.Max();
        if (top < 1e-8) return pcm;
        double level = 10 * Math.Log10(power.Where(p => p > top / 300).Average());
        double gain = Math.Pow(10, Math.Clamp(Target + offsetDb - level, -20, 24) / 20);

        // 太大聲的瞬間平順地壓下來，才不會破音
        const int Look = 20;
        int blocks = (n + Block - 1) / Block;
        var need = new double[blocks];
        for (int b = 0; b < blocks; b++)
        {
            double peak = 1e-9;
            for (int i = b * Block; i < Math.Min(n, (b + 1) * Block); i++) peak = Math.Max(peak, Math.Abs((int)x[i]) / 32768.0 * gain);
            need[b] = Math.Min(1, Ceiling / peak);
        }
        var low = new double[blocks];
        for (int b = 0; b < blocks; b++)
        {
            low[b] = 1;
            for (int k = Math.Max(0, b - Look - 1); k <= Math.Min(blocks - 1, b + Look + 1); k++) low[b] = Math.Min(low[b], need[k]);
        }
        var smooth = new double[blocks + 1];
        for (int b = 0; b < blocks; b++)
        {
            int from = Math.Max(0, b - Look), to = Math.Min(blocks - 1, b + Look);
            for (int k = from; k <= to; k++) smooth[b] += low[k];
            smooth[b] /= to - from + 1;
        }
        smooth[blocks] = smooth[blocks - 1];

        var result = new byte[n * 2];
        for (int i = 0; i < n; i++)
        {
            int b = i / Block;
            double t = (i % Block) / (double)Block;
            double v = x[i] * gain * (smooth[b] * (1 - t) + smooth[b + 1] * t);
            BitConverter.TryWriteBytes(result.AsSpan(i * 2), (short)Math.Clamp(v, short.MinValue, short.MaxValue));
        }
        return result;
    }
}
