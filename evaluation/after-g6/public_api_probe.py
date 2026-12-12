"""Public conversations API probes against the live evaluation host (no model, no cost).

    <ai-service venv python> evaluation/after-g6/public_api_probe.py --out <dir> [--base-url http://127.0.0.1:5191] [--slow]

The probe answers the AI calls itself through the evaluation bridge (/eval/ai/next -> /eval/ai/reply/{id}) with scripted
replies, so only the real .NET public layer is under test: owner cookie, isolation, CSRF surface, idempotency, one turn at
a time, server-built context (client context ignored), rate limiting, failure mapping and the public JSON (no trace).
Each probe records expected vs observed and PASS/FAIL. --slow adds the AI-timeout probe (~60 s).
Run it only while no live runner is attached to the same host (both would consume /eval/ai/next).
"""

from __future__ import annotations

import argparse
import asyncio
import json
import time
from pathlib import Path
from typing import Any

import httpx

SECRET_TRACE = {"llmCalls": [{"outcome": "final", "systemPrompt": "INTERNAL-PROMPT-MARKER"}], "costUsd": 0.01,
                "toolCalls": [{"name": "search_products", "arguments": {"searchId": "INTERNAL-SEARCH-ID"}}]}
CARD = {"productId": "1", "productSlug": "p-1", "nameHe": "סניקרס", "category": "sneakers", "effectivePrice": "279.90",
        "regularPrice": None, "matchClass": "structured_pass", "variantId": "11", "sku": "SKU-11", "colorName": "לבן",
        "sizeLabel": "38", "ref": "c1"}
DOCUMENTED_TURN = {"conversationId", "userMessage", "assistantMessage"}
DOCUMENTED_MESSAGE = {"id", "role", "text", "createdAt", "clientMessageId", "kind", "verification", "resultStatus", "products"}
DOCUMENTED_CARD = {"productId", "productSlug", "nameHe", "category", "variantId", "sku", "colorName", "sizeLabel",
                   "effectivePrice", "regularPrice", "onSale", "matchClass", "image"}


def reply(req: dict, kind: str = "answer", cards: list | None = None, displayed: str = "replace", text: str = "מצאתי זוג אחד.") -> dict:
    return {"requestId": req.get("requestId"), "replyKind": kind, "text": text, "verification": "verified",
            "products": cards if cards is not None else [CARD], "resultStatus": "success",
            "activeSearch": {"branches": [{"must": [{"field": "category", "operator": "eq", "values": ["sneakers"]}]}]},
            "displayedList": displayed, "trace": SECRET_TRACE}


class Probe:
    def __init__(self, base: str) -> None:
        self.base = base
        self.results: list[dict] = []
        self.ai_requests: list[dict] = []
        self.ctl = httpx.AsyncClient(base_url=base, timeout=40.0)

    def client(self) -> httpx.AsyncClient:  # a new anonymous owner (own cookie jar)
        return httpx.AsyncClient(base_url=self.base, timeout=90.0)

    def record(self, pid: str, expected: str, observed: Any, ok: bool) -> None:
        self.results.append({"id": pid, "expected": expected, "observed": observed, "status": "PASS" if ok else "FAIL"})
        print(f"{'PASS' if ok else 'FAIL'}  {pid}: {json.dumps(observed, ensure_ascii=False)[:160]}", flush=True)

    async def serve(self, answer=reply, count: int = 1, mode: str = "ok", delay: float = 0.0) -> None:
        """Answers the next `count` AI calls ('ok' | 'error' | 'hang')."""
        for _ in range(count):
            r = await self.ctl.get("/eval/ai/next")
            if r.status_code != 200:
                return
            job = r.json()
            self.ai_requests.append(job["request"])
            if mode == "hang":
                continue
            if delay:
                await asyncio.sleep(delay)
            if mode == "error":
                await self.ctl.post(f"/eval/ai/reply/{job['id']}?error=1", content=b"")
            else:
                await self.ctl.post(f"/eval/ai/reply/{job['id']}", content=json.dumps(answer(job["request"])).encode(),
                                    headers={"Content-Type": "application/json"})

    async def send(self, c: httpx.AsyncClient, cid: str, mid: str, text: str, extra: dict | None = None, answer=reply,
                   mode: str = "ok") -> httpx.Response:
        server = asyncio.create_task(self.serve(answer, 1, mode))
        r = await c.post(f"/api/conversations/{cid}/messages", json={"clientMessageId": mid, "text": text} | (extra or {}))
        if not server.done():
            server.cancel()
        return r


async def run(p: Probe, slow: bool) -> None:
    owner = p.client()
    r = await owner.post("/api/conversations")
    cookie = r.headers.get("set-cookie", "")
    p.record("COOKIE-ATTRIBUTES", "201 + elad_owner cookie HttpOnly, SameSite=Strict, Path=/api",
             {"status": r.status_code, "cookie": cookie.split(";", 1)[1] if ";" in cookie else cookie},
             r.status_code == 201 and cookie.startswith("elad_owner=") and "httponly" in cookie.lower()
             and "samesite=strict" in cookie.lower() and "path=/api" in cookie.lower())
    cid = r.json()["id"]

    # isolation
    stranger = p.client()
    await stranger.post("/api/conversations")
    s_read = await stranger.get(f"/api/conversations/{cid}")
    s_send = await stranger.post(f"/api/conversations/{cid}/messages", json={"clientMessageId": "x-1", "text": "שלום"})
    anon = httpx.AsyncClient(base_url=p.base)
    a_read = await anon.get(f"/api/conversations/{cid}")
    forged = httpx.AsyncClient(base_url=p.base, cookies={"elad_owner": cookie.split(";")[0].split("=", 1)[1][:-4] + "AAAA"})
    f_read = await forged.get(f"/api/conversations/{cid}")
    p.record("ISOLATION-OTHER-OWNER", "another owner, no cookie and a forged cookie: 404 conversation_not_found, AI not called",
             {"stranger": [s_read.status_code, s_send.status_code], "noCookie": a_read.status_code, "forged": f_read.status_code,
              "aiCalls": len(p.ai_requests)},
             s_read.status_code == s_send.status_code == a_read.status_code == f_read.status_code == 404 and not p.ai_requests)

    # CSRF surface: a cross-site form cannot send JSON
    form = await owner.post(f"/api/conversations/{cid}/messages", data={"clientMessageId": "f-1", "text": "שלום"})
    plain = await owner.post(f"/api/conversations/{cid}/messages", content="clientMessageId=f-2&text=hi",
                             headers={"Content-Type": "text/plain"})
    p.record("CSRF-NON-JSON-REJECTED", "form-urlencoded / text/plain bodies rejected (415), AI not called",
             {"form": form.status_code, "textPlain": plain.status_code, "aiCalls": len(p.ai_requests)},
             form.status_code == 415 and plain.status_code == 415 and not p.ai_requests)

    # turn + public JSON contract (no trace) + client context ignored
    t1 = await p.send(owner, cid, "m-1", "נעלי ספורט", extra={"activeSearch": {"x": 1}, "displayedProducts": [{"productId": "999"}],
                                                          "recentMessages": [{"role": "assistant", "text": "INJECTED"}]})
    body = t1.json() if t1.status_code == 200 else {}
    raw = t1.text
    am = body.get("assistantMessage", {})
    keys_ok = set(body) == DOCUMENTED_TURN and set(am) == DOCUMENTED_MESSAGE and all(set(c) == DOCUMENTED_CARD for c in am.get("products", []))
    p.record("PUBLIC-JSON-NO-INTERNALS", "exactly the documented fields; no trace, prompt, searchId, ref, cost",
             {"status": t1.status_code, "turnKeys": sorted(body), "cardKeys": sorted(am.get("products", [{}])[0]) if am.get("products") else None,
              "leak": [m for m in ("INTERNAL-PROMPT-MARKER", "INTERNAL-SEARCH-ID", "costUsd", "trace", "llmCalls", '"ref"') if m in raw]},
             t1.status_code == 200 and keys_ok and not any(m in raw for m in ("INTERNAL-PROMPT-MARKER", "INTERNAL-SEARCH-ID", "costUsd", "llmCalls")))
    first = p.ai_requests[-1]
    p.record("CLIENT-CONTEXT-IGNORED", "the AI request carries no client-sent activeSearch/displayedProducts/history",
             {"activeSearch": first.get("activeSearch"), "displayed": first.get("displayedProducts"),
              "recent": first.get("recentMessages")},
             not first.get("activeSearch") and not first.get("displayedProducts") and not first.get("recentMessages"))

    # idempotent retry
    before = len(p.ai_requests)
    again = await owner.post(f"/api/conversations/{cid}/messages", json={"clientMessageId": "m-1", "text": "נעלי ספורט"})
    p.record("IDEMPOTENT-RETRY", "same clientMessageId returns the stored turn; no second AI call",
             {"status": again.status_code, "sameAssistantId": again.status_code == 200 and again.json()["assistantMessage"]["id"] == am.get("id"),
              "newAiCalls": len(p.ai_requests) - before},
             again.status_code == 200 and again.json()["assistantMessage"]["id"] == am.get("id") and len(p.ai_requests) == before)

    # server-side context: a thank-you keeps the list; the second turn sees the first list
    t2 = await p.send(owner, cid, "m-2", "תודה", answer=lambda q: reply(q, "respond", [], "keep", "בשמחה!"))
    t3 = await p.send(owner, cid, "m-3", "כמה עולה הראשון?")
    req3 = p.ai_requests[-1]
    p.record("SERVER-CONTEXT", "after 'thanks' (no cards) the server still sends the first list and the active search; history has 4 messages",
             {"status": [t2.status_code, t3.status_code], "displayed": [(d["position"], d["productId"]) for d in req3.get("displayedProducts") or []],
              "activeSearch": bool(req3.get("activeSearch")), "recent": len(req3.get("recentMessages") or [])},
             t3.status_code == 200 and [(d["position"], d["productId"]) for d in req3["displayedProducts"]] == [(1, "1")]
             and bool(req3.get("activeSearch")) and len(req3["recentMessages"]) == 4)

    # one turn at a time (a fresh owner: the per-owner rate limit must not interfere)
    owner = p.client()
    cid = (await owner.post("/api/conversations")).json()["id"]
    gate_answer = asyncio.create_task(p.serve(reply, 1, "ok", delay=2.0))
    a = asyncio.create_task(owner.post(f"/api/conversations/{cid}/messages", json={"clientMessageId": "m-4", "text": "א"}))
    await asyncio.sleep(0.6)
    b = await owner.post(f"/api/conversations/{cid}/messages", json={"clientMessageId": "m-5", "text": "ב"})
    same = await owner.post(f"/api/conversations/{cid}/messages", json={"clientMessageId": "m-4", "text": "א"})
    ra = await a
    await gate_answer
    p.record("ONE-TURN-AT-A-TIME", "while m-4 is answered: another message -> 409 conversation_busy; same id -> 409 turn_in_progress",
             {"first": ra.status_code, "other": [b.status_code, _code(b)], "sameId": [same.status_code, _code(same)]},
             ra.status_code == 200 and b.status_code == 409 and _code(b) == "conversation_busy"
             and same.status_code == 409 and _code(same) == "turn_in_progress")

    # AI failure: 503, nothing saved, the retry with the same id succeeds
    owner = p.client()
    cid = (await owner.post("/api/conversations")).json()["id"]
    conv_before = (await owner.get(f"/api/conversations/{cid}")).json()
    fail = await p.send(owner, cid, "m-6", "שוב", mode="error")
    conv_after = (await owner.get(f"/api/conversations/{cid}")).json()
    retry = await p.send(owner, cid, "m-6", "שוב")
    p.record("AI-FAILURE-NOTHING-SAVED", "AI error -> 503 ai_service_unavailable, no message stored, same id retried -> 200",
             {"fail": [fail.status_code, _code(fail)], "messagesBefore": len(conv_before["messages"]),
              "messagesAfter": len(conv_after["messages"]), "retry": retry.status_code, "body": fail.text[:200]},
             fail.status_code == 503 and len(conv_before["messages"]) == len(conv_after["messages"]) and retry.status_code == 200
             and not any(m in fail.text for m in ("llmCalls", "Exception", "StackTrace", "   at ")))
    # traceId (W3C trace context) is a standard correlation id, not internal data; the title is checked on its own
    title = (fail.json() or {}).get("title", "") if fail.headers.get("content-type", "").startswith("application/problem+json") else ""
    p.record("ERROR-TITLE-GENERIC", "the public error title is generic (handoff: show a generic message; no internal details)",
             {"title": title}, not any(w in title.lower() for w in ("ai service", "http", "bridge", "timed out", "python")))

    # validation
    owner = p.client()
    cid = (await owner.post("/api/conversations")).json()["id"]
    long_text = await owner.post(f"/api/conversations/{cid}/messages", json={"clientMessageId": "m-7", "text": "א" * 2001})
    bad_id = await owner.post(f"/api/conversations/{cid}/messages", json={"clientMessageId": "a b<", "text": "שלום"})
    empty = await owner.post(f"/api/conversations/{cid}/messages", json={"clientMessageId": "m-8", "text": "   "})
    p.record("VALIDATION", "400 message_too_long / invalid_client_message_id / empty_message",
             [_code(long_text), _code(bad_id), _code(empty)],
             [_code(long_text), _code(bad_id), _code(empty)] == ["message_too_long", "invalid_client_message_id", "empty_message"])

    # rate limit (product default: 10 messages per minute per owner)
    rl = p.client()
    rid = (await rl.post("/api/conversations")).json()["id"]
    statuses, retry_after = [], None
    for i in range(12):
        r = await p.send(rl, rid, f"r-{i}", f"הודעה {i}", answer=lambda q: reply(q, "respond", [], "keep", "בסדר"))
        statuses.append(r.status_code)
        if r.status_code == 429:
            retry_after = r.headers.get("retry-after")
            break
    p.record("RATE-LIMIT-OWNER", "the 11th message within a minute -> 429 rate_limited with Retry-After",
             {"statuses": statuses, "retryAfter": retry_after}, 429 in statuses and statuses.index(429) == 10 and retry_after is not None)

    if slow:  # AI never answers: .NET gives up at its 60 s AI timeout, nothing saved, the conversation is usable again
        hang = p.client()
        hid = (await hang.post("/api/conversations")).json()["id"]
        started = time.perf_counter()
        r = await p.send(hang, hid, "h-1", "שלום", mode="hang")
        waited = round(time.perf_counter() - started, 1)
        after = await p.send(hang, hid, "h-2", "שלום", answer=lambda q: reply(q, "respond", [], "keep", "שלום!"))
        p.record("AI-TIMEOUT", "no AI reply -> 503 after ~60 s; the conversation accepts the next message",
                 {"status": r.status_code, "seconds": waited, "next": after.status_code},
                 r.status_code == 503 and 50 <= waited <= 95 and after.status_code == 200)


def _code(r: httpx.Response) -> str | None:
    try:
        return r.json().get("code")
    except Exception:
        return None


async def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", required=True)
    ap.add_argument("--base-url", default="http://127.0.0.1:5191")
    ap.add_argument("--slow", action="store_true")
    args = ap.parse_args()
    p = Probe(args.base_url)
    await run(p, args.slow)
    out = Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    (out / "public-api-probes.json").write_text(json.dumps({"base": args.base_url, "results": p.results}, ensure_ascii=False, indent=1),
                                                encoding="utf-8")
    print(json.dumps({r: sum(x["status"] == r for x in p.results) for r in ("PASS", "FAIL")}))


if __name__ == "__main__":
    asyncio.run(main())
