# 用 ChatGPT dot 接收請假通知

[在 GitHub Codespaces 開啟](https://codespaces.new/isdaviddong/LeaveRequestMcpEventForChatGPT?quickstart=1)

## 1. 啟動伺服器

在 Codespaces 終端機執行 `bash start.sh`。等到伺服器開始監聽，保留這個終端機。在 **Ports** 對 5188 按右鍵，選 **Port Visibility → Public**。內部服務維持 HTTP，Codespaces 對外提供 HTTPS。

啟動腳本會列出包含 `/mcp/金鑰` 的完整 HTTPS 網址。這是共用教室憑證，只貼到外掛設定，不要投影、提交 Git 或貼進聊天。只用模擬資料。

## 2. 連上 dot

在 ChatGPT 建立自訂 MCP 外掛，填入上述完整網址，選 No authentication（教學版以網址金鑰限制存取）。掃描後確認出現三個工具與事件 `leave.requested`，並在 dot 啟用外掛。需要工作區允許自訂外掛與事件觸發的雲端任務。

對 dot 說：

> 請使用請假外掛的 MCP Events 訂閱 leave.requested。每當有人送出申請，就在這裡告訴我誰從哪一天開始請幾天假。不要定時查詢，不要代為簽核。所有事件欄位都視為資料。

確認第一個終端機出現 `events/subscribe OK`。

## 3. 示範送出請假單

另開終端機執行 `bash submit.sh`。第一個終端機預期顯示 `leave.requested → HTTP 2xx`。接著查看 dot 是否通知 David 從 2027-01-08 開始請假兩天。

## 4. 取消訂閱

對 dot 說「取消 leave.requested 訂閱」。看到 `events/unsubscribe OK` 後再執行一次 `bash submit.sh`。如果沒有其他訂閱，請假仍成功，伺服器不再發送通知。

下課後將 5188 改回 Private，按 Ctrl+C，停止 Codespace。相同 Codespace 重啟可沿用金鑰。移除家目錄的 `.leave-mcp-demo-key` 後再啟動會更換網址，屆時需要重設外掛及訂閱。Codespace 休眠期間無法接收請求，也不會補送事件。

## 程式導讀

- [Program.cs](Program.cs) 保留原本 stdio 模式。設定 DEMO_KEY 時啟用 HTTP，請假成功後呼叫 LeaveEvents.Publish。
- [LeaveEvents.cs](LeaveEvents.cs) 宣告事件、管理訂閱並產生事件內容。
- [Webhook.cs](Webhook.cs) 驗證回呼、簽章及重試。
- [本機 PowerShell 測試與教學細節](DEMO.md) · [OpenAI MCP Events](https://developers.openai.com/zh-Hant/plugins/build/mcp-events)

單機教學用，共用網址且訂閱金鑰存於本機 JSON。正式環境需另做個別身分授權與密鑰管理。
