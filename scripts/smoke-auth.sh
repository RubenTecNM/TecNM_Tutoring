#!/usr/bin/env bash
set -euo pipefail

# Smoke test de endpoints de salud y sesión (sin credenciales demo locales).
api_url="${API_URL:-http://localhost:6100}"
response_body="$(mktemp)"
trap 'rm -f "$response_body"' EXIT

expect_status() {
  local expected="$1"
  shift
  local actual
  actual="$(curl --insecure --silent --show-error --output "$response_body" --write-out '%{http_code}' "$@")"
  if [[ "$actual" != "$expected" ]]; then
    printf 'Esperado HTTP %s, recibido %s: %s\n' "$expected" "$actual" "$(<"$response_body")" >&2
    exit 1
  fi
}

expect_status 200 "$api_url/api/health"
expect_status 401 "$api_url/api/auth/me"
expect_status 204 --request POST "$api_url/api/auth/logout"

printf 'Smoke auth OK\n'
