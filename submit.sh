#!/usr/bin/env bash
set -euo pipefail
curl --fail-with-body -sS "http://127.0.0.1:5188/mcp/$(cat "$HOME/.leave-mcp-demo-key")" \
  -H 'Content-Type: application/json' \
  -H 'Accept: application/json, text/event-stream' \
  -H 'MCP-Protocol-Version: 2025-06-18' \
  --data-binary @- <<'JSON'
{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"leave_request","arguments":{"請假者姓名":"David","請假起始日期":"2027-01-08","天數":2,"請假事由":"家庭旅遊","代理人":"Eric"}}}
JSON
