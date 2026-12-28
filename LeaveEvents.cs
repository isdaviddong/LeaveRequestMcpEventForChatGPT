using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

// 一個教室、一個共用身分、一種事件。一般 tools/* 仍交給 MCP SDK。
static class LeaveEvents
{
    const string Name = "leave.requested";
    static readonly string? Key = Environment.GetEnvironmentVariable("DEMO_KEY");
    static readonly string Folder = Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "LeaveMcpDemo");
    static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    static string Prefix => Hash(Key!)[..16] + "-";
    static readonly object Gate = new();

    static readonly object Definition = new
    {
        name = Name, description = "有人成功送出請假申請時通知我。監控所有申請，無需參數。",
        delivery = new[] { "webhook" },
        inputSchema = new { type = "object", properties = new { }, additionalProperties = false },
        payloadSchema = new
        {
            type = "object",
            properties = new { employee = new { type = "string" }, start = new { type = "string" }, days = new { type = "integer" } },
            required = new[] { "employee", "start", "days" }, additionalProperties = false
        }
    };

    public static async Task Handle(HttpContext ctx, RequestDelegate next, string key)
    {
        var req = ctx.Request;
        if (req.RouteValues["key"] as string != key || req.Headers.ContainsKey("Origin"))
        {
            ctx.Response.StatusCode = 403;
            return;
        }
        if (!HttpMethods.IsPost(req.Method)) { await next(ctx); return; }
        req.EnableBuffering();
        JsonNode? id = null;
        Task Reply(object result) => ctx.Response.WriteAsJsonAsync(new { jsonrpc = "2.0", id, result });
        Task Error(int code, string message, string reason) => ctx.Response.WriteAsJsonAsync(
            new { jsonrpc = "2.0", id, error = new { code, message, data = new { reason } } });
        try
        {
            var rpc = await JsonNode.ParseAsync(req.Body) as JsonObject ?? throw new JsonException();
            id = rpc["id"];
            var p = rpc["params"] as JsonObject ?? new JsonObject();
            switch (rpc["method"]?.GetValue<string>())
            {
                case "initialize":
                    // SDK 尚未宣告 events。無狀態 HTTP 直接回覆能力。
                    var version = p["protocolVersion"]?.GetValue<string>();
                    await Reply(new {
                        protocolVersion = version is "2025-03-26" or "2025-06-18" ? version : "2025-11-25",
                        capabilities = new { tools = new { }, events = new { } },
                        serverInfo = new { name = "LeaveRequest", version = "1.0" }
                    });
                    return;
                case "events/list": await Reply(new { events = new[] { Definition } }); return;
                case "events/subscribe": await Reply(await Subscribe(p, false)); return;
                case "events/unsubscribe": await Reply(await Subscribe(p, true)); return;
            }
        }
        catch (HttpRequestException) { await Error(-32015, "CallbackEndpointError", "challenge_failed"); return; }
        catch (OperationCanceledException) { await Error(-32015, "CallbackEndpointError", "timeout"); return; }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or ArgumentException)
        { await Error(-32602, "Invalid params", "invalid_input"); return; }

        req.Body.Position = 0;
        await next(ctx);
    }

    static async Task<object> Subscribe(JsonObject p, bool remove)
    {
        var delivery = p["delivery"] as JsonObject ?? throw new JsonException();
        if ((string?)p["name"] != Name || (p["arguments"] != null && p["arguments"] is not JsonObject { Count: 0 })
            || (string?)delivery["mode"] != "webhook") throw new JsonException();
        var url = (string?)delivery["url"] ?? throw new JsonException();
        var id = "sub_" + Hash(Key + Name + url);
        var path = Path.Combine(Folder, Prefix + id + ".json");
        Directory.CreateDirectory(Folder);
        if (remove)
        {
            lock (Gate) File.Delete(path);
            Console.WriteLine("events/unsubscribe OK");
            return new { };
        }

        var secret = (string?)delivery["secret"] ?? "";
        if (!secret.StartsWith("whsec_", StringComparison.Ordinal)) throw new JsonException();
        var bytes = Convert.FromBase64String(secret[6..]);
        if (bytes.Length is < 24 or > 64) throw new JsonException();
        var ttl = Math.Min((long?)p["ttlMs"] ?? 86400000, 86400000);
        if (ttl <= 0) throw new JsonException();
        var old = Read(path);
        var sub = new Subscription(id, url, bytes, DateTime.UtcNow.AddMilliseconds(ttl));
        if (old != null && old.Verified > DateTime.UtcNow.AddMinutes(-5))
            sub = sub with { Verified = old.Verified };
        else
            await Webhook.Verify(sub);
        if (old != null && !old.Secret.SequenceEqual(bytes))
            sub = sub with { Previous = old.Secret, Until = DateTime.UtcNow.AddMinutes(5) };
        else if (old?.Until > DateTime.UtcNow)
            sub = sub with { Previous = old.Previous, Until = old.Until };

        lock (Gate)
        {
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(sub));
            File.Move(path + ".tmp", path, true);
        }
        Console.WriteLine("events/subscribe OK");
        return new { id, refreshBefore = sub.Expires, cursor = (string?)null, truncated = false };
    }

    static Subscription? Read(string path)
    {
        lock (Gate)
        {
            if (!File.Exists(path)) return null;
            var sub = JsonSerializer.Deserialize<Subscription>(File.ReadAllText(path))!;
            if (sub.Expires > DateTime.UtcNow) return sub;
            File.Delete(path);
            return null;
        }
    }

    public static async Task Publish(string employee, string start, int days)
    {
        if (string.IsNullOrEmpty(Key) || !Directory.Exists(Folder)) return;
        var eventId = "evt_" + Guid.NewGuid().ToString("N");
        var body = JsonSerializer.Serialize(new {
            eventId, name = Name, timestamp = DateTime.UtcNow,
            data = new { employee, start, days }, cursor = (string?)null
        });
        try
        {
            foreach (var file in Directory.GetFiles(Folder, Prefix + "*.json"))
                if (Read(file) is { } sub) await Webhook.Send(sub, eventId, body);
        }
        catch (Exception e) { Console.Error.WriteLine($"請假已成功，通知失敗 ({e.GetType().Name})"); }
    }
}

record Subscription(string Id, string Url, byte[] Secret, DateTime Expires)
{
    public DateTime Verified { get; init; } = DateTime.UtcNow;
    public byte[]? Previous { get; init; }
    public DateTime Until { get; init; }
}
