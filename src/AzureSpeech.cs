using System.Net;
using System.Text;
using System.Text.Json;

namespace ShortVideoDubbing;

public class SpeechException : Exception { public SpeechException(string message) : base(message) { } }

public static class AzureSpeech
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

    public static async Task<byte[]> SynthesizeAsync(string region, string key, string ssml, Action<string>? note, CancellationToken ct)
    {
        for (int attempt = 0; ; attempt++)
        {
            using var req = Request(HttpMethod.Post, region, key, "cognitiveservices/v1");
            req.Headers.Add("X-Microsoft-OutputFormat", "raw-48khz-16bit-mono-pcm");
            req.Content = new StringContent(ssml, Encoding.UTF8, "application/ssml+xml");
            using var res = await SendAsync(req, ct);
            if (res.IsSuccessStatusCode)
            {
                var pcm = await res.Content.ReadAsByteArrayAsync(ct);
                if (pcm.Length < 2000) throw new SpeechException("Azure 沒有回傳聲音，請檢查這句台詞是不是只有符號。");
                return pcm;
            }
            bool busy = res.StatusCode == HttpStatusCode.TooManyRequests || (int)res.StatusCode >= 500;
            if (!busy || attempt >= 5) throw new SpeechException(Explain(res.StatusCode));
            // 免費方案每分鐘有次數限制，等一下再試
            note?.Invoke("Azure 忙碌中，稍等自動重試…");
            await Task.Delay(TimeSpan.FromSeconds(6 + attempt * 6), ct);
        }
    }

    public static async Task<List<VoiceInfo>> GetVoicesAsync(string region, string key, CancellationToken ct)
    {
        using var req = Request(HttpMethod.Get, region, key, "cognitiveservices/voices/list");
        using var res = await SendAsync(req, ct);
        if (!res.IsSuccessStatusCode) throw new SpeechException(Explain(res.StatusCode));
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
        var list = new List<VoiceInfo>();
        foreach (var v in doc.RootElement.EnumerateArray())
        {
            var locale = Text(v, "Locale");
            if (locale is not ("zh-TW" or "zh-CN" or "zh-HK")) continue;
            list.Add(new VoiceInfo
            {
                Id = Text(v, "ShortName"), Name = Text(v, "LocalName"), Gender = Text(v, "Gender"), Locale = locale,
                Styles = Items(v, "StyleList"), Roles = Items(v, "RolePlayList"),
            });
        }
        return list.OrderBy(v => v.Locale == "zh-TW" ? 0 : v.Locale == "zh-CN" ? 1 : 2)
                   .ThenByDescending(v => v.Styles.Count > 0).ThenBy(v => v.Name).ToList();
    }

    private static HttpRequestMessage Request(HttpMethod method, string region, string key, string path)
    {
        var req = new HttpRequestMessage(method, $"https://{region}.tts.speech.microsoft.com/{path}");
        req.Headers.TryAddWithoutValidation("Ocp-Apim-Subscription-Key", key);
        req.Headers.TryAddWithoutValidation("User-Agent", "ShortVideoDubbing");
        return req;
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
    {
        try { return await Http.SendAsync(req, ct); }
        catch (HttpRequestException) { throw new SpeechException("連不到 Azure，請檢查網路，以及設定裡的「區域」有沒有選對。"); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new SpeechException("Azure 太久沒有回應，請再試一次。"); }
    }

    private static string Explain(HttpStatusCode code) => (int)code switch
    {
        401 or 403 => "金鑰或區域不對。請到「設定」確認金鑰，並選跟 Azure 上一樣的區域。",
        400 => "Azure 看不懂這句台詞，請檢查方括號裡的注音有沒有打錯。",
        429 => "超過 Azure 的使用限制。請等一分鐘再試；如果一直這樣，可能是這個月的免費額度用完了。",
        >= 500 => "Azure 目前有狀況，請晚點再試。",
        _ => $"Azure 回傳錯誤（代碼 {(int)code}）。",
    };

    private static string Text(JsonElement e, string name) => e.TryGetProperty(name, out var p) ? p.GetString() ?? "" : "";
    private static List<string> Items(JsonElement e, string name) =>
        e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Array
            ? p.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x != "").ToList() : new();
}
