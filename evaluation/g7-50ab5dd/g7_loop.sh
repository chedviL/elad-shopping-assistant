#!/usr/bin/env bash
# G7: run one pre-registered scenario file to completion across memory-guard host kills (resume per repeat).
#   bash evaluation/g7-50ab5dd/g7_loop.sh <scenarios file> <out dir> [attempts]
# One ledger for all G7 local runs (cap $7.00 of the approved $7.50; the rest is for the cloud check).
set -u
SRC=$1; OUT=$2; TRIES=${3:-6}
PY=../elad-shopping-assistant/ai-service/.venv/Scripts/python.exe
LEDGER=evaluation/g7-50ab5dd/ledger.json
CAP=7.00
mkdir -p "$OUT"
for i in $(seq 1 "$TRIES"); do
  IDS=$(PYTHONIOENCODING=utf-8 $PY evaluation/after-g6/resume.py "$OUT" regression "$SRC")
  if [ -z "$IDS" ]; then echo "[g7] $SRC complete"; exit 0; fi
  echo "[g7] attempt $i: $(echo "$IDS" | tr ',' '\n' | wc -l) scenarios left"
  if [ ! -f evaluation/live-runs/host/ready.json ] || [ -f evaluation/live-runs/host/stop ]; then
    rm -rf evaluation/live-runs/host
    START=$(wc -l < evaluation/live-runs-host.log 2>/dev/null || echo 0)
    (powershell -NoProfile -ExecutionPolicy Bypass -File evaluation/live/host.ps1 -RunDir evaluation/live-runs/host \
      -MaxMinutes 120 -SkipBuild -MinAvailableMB 400 -StartMinAvailableMB 850 >> evaluation/live-runs-host.log 2>&1 &)
    for w in $(seq 1 240); do
      [ -f evaluation/live-runs/host/ready.json ] && break
      if tail -n +$((START+1)) evaluation/live-runs-host.log | grep -qE "KILLING|refusing|host\] exit"; then echo "[g7] host failed to start"; break; fi
      sleep 5
    done
    [ -f evaluation/live-runs/host/ready.json ] || { sleep 60; continue; }
  fi
  MARK=$(wc -l < evaluation/live-runs-host.log)
  PYTHONIOENCODING=utf-8 timeout 5400 $PY evaluation/live/run_live.py --phase regression --scenarios "$SRC" --out "$OUT" \
    --ledger $LEDGER --cap $CAP --mode public --ids "$IDS" 2>&1 | tee -a evaluation/live-runs/g7.log | grep -E '"stop"|LEAK|Traceback'
  if tail -n +$((MARK+1)) evaluation/live-runs-host.log | grep -qE "KILLING|host\] exit"; then touch evaluation/live-runs/host/stop; fi
  if tail -3 evaluation/live-runs/g7.log | grep -q '"stop": "budget'; then echo "[g7] budget cap reached"; exit 3; fi
  sleep 20
done
IDS=$(PYTHONIOENCODING=utf-8 $PY evaluation/after-g6/resume.py "$OUT" regression "$SRC")
[ -z "$IDS" ] && echo "[g7] $SRC complete" || echo "[g7] $SRC INCOMPLETE: $IDS"
