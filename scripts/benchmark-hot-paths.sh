#!/usr/bin/env bash
set -euo pipefail

# DeepPace Hot-Path Benchmark Script
# Measures:
# 1. Frontend production build bundle footprint (JS, CSS, WASM, server chunks)
# 2. Optional live HTTP latency (p50/p95/avg) when API_BASE_URL is reachable
# 3. Optional Docker container RSS memory snapshot when containers are running

API_BASE_URL="${API_BASE_URL:-http://localhost:5000}"
AUTH_TOKEN="${AUTH_TOKEN:-}"
ITERATIONS="${ITERATIONS:-25}"

echo "=== DeepPace Hot-Path Benchmark ($(date -Iseconds)) ==="

if [ -d "frontend/.output/public/_nuxt" ]; then
  echo ""
  echo "[1] Frontend Bundle Footprint"
  du -sh frontend/.output frontend/.output/public frontend/.output/server
  find frontend/.output/public/_nuxt -name '*.js' -exec stat -c%s {} + | awk '{s+=$1; c++} END {printf "  JS total:   %d files, %.2f MB\n", c, s/1048576}'
  find frontend/.output/public/_nuxt -name '*.css' -exec stat -c%s {} + | awk '{s+=$1; c++} END {printf "  CSS total:  %d files, %.2f MB\n", c, s/1048576}'
  find frontend/.output/public/_nuxt -name '*.wasm' -exec stat -c%s {} + | awk '{s+=$1; c++} END {printf "  WASM total: %d files, %.2f MB\n", c, s/1048576}'
  echo "  Top 10 largest JS chunks:"
  ls -lhS frontend/.output/public/_nuxt/*.js 2>/dev/null | awk 'NR<=10 {printf "    %6s  %s\n", $5, $9}'
else
  echo "[1] Frontend Bundle Footprint: frontend/.output not found (run npm run build first)"
fi

measure_endpoint() {
  local label="$1"
  local url="$2"
  local auth_header="${3:-}"
  local tmp
  tmp=$(mktemp)
  trap 'rm -f "$tmp"' RETURN

  for _ in $(seq 1 "$ITERATIONS"); do
    if [ -n "$auth_header" ]; then
      curl -sS -o /dev/null -H "Authorization: Bearer $auth_header" -H "Accept-Encoding: br, gzip" -w "%{time_total}\n" "$url" >> "$tmp"
    else
      curl -sS -o /dev/null -H "Accept-Encoding: br, gzip" -w "%{time_total}\n" "$url" >> "$tmp"
    fi
  done

  sort -n "$tmp" | awk -v label="$label" '
    { a[NR]=$1*1000; sum+=$1*1000 }
    END {
      p50=a[int((NR+1)*0.5)];
      p95=a[int(NR*0.95 + 0.99)];
      printf "  %-34s avg=%6.2fms  p50=%6.2fms  p95=%6.2fms  (n=%d)\n", label, sum/NR, p50, p95, NR
    }'
}

echo ""
echo "[2] Live HTTP Latency ($API_BASE_URL, n=$ITERATIONS)"
if curl -sf --max-time 2 "${API_BASE_URL}/health" >/dev/null 2>&1; then
  measure_endpoint "GET /health" "${API_BASE_URL}/health"
  measure_endpoint "GET /api/v1/catalog/categories" "${API_BASE_URL}/api/v1/catalog/categories"
  measure_endpoint "GET /api/v1/catalog/documents" "${API_BASE_URL}/api/v1/catalog/documents"
  if [ -n "$AUTH_TOKEN" ]; then
    measure_endpoint "GET /api/v1/daily/today" "${API_BASE_URL}/api/v1/daily/today" "$AUTH_TOKEN"
    measure_endpoint "GET /api/v1/graph" "${API_BASE_URL}/api/v1/graph" "$AUTH_TOKEN"
    measure_endpoint "GET /api/v1/library/books" "${API_BASE_URL}/api/v1/library/books" "$AUTH_TOKEN"
    measure_endpoint "GET /api/v1/insights" "${API_BASE_URL}/api/v1/insights" "$AUTH_TOKEN"
  else
    echo "  (Set AUTH_TOKEN to benchmark authenticated routes)"
  fi
else
  echo "  Backend not reachable at ${API_BASE_URL}; skipping live HTTP benchmark."
fi

echo ""
echo "[3] Container Memory Snapshot"
if command -v docker >/dev/null 2>&1 && docker ps -q >/dev/null 2>&1 && [ -n "$(docker ps -q)" ]; then
  docker stats --no-stream --format "  {{.Name}}: {{.MemUsage}} ({{.CPUPerc}})"
else
  echo "  No running Docker containers detected."
fi
