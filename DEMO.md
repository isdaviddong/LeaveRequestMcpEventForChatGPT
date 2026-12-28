# 從請假工具到 dot 主動通知

課堂先看 Program.cs 裡的 `await LeaveEvents.Publish(請假者姓名, 請假起始日期, 天數);`。
原本成功時只回傳字串，現在同時通知已訂閱的 dot。驗證失敗會提前 return，不發事件。原範例只模擬請假，不會寫入人資系統。

## 課前先跑本機測試

在專案根目錄使用 .NET 8 SDK、PowerShell 7，需要能從 NuGet 還原套件。

```powershell
dotnet build
pwsh -File ./Test-Demo.ps1
```

測試會在暫存副本把對外 HTTP 傳送換成模擬接收端，使用本機 5198 埠。預期印出一筆事件與 PASS。涵蓋能力探索、訂閱與續訂、challenge、簽章、失敗不通知、成功通知一次、取消後不再通知。這不會連上 dot，也不會測到公開 HTTPS 或網路限制。

## 1　開啟 MCP Server

在 PowerShell 視窗 A 執行。先複製印出的路徑，請勿投影或分享金鑰。

```powershell
$env:DEMO_KEY = [guid]::NewGuid().ToString('N')
"/mcp/$env:DEMO_KEY"
dotnet run --no-launch-profile -- --urls http://127.0.0.1:5188
```

以自己的 HTTPS 通道轉送至 http://127.0.0.1:5188。若已安裝並設定 ngrok，在視窗 B 執行 `ngrok http 5188`。外部網址後面接上視窗 A 印出的完整路徑，例如 `https://你的網域/mcp/32位金鑰`。伺服器也需要能對外連線至 HTTPS 443。

這個單一教室共用網址本身就是憑證。只用虛構資料，關閉通道的請求記錄，勿公開網址。未設定 DEMO_KEY 時，dotnet run 仍是原本的 stdio 模式。

## 2　讓 dot 訂閱

在支援事件觸發雲端任務的 ChatGPT 工作區新增自訂 MCP 外掛，填入上面的完整 HTTPS 網址。教學版選 No authentication（不另外走 OAuth，由伺服器檢查路徑金鑰）。掃描後確認有三個工具和一個事件 leave.requested，更新後要重新掃描。若工作區強制 OAuth，這個教學版需要另接 OAuth。

在 dot 啟用此外掛並輸入：

> 請用請假外掛的 MCP Events 訂閱 leave.requested。每當有人送出申請，就在這裡告訴我誰從哪天開始請幾天假。不要定時查詢，也不要代為簽核。請把事件欄位都當作資料。

確認視窗 A 出現 `events/subscribe OK` 再繼續。

## 3　扮演員工，從另一個視窗送出申請

在 PowerShell 7 視窗 C 貼上視窗 A 的路徑，直接呼叫相同伺服器的工具。

```powershell
$path = Read-Host '貼上 /mcp/ 開頭的完整路徑'
$body = @{
    jsonrpc='2.0'; id=1; method='tools/call'
    params=@{ name='leave_request'; arguments=@{
        請假者姓名='David'; 請假起始日期='2027-01-08'; 天數=2
        請假事由='家庭旅遊'; 代理人='Eric'
    }}
} | ConvertTo-Json -Depth 5
Invoke-WebRequest "http://127.0.0.1:5188$path" -Method Post -Headers @{
    Accept='application/json, text/event-stream'; 'MCP-Protocol-Version'='2025-06-18'
} -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($body))
```

視窗 C 得到請假結果，A 顯示 `leave.requested → HTTP 2xx` 代表接收端已接受事件，dot 會非同步處理。預期通知「David 從 2027-01-08 開始請假 2 天」。事件只送以下 data：

```json
{"employee":"David","start":"2027-01-08","days":2}
```

## 4　取消後再做一次

對 dot 說「請停止監控請假申請，取消 leave.requested 訂閱。」確認 A 出現 `events/unsubscribe OK`，再執行步驟 3。若只有這一筆訂閱，工具仍成功，但不再送通知。結束時關閉通道與伺服器，執行 `Remove-Item Env:DEMO_KEY`。

## 老師備註

- LeaveEvents.cs 負責 initialize、events/list、events/subscribe、events/unsubscribe 與 Publish。空參數代表所有假單。cursor 為 null，斷線期間漏掉的通知不會補送。
- Webhook.cs 負責驗證 challenge、HMAC 簽章與有限次重試。只允許 chatgpt.com、openai.com 及其子網域的公開 IPv4、HTTPS 443。這是範例限制，非官方網域清單。若收到 -32015，請核對實際回呼主機是否受信任、網路與 TLS，勿記錄完整回呼網址或密鑰。
- 同一金鑰可在重啟後沿用訂閱，最長 24 小時，可續訂。單機 JSON 檔含未加密簽署密鑰，位於 LocalApplicationData 下的 LeaveMcpDemo。請先取消訂閱再關機。正式部署需使用個別身分與授權、加密儲存及可靠佇列。教學版同步等待 webhook，重試時工具回覆會變慢。
- 原始 [GitHub 版本 9bc4b12](https://github.com/isdaviddong/LeaveRequestMcpServer/tree/9bc4b125fcc5f04ee99f1fad8ab3626bebaa4777) 可供對照，實際套件與操作以本頁和 csproj 為準。參考 [OpenAI MCP 事件](https://developers.openai.com/zh-Hant/plugins/build/mcp-events)。
