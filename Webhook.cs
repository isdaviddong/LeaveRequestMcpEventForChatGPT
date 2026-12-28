using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

static class Webhook
{
    static readonly HttpClient Client = new(new SocketsHttpHandler {
        AllowAutoRedirect = false, UseProxy = false, UseCookies = false,
        ConnectCallback = ConnectPublic
    }) { Timeout = TimeSpan.FromSeconds(5), MaxResponseContentBufferSize = 16384 };

    // 只連公開 IPv4，直接使用檢查過的 IP，TLS 仍驗證原主機名。
    static async ValueTask<Stream> ConnectPublic(SocketsHttpConnectionContext ctx, CancellationToken ct)
    {
        foreach (var ip in await Dns.GetHostAddressesAsync(ctx.DnsEndPoint.Host, ct))
        {
            var b = ip.GetAddressBytes();
            if (b.Length != 4 || b[0] is 0 or 10 or 127 or >= 224 ||
                b[0] == 100 && b[1] is >= 64 and <= 127 ||
                b[0] == 169 && b[1] == 254 || b[0] == 172 && b[1] is >= 16 and <= 31 ||
                b[0] == 192 && b[1] is 0 or 88 or 168 ||
                b[0] == 198 && b[1] is 18 or 19 or 51 || b[0] == 203 && b[1] == 0 ||
                ip.ToString() == "168.63.129.16") continue;
            var tcp = new TcpClient();
            try { await tcp.ConnectAsync(ip, 443, ct); return tcp.GetStream(); }
            catch { tcp.Dispose(); throw; }
        }
        throw new HttpRequestException();
    }

    static async Task<HttpResponseMessage> Post(Subscription sub, string id, string body)
    {
        if (!Uri.TryCreate(sub.Url, UriKind.Absolute, out var url) || url.Scheme != "https" ||
            url.Port != 443 || url.UserInfo != "" || url.Fragment != "" ||
            !(url.Host == "chatgpt.com" || url.Host.EndsWith(".chatgpt.com", StringComparison.Ordinal)
              || url.Host == "openai.com" || url.Host.EndsWith(".openai.com", StringComparison.Ordinal)))
            throw new HttpRequestException();

        var time = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var signed = Encoding.UTF8.GetBytes($"{id}.{time}.{body}");
        string Sign(byte[] key) => "v1," + Convert.ToBase64String(HMACSHA256.HashData(key, signed));
        var signature = Sign(sub.Secret);
        if (sub.Previous != null && sub.Until > DateTime.UtcNow) signature += " " + Sign(sub.Previous);

        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        request.Headers.Add("webhook-id", id);
        request.Headers.Add("webhook-timestamp", time.ToString());
        request.Headers.Add("webhook-signature", signature);
        request.Headers.Add("X-MCP-Subscription-Id", sub.Id);
        return await Client.SendAsync(request);
    }

    public static async Task Verify(Subscription sub)
    {
        var challenge = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var body = JsonSerializer.Serialize(new { type = "verification", challenge });
        using var res = await Post(sub, "msg_" + Guid.NewGuid().ToString("N"), body);
        res.EnsureSuccessStatusCode();
        try
        {
            using var json = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            if (json.RootElement.ValueKind == JsonValueKind.Object &&
                json.RootElement.TryGetProperty("challenge", out var value) && value.ValueKind == JsonValueKind.String &&
                CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(challenge),
                    Encoding.UTF8.GetBytes(value.GetString()!))) return;
        }
        catch (JsonException) { }
        throw new HttpRequestException();
    }

    public static async Task Send(Subscription sub, string eventId, string body)
    {
        if (Encoding.UTF8.GetByteCount(body) > 256 * 1024) { Console.Error.WriteLine("事件過大"); return; }
        for (int i = 0; i < 3; i++)
        {
            if (i > 0) await Task.Delay(1000 * (1 << (i - 1)));
            if (sub.Expires <= DateTime.UtcNow) return;
            try
            {
                using var res = await Post(sub, eventId, body);
                Console.WriteLine($"leave.requested → HTTP {(int)res.StatusCode}");
                if ((int)res.StatusCode < 500 && (int)res.StatusCode is not (408 or 429)) return;
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
            { Console.Error.WriteLine($"Webhook 失敗，第 {i + 1} 次"); }
        }
    }
}
