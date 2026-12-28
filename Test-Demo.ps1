# PowerShell 7. 只對暫存副本替換最後一行 HTTP 傳送，保留原始簽章與驗證。
$ErrorActionPreference = 'Stop'
$dir = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))
$oldKey = $env:DEMO_KEY
$env:DEMO_KEY = [guid]::NewGuid().ToString('N')
$url = "http://127.0.0.1:5198/mcp/$env:DEMO_KEY"
$log = Join-Path $dir 'received.txt'
$process = $null
New-Item -Type Directory $dir | Out-Null
try {
    Copy-Item "$PSScriptRoot/*.cs*" $dir
    $file = Join-Path $dir 'Webhook.cs'
    $source = Get-Content $file -Raw
    $mock = @'
        var raw = await request.Content.ReadAsStringAsync();
        var msgId = request.Headers.GetValues("webhook-id").Single();
        var ts = request.Headers.GetValues("webhook-timestamp").Single();
        var mac = HMACSHA256.HashData(new byte[32], Encoding.UTF8.GetBytes(msgId + "." + ts + "." + raw));
        if (request.Headers.GetValues("webhook-signature").Single() != "v1," + Convert.ToBase64String(mac) ||
            request.Headers.GetValues("X-MCP-Subscription-Id").Single() != sub.Id)
            throw new Exception("Bad signature");
        using var doc = JsonDocument.Parse(raw);
        if (doc.RootElement.TryGetProperty("challenge", out var challengeValue))
            return new HttpResponseMessage(HttpStatusCode.OK) {
                Content = new StringContent(JsonSerializer.Serialize(new { challenge = challengeValue.GetString() }))
            };
        if (msgId != doc.RootElement.GetProperty("eventId").GetString()) throw new Exception("Bad ID");
        File.AppendAllText("received.txt", raw + "\n");
        return new HttpResponseMessage(HttpStatusCode.OK);
'@
    if (!$source.Contains('return await Client.SendAsync(request);')) { throw 'Mock injection failed' }
    Set-Content $file ($source.Replace('return await Client.SendAsync(request);', $mock))
    dotnet build $dir --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
    $process = Start-Process dotnet -WorkingDirectory $dir -ArgumentList 'bin/Debug/net8.0/MinimalMcpServer.dll --urls http://127.0.0.1:5198' -PassThru
    function Invoke-DemoRpc($method, $parameters) {
        $body = @{jsonrpc='2.0';id=1;method=$method;params=$parameters} | ConvertTo-Json -Depth 8 -Compress
        $r = Invoke-WebRequest $url -Method Post -ContentType 'application/json; charset=utf-8' -Headers @{
            Accept='application/json, text/event-stream'; 'MCP-Protocol-Version'='2025-06-18'
        } -Body ([Text.Encoding]::UTF8.GetBytes($body)) -TimeoutSec 10
        $raw = $r.Content
        if ($raw -is [byte[]]) { $raw = [Text.Encoding]::UTF8.GetString($raw) }
        if ($raw -match '(?m)^data: *(\{.*\})') { $raw = $Matches[1] }
        $reply = $raw | ConvertFrom-Json
        if ($reply.error) { throw ($reply.error | ConvertTo-Json) }
        return $reply.result
    }
    foreach ($i in 1..40) {
        try { $init = Invoke-DemoRpc 'initialize' @{protocolVersion='2025-06-18'}; break }
        catch { if ($i -eq 40 -or $process.HasExited) { throw }; Start-Sleep -Milliseconds 250 }
    }
    if ($null -eq $init.capabilities.events) { throw 'Missing events capability' }
    if ((Invoke-DemoRpc 'events/list' @{}).events[0].name -ne 'leave.requested') { throw 'Missing event' }
    if ('leave_request' -notin (Invoke-DemoRpc 'tools/list' @{}).tools.name) { throw 'Missing tool' }
    $p = @{name='leave.requested';arguments=@{};delivery=@{mode='webhook';url='https://chatgpt.com/demo';secret=('whsec_'+[Convert]::ToBase64String([byte[]]::new(32)))}}
    $sub = Invoke-DemoRpc 'events/subscribe' $p
    if (!$sub.id -or $sub.id -ne (Invoke-DemoRpc 'events/subscribe' $p).id) { throw 'Subscribe failed' }
    $call = @{name='leave_request';arguments=@{'請假者姓名'='David';'請假起始日期'='2027-01-08';'天數'=2;'請假事由'='private';'代理人'=''}}
    $null = Invoke-DemoRpc 'tools/call' $call
    if (Test-Path $log) { throw 'Invalid leave fired event' }
    $call.arguments['代理人']='Eric'
    $result = Invoke-DemoRpc 'tools/call' $call
    if ($result.isError) { throw $result.content[0].text }
    $eventBody = Get-Content $log -Raw
    $ev = $eventBody | ConvertFrom-Json
    if ($ev.name -ne 'leave.requested' -or $ev.data.employee -ne 'David' -or $ev.data.days -ne 2 -or $eventBody.Contains('private')) { throw 'Wrong payload' }
    $p.delivery.Remove('secret')
    1..2 | ForEach-Object { $null = Invoke-DemoRpc 'events/unsubscribe' $p }
    $null = Invoke-DemoRpc 'tools/call' $call
    if (@(Get-Content $log).Count -ne 1) { throw 'Wrong event count' }
    $eventBody
    'PASS - discovery, subscription, signature, leave, unsubscribe'
} finally {
    if ($process -and !$process.HasExited) { $process.Kill(); $process.WaitForExit() }
    $env:DEMO_KEY = $oldKey
    Remove-Item $dir -Recurse -Force
}
