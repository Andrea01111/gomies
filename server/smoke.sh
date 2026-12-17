#!/usr/bin/env bash
# Fumée du serveur : le lance, attend /health, crée un compte invité, lit son profil.
# Usage : server/smoke.sh   (utilisé par la CI ; port via GOMIES_SMOKE_PORT, défaut 5099)
set -euo pipefail
cd "$(dirname "$0")"
PORT="${GOMIES_SMOKE_PORT:-5099}"
URL="http://127.0.0.1:$PORT"
LOG="$(mktemp)"

dotnet build -c Release --nologo -v q
ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS="$URL" \
  dotnet run -c Release --no-build --no-launch-profile >"$LOG" 2>&1 &
PID=$!
trap 'kill $PID 2>/dev/null || true; wait $PID 2>/dev/null || true' EXIT

for _ in $(seq 1 60); do
  curl -fsS "$URL/health" >/dev/null 2>&1 && break
  if ! kill -0 $PID 2>/dev/null; then cat "$LOG"; echo "le serveur s'est arrêté"; exit 1; fi
  sleep 1
done
curl -fsS "$URL/health" | grep -q '"ok":true' || { cat "$LOG"; echo "/health ne répond pas"; exit 1; }

AUTH="$(curl -fsS -X POST "$URL/auth/guest" -H 'Content-Type: application/json' -d '{"deviceId":"ci-smoke-device"}')"
TOKEN="$(printf '%s' "$AUTH" | python3 -c 'import json,sys; print(json.load(sys.stdin)["session"]["token"])')"
[ -n "$TOKEN" ] || { echo "pas de jeton : $AUTH"; exit 1; }

ME="$(curl -fsS "$URL/me" -H "Authorization: Bearer $TOKEN")"
printf '%s' "$ME" | python3 -c 'import json,sys; p=json.load(sys.stdin); assert "trophies" in json.dumps(p), p'
[ "$(curl -s -o /dev/null -w '%{http_code}' "$URL/me")" = "401" ] || { echo "/me sans jeton devrait renvoyer 401"; exit 1; }

echo "OK : serveur (health, compte invité, profil, refus sans jeton)"
