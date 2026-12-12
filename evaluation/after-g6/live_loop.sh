#!/usr/bin/env bash
# Runs one live phase to completion across memory-guard host kills: start host -> wait ready -> run the remaining
# scenarios -> stop host; at most $3 attempts. Usage (from the eval worktree root):
#   bash evaluation/after-g6/live_loop.sh <phase> <scenarios file> [attempts]
set -u
PHASE=$1; SRC=$2; TRIES=${3:-4}
RUN=$(cat evaluation/live-runs/current)
PY=../elad-shopping-assistant/ai-service/.venv/Scripts/python.exe
LEDGER=evaluation/after-g6/live/ledger.json
for i in $(seq 1 "$TRIES"); do
  IDS=$(PYTHONIOENCODING=utf-8 $PY evaluation/after-g6/resume.py "$RUN" "$PHASE" "$SRC")
  if [ -z "$IDS" ]; then echo "[loop] $PHASE complete"; exit 0; fi
  echo "[loop] attempt $i: $(echo "$IDS" | tr ',' '\n' | wc -l) scenarios left"
  if [ ! -f evaluation/live-runs/host/ready.json ] || [ -f evaluation/live-runs/host/stop ]; then
    rm -rf evaluation/live-runs/host
    START=$(wc -l < evaluation/live-runs-host.log 2>/dev/null || echo 0)
    (powershell -NoProfile -ExecutionPolicy Bypass -File evaluation/live/host.ps1 -RunDir evaluation/live-runs/host \
      -MaxMinutes 150 -SkipBuild -MinAvailableMB 400 -StartMinAvailableMB 850 >> evaluation/live-runs-host.log 2>&1 &)
    for w in $(seq 1 240); do
      [ -f evaluation/live-runs/host/ready.json ] && break
      if tail -n +$((START+1)) evaluation/live-runs-host.log | grep -qE "KILLING|refusing|host\] exit"; then echo "[loop] host failed to start"; break; fi
      sleep 5
    done
    [ -f evaluation/live-runs/host/ready.json ] || { sleep 60; continue; }
  fi
  MARK=$(wc -l < evaluation/live-runs-host.log)
  PYTHONIOENCODING=utf-8 timeout 3300 $PY evaluation/live/run_live.py --phase "$PHASE" --out "$RUN" --ledger $LEDGER \
    --mode public --ids "$IDS" 2>&1 | tee -a "evaluation/live-runs/g6-$PHASE.log" | grep -E '"stop"|LEAK|Traceback'
  # a dead host leaves ready.json behind: mark it so the next attempt restarts it
  if tail -n +$((MARK+1)) evaluation/live-runs-host.log | grep -qE "KILLING|host\] exit"; then touch evaluation/live-runs/host/stop; fi
  sleep 20
done
IDS=$(PYTHONIOENCODING=utf-8 $PY evaluation/after-g6/resume.py "$RUN" "$PHASE" "$SRC")
[ -z "$IDS" ] && echo "[loop] $PHASE complete" || echo "[loop] $PHASE INCOMPLETE: $IDS"
