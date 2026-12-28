#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
umask 077
keyfile="$HOME/.leave-mcp-demo-key"
if [[ ! -s "$keyfile" ]]; then
  tr -d '-' < /proc/sys/kernel/random/uuid > "$keyfile"
fi
export DEMO_KEY="$(cat "$keyfile")"
dotnet build --nologo
if [[ -n "${CODESPACE_NAME:-}" ]]; then
  echo "Keep this URL private. Set port 5188 visibility to Public for dot."
  echo "https://${CODESPACE_NAME}-5188.${GITHUB_CODESPACES_PORT_FORWARDING_DOMAIN:-app.github.dev}/mcp/$DEMO_KEY"
fi
exec dotnet run --no-build --no-launch-profile -- --urls http://0.0.0.0:5188
