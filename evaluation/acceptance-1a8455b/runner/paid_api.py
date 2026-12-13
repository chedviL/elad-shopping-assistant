"""Paid cloud check: advisor turns on the deployed product through the public API only (anonymous, no secret).
    python paid_api.py --base https://... --plan <plan.json> --out out/paid
The plan is a JSON {"maxTurns": N, "conversations": [{"id":..., "turns": [...]}]}; maxTurns is a hard cap.
Records per turn: the public Turn JSON, wall time, HTTP status, Retry-After; nothing else is available from outside.
"""
from __future__ import annotations

import argparse
import json
import time
import uuid
from pathlib import Path

import httpx

UA = {"User-Agent": "elad-acceptance-eval/1.0 (anonymous external check)"}


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--base", required=True)
    ap.add_argument("--plan", required=True)
    ap.add_argument("--out", required=True)
    a = ap.parse_args()
    plan = json.loads(Path(a.plan).read_text(encoding="utf-8"))
    base, cap = a.base.rstrip("/"), int(plan["maxTurns"])
    out = Path(a.out)
    out.mkdir(parents=True, exist_ok=True)
    sent, records = 0, []
    t0 = time.perf_counter()
    first = httpx.get(f"{base}/health/live", headers=UA, timeout=60)
    records.append({"probe": "health/live first", "status": first.status_code, "ms": round((time.perf_counter() - t0) * 1000)})
    for conv in plan["conversations"]:
        client = httpx.Client(timeout=120.0, headers=UA)  # a new anonymous owner per conversation
        t = time.perf_counter()
        r = client.post(f"{base}/api/conversations")
        cid = r.json().get("id") if r.status_code == 201 else None
        records.append({"conversation": conv["id"], "create": r.status_code, "ms": round((time.perf_counter() - t) * 1000)})
        if not cid:
            continue
        for ti, text in enumerate(conv["turns"], start=1):
            if sent >= cap:
                break
            body = {"clientMessageId": f"g7cloud-{uuid.uuid4().hex[:20]}", "text": text}
            for attempt in range(3):
                t = time.perf_counter()
                r = client.post(f"{base}/api/conversations/{cid}/messages", json=body)
                ms = round((time.perf_counter() - t) * 1000)
                if r.status_code == 429:
                    time.sleep(float(r.headers.get("retry-after", "30")) + 1)
                    continue
                break
            sent += 1
            records.append({"conversation": conv["id"], "turn": ti, "text": text, "status": r.status_code, "ms": ms,
                            "turnJson": r.json() if r.headers.get("content-type", "").startswith("application/json") else r.text[:500]})
            print(conv["id"], ti, r.status_code, ms, flush=True)
            time.sleep(7)  # stay under 10 messages/min per owner and 120 requests/min per IP
        client.close()
    (out / "cloud-turns.json").write_text(json.dumps({"base": base, "turnsSent": sent, "records": records}, ensure_ascii=False, indent=1),
                                          encoding="utf-8")


if __name__ == "__main__":
    main()
