# MCP Events 實作教學｜有人送出請假單，ChatGPT dot 就主動通知

這個範例用一套**模擬請假系統**，示範如何讓 **ChatGPT 的個人助理 dot 訂閱 MCP 事件（MCP Events）**。

你可以先告訴 dot：「有人送出請假單時，請通知我。」這就是「訂閱」。當員工成功送出假單，請假系統就會主動把「收到新的請假申請」這個事件傳給 dot。接著，dot 會在原本的對話中告訴你誰要請假、從哪天開始、請幾天。你不必一直打開系統查看，dot 也不用每隔幾分鐘查詢一次。

實作使用 C#、.NET 8 和 GitHub Codespaces。你會先在 dot 設定訂閱，再從另一個終端機扮演員工送出假單，最後回到 dot 對話確認通知。

| 名稱 | 在實驗中的用途 |
| --- | --- |
| `LeaveRequest` | 你在 ChatGPT 建立的外掛程式 |
| `leave_request` | 送出模擬假單的 MCP Tool，由腳本呼叫 |
| `leave.requested` | 送單成功後發布的 MCP Event，由 dot 訂閱 |

開始前，請準備可使用 GitHub Codespaces 的帳號，以及可新增自訂 MCP 伺服器、使用 dot 與事件觸發雲端任務的 ChatGPT 工作區。範例只模擬請假，不會寫入人資系統。請全程使用虛構資料。

## 1. 在 Codespaces 啟動 MCP Server

[開啟本專案的 GitHub Codespaces](https://codespaces.new/isdaviddong/LeaveRequestMcpEventForChatGPT?quickstart=1)，或從 Repo 的 **Code → Codespaces** 建立開發環境。等 .NET 8 開發容器就緒，在專案根目錄開啟終端機 A，執行

```bash
bash start.sh
```

腳本會準備教學金鑰、編譯專案、印出完整網址，再啟動伺服器。等到看到 `Now listening on: http://0.0.0.0:5188` 再繼續。**保留終端機 A，讓伺服器持續運行。**

在 **Ports（連接埠）** 對 5188 按右鍵，選 **Port Visibility → Public**。內部 **Port Protocol** 保持 HTTP，由 Codespaces 對外提供 HTTPS。也可在另一個終端機執行

```bash
gh codespace ports visibility 5188:public -c "$CODESPACE_NAME"
```

複製終端機 A 印出的完整網址，格式如下。請使用你的實際值，包含最後的 `/mcp/` 和金鑰。

```text
https://<codespace>-5188.app.github.dev/mcp/<demo-key>
```

> **完整網址就是這個範例的存取憑證。** 下圖已將實際網址換成示意值。請只把真實網址貼入 ChatGPT 的伺服器設定，不要放進公開文件、投影片或聊天訊息。金鑰會重複使用，文末有更換方式。

## 2. 在 ChatGPT 新增自訂 MCP 伺服器

開啟 ChatGPT，從左側選擇 **外掛程式**，按右上角 **新增**，選擇 **新增自訂 MCP 伺服器**。

![圖 1　從外掛程式的新增選單進入新增自訂 MCP 伺服器](docs/images/01-add-server.png)

## 3. 設定 MCP Server 連線資訊

| 畫面欄位 | 本次實測設定 |
| --- | --- |
| 圖示、說明 | 選填，這次留空 |
| 名稱 | `LeaveRequest` |
| 連線 | 選 **伺服器 URL** |
| 伺服器 URL | 貼上步驟 1 取得的完整 HTTPS 網址 |
| 身分驗證 | **無需身分驗證**。本範例由伺服器檢查網址中的教學金鑰 |

閱讀風險提示，確認是自己啟動的伺服器後，勾選 **我已瞭解並希望繼續**，再按 **建立為外掛程式**。

![圖 2　填寫 LeaveRequest 的名稱、伺服器 URL 與身分驗證方式，確認後建立外掛](docs/images/02-settings.webp)

## 4. 連接 LeaveRequest

建立成功後，會看到有燈泡圖示的 LeaveRequest 卡片。按 **連接 LeaveRequest** 完成連線。

![圖 3　建立成功後按連接 LeaveRequest](docs/images/03-connect.webp)

連線後，確認 dot 可以使用這個外掛。伺服器提供三個工具 `get_current_date`、`get_leave_record_amount`、`leave_request`，以及一個事件 `leave.requested`。此時尚須告訴 dot 要監控哪個事件。

## 5. 在 dot 訂閱 leave.requested

從 ChatGPT 左側開啟 **dot**，貼上這次實測使用的提示詞。

```text
請透過 LeaveRequest 的 MCP Events 訂閱 leave.requested 事件，每當有人申請請假時，立即通知我請假者、起始日期及天數。不要使用定期輪詢。
```

![圖 4　dot 確認已建立並啟用 leave.requested 事件訂閱，沒有設定定期輪詢](docs/images/04-subscribe.webp)

等 dot 確認已建立並啟用訂閱，再檢查終端機 A 是否出現 `events/subscribe OK`。這代表伺服器已接受訂閱。下一步才會驗證通知是否真的送達。

## 6. 在另一個終端機模擬送出請假單

保持終端機 A 運行。在**同一個 Codespace** 另開終端機 B，於專案根目錄執行

```bash
bash submit.sh
```

![圖 5　終端機 B 執行 bash submit.sh，收到工具回傳的事件串流訊息](docs/images/05-submit.png)

[submit.sh](submit.sh) 透過 `tools/call` 呼叫 `leave_request`。圖中的 `\u8ACB\u5047` 是「請假」的 JSON Unicode 跳脫寫法。將回應中的文字解碼後會讀到以下內容。

> David 請假 2天，從 2027-01-08 開始，事由為 家庭旅遊，代理人 Eric

終端機 B 的 `event: message` 是這次工具呼叫的回應。要確認 Webhook 是否送達，請看終端機 A 的 `leave.requested → HTTP 200` 或其他 2xx 狀態碼，再回到 dot 查看。

## 7. 回到原本的 dot 對話，確認主動通知

送單後不需要再問 dot「有人請假嗎？」。這次實測，dot 在原本的對話中主動通知了三項資訊。

![圖 6　dot 收到請假通知，David 自 2027 年 1 月 8 日起請假兩天](docs/images/06-notification.webp)

| 請假者 | 起始日期 | 天數 |
| --- | --- | --- |
| David | 2027/01/08 | 2 天 |

**如此一來，dot 就可以由請假事件自動觸發，進行後續工作。** 這次實測完成的是通知。若要進一步查詢代理人或整理待簽核清單，需另外提供相應資料、工具與權限。通知本身不代表請假已核准。

## 8. 讓 dot 取消訂閱並驗證

在剛才的 dot 對話中貼上以下提示詞。這是延伸練習，前六張圖記錄到成功收到通知為止。

```text
請取消 LeaveRequest 的 leave.requested 事件訂閱，停止通知我新的請假申請，並確認取消結果。請保留 LeaveRequest 外掛與其他訂閱，不要改成定期輪詢。
```

1. 等 dot 回覆後，確認終端機 A 出現 `events/unsubscribe OK`。伺服器會依事件名稱、參數和回呼網址移除相符的訂閱。
2. 在終端機 B 再跑一次 `bash submit.sh`。工具仍應回傳請假成功。
3. 若這是唯一訂閱，終端機 A 不應再出現這次送單的 Webhook 傳送紀錄，原本的 dot 對話也不應收到這筆新通知。若其他對話仍有訂閱，它們可繼續收到通知。

要重新示範，回到步驟 5 再訂閱一次。若只關閉對話或停止伺服器，未到期的訂閱仍可能保存在磁碟上。

## 程式導讀

- [Program.cs](Program.cs) 在設定 `DEMO_KEY` 時啟動 HTTP 模式，沒有設定則沿用 stdio。請假成功時執行 `await LeaveEvents.Publish(請假者姓名, 請假起始日期, 天數);`。
- [LeaveEvents.cs](LeaveEvents.cs) 在 `initialize` 宣告支援事件，透過 `events/list` 說明可訂閱項目，再以 `events/subscribe` 和 `events/unsubscribe` 管理訂閱。這個範例監控所有成功送出的假單。
- [Webhook.cs](Webhook.cs) 驗證回呼端點、使用 HMAC 簽章並有限度重試。送到 dot 的事件資料只有以下三個欄位，未包含事由及代理人。

```json
{"employee":"David","start":"2027-01-08","days":2}
```

## 排錯與課後收尾

| 現象 | 檢查方式 |
| --- | --- |
| 直接貼到瀏覽器看到 403 | 瀏覽器使用 GET。本範例的 MCP 方法走 POST，請用外掛探索或下方指令測試。 |
| 外部連線出現 502 | 確認 A 仍在監聽 5188、轉送目的端為 HTTP、Codespace 沒有休眠。 |
| 有工具回應卻沒有通知 | 查看 A 是否有訂閱成功與 HTTP 2xx 紀錄。檢查是否在原訂閱對話、外掛是否需要重新掃描，以及主機能否對外連線至 HTTPS 443。 |

在終端機 B 檢查本機事件清單，預期可找到 `leave.requested`。這項檢查不會送出假單，也不代表外部連線已成功。

```bash
curl -sS "http://127.0.0.1:5188/mcp/$(cat ~/.leave-mcp-demo-key)" \
  -H 'Content-Type: application/json' \
  -H 'Accept: application/json, text/event-stream' \
  -d '{"jsonrpc":"2.0","id":1,"method":"events/list","params":{}}'
```

下課前先取消訂閱，再將 5188 改回 **Private**，於終端機 A 按 Ctrl+C，停止 Codespace。每次核定的訂閱最長 24 小時，可續訂。`cursor: null` 表示不支援歷史重播，休眠期間漏掉的事件不會自動補送。

[start.sh](start.sh) 會重用 `~/.leave-mcp-demo-key`。若網址曾公開，先關閉公開轉送、停止服務，再執行以下指令更換金鑰。重新開放 5188 後，請以新網址更新外掛連線並重新訂閱。

```bash
rm -f ~/.leave-mcp-demo-key
bash start.sh
```

本範例使用單機 JSON 儲存訂閱與未加密的簽署密鑰。正式系統應按使用者驗證身分與授權，保護密鑰並採用可靠的事件投遞機制。

[本機 PowerShell 測試](DEMO.md) · [OpenAI MCP 事件文件](https://developers.openai.com/zh-Hant/plugins/build/mcp-events)
