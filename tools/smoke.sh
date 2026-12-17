#!/usr/bin/env bash
# Smoke test for the HTTP surface of the service.
#
#   BASE=http://localhost:5170 KEY=secret ./tools/smoke.sh
#
# Checks routing, the API key gate and the static pages. Nothing here needs Cosmos DB or the
# outside world. The three endpoints that need storage ("GET /api/todo", "GET /api/todo.json",
# "POST /api/todo/{id}/complete") are expected to answer 200/400. Set EXPECT_TODO=skip when the
# instance runs without a Cosmos account; they are then skipped instead of failing.
#
# Every check prints "ok" or "FAIL" and the script exits non-zero when something is wrong.

set -uo pipefail

BASE="${BASE:-http://localhost:5170}"
KEY="${KEY:-}"
EXPECT_TODO="${EXPECT_TODO:-200}"
BODY="$(mktemp)"
trap 'rm -f "$BODY"' EXIT

pass=0
fail=0
header=""

# check <description> <expected-status> <method> <path> [json-body]
check() {
  local description="$1" expected="$2" method="$3" path="$4" body="${5:-}"
  local args=(-s -o "$BODY" -w '%{http_code}' -X "$method" "$BASE$path")

  if [[ -n "$body" ]]; then
    args+=(-H 'Content-Type: application/json' -d "$body")
  fi

  if [[ -n "$header" ]]; then
    args+=(-H "$header")
  fi

  local status
  status="$(curl "${args[@]}" 2>/dev/null || echo 000)"

  if [[ "$status" == "$expected" ]]; then
    printf 'ok   %-46s %s\n' "$description" "$status"
    pass=$((pass + 1))
  else
    printf 'FAIL %-46s %s (want %s)\n' "$description" "$status" "$expected"
    head -c 200 "$BODY" | sed 's/^/     /'
    printf '\n'
    fail=$((fail + 1))
  fi
}

without_key() { header=""; }

with_key() {
  if [[ -z "$KEY" ]]; then
    echo "KEY is empty: set KEY=... to run the authenticated checks"
    exit 2
  fi
  header="X-API-Key: $KEY"
}

echo "base: $BASE"
echo

echo "static pages"
without_key
check "GET /pages/todo/"        200 GET "/pages/todo/"
check "GET /pages/mikan/"       200 GET "/pages/mikan/"
check "GET /pages/todo/app.js"  200 GET "/pages/todo/app.js"
check "GET /pages/mikan/app.css" 200 GET "/pages/mikan/app.css"
# Unmatched paths are covered by the authorization fallback policy as well.
check "GET /unknown without key" 401 GET "/unknown"

echo
echo "the key is required"
without_key
check "GET /api/todo without key"               401 GET  "/api/todo"
check "GET /api/todo.json without key"         401 GET  "/api/todo.json"
check "GET /api/todo/123 without key"           401 GET  "/api/todo/123"
check "POST /api/todo/{id}/complete without key" 401 POST "/api/todo/123/complete" '{"date":"2026-10-28"}'
check "POST /api/mikan/addEpisode without key"  401 POST "/api/mikan/addEpisode" '{"episodeId":"abc"}'
check "POST /plain without key"                 401 POST "/plain"
check "POST forcerefresh without key"           401 POST "/api/AppConfigRefresh/forcerefresh"
header="X-API-Key: wrong"
check "GET /api/todo with a wrong key"          401 GET  "/api/todo"

echo
echo "the key is accepted"
with_key
check "POST /api/mikan empty id"                400 POST "/api/mikan/addEpisode" '{"episodeId":""}'
check "POST /api/mikan blank id"                400 POST "/api/mikan/addEpisode" '{"episodeId":"   "}'
check "GET /unknown with key"                   404 GET  "/unknown"
if [[ "$EXPECT_TODO" == "skip" ]]; then
  echo "skip the storage backed checks: EXPECT_TODO=skip"
else
  check "POST /api/todo/{id}/complete without a date" 400 POST "/api/todo/00000000000000000000000000000000/complete" '{}'
  check "GET /api/todo"                         200 GET  "/api/todo"
  check "GET /api/todo.json"                   200 GET  "/api/todo.json"
fi

echo
echo "the event grid callback stays open on purpose"
without_key
check "POST /api/AppConfigRefresh/refresh" 200 POST "/api/AppConfigRefresh/refresh" '[]'

echo
echo "passed $pass, failed $fail"
[[ "$fail" -eq 0 ]]
