"""Hard USD budget for the live evaluation, enforced at the HTTP transport (every attempt, every provider).

Why at the transport: the product's SDK clients retry by themselves (Anthropic max_retries, Gemini key pool), so a check
between turns or around `messages.create` would miss retries. Here EVERY HTTP attempt to a model provider:
  1. reserves its WORST-CASE cost before it is sent: input tokens bounded by request bytes / 2 (an over-estimate for
     Hebrew and JSON) at the highest input rate (cache write), plus the request's full max_tokens at the output rate;
  2. is refused (a synthetic HTTP 400 that no SDK retries, so it is not re-sent) when
     settled + reserved-in-flight + this reservation > the cap;
  3. is settled with the provider's reported usage, persisted at once to the ledger file (survives a crash and is
     shared by every phase: smoke, main and supplement all count against the same cap).
Both HTTP stacks the SDKs can use (httpx and httpx2, sync and async) are patched. Backstop: while no metered request is
in flight, resolving a provider host name is refused, so a call through any unpatched path fails closed.
No key value is ever read, logged or stored here.
"""

from __future__ import annotations

import json
import os
import socket
import threading
import time
from datetime import UTC, datetime
from pathlib import Path
from typing import Any

PROVIDER_HOSTS = {"api.anthropic.com": "anthropic", "generativelanguage.googleapis.com": "gemini"}
# USD per million tokens: input, output, cache read, cache write (5-minute). Same values as the product's
# app/chat/costs.py, checked against the current list price on the run day.
ANTHROPIC_PRICES = {"claude-sonnet-5-5": (2.00, 10.00, 0.10, 2.50)}
# Gemini query embeddings: no usage is reported for embedContent; settled at a deliberately high upper bound.
GEMINI_UPPER_PER_MTOK = 1.00
UNKNOWN_MODEL_RESERVE_USD = 0.50  # an unexpected model is reserved generously (and recorded)


class Ledger:
    def __init__(self, path: Path, cap_usd: float) -> None:
        self.path, self.cap = path, cap_usd
        self._lock = threading.Lock()
        data = json.loads(path.read_text(encoding="utf-8")) if path.exists() else {"capUsd": cap_usd, "entries": []}
        if data.get("capUsd") != cap_usd:
            raise SystemExit(f"ledger cap {data.get('capUsd')} != requested cap {cap_usd}")
        self.entries: list[dict[str, Any]] = data["entries"]
        self.settled = sum(e["costUsd"] for e in self.entries)
        self.reserved = 0.0
        self.in_flight = 0
        self.refused = 0
        self.phase = "unset"
        self.phase_cap: float | None = None
        self.phase_start_spent = self.settled
        self.consecutive_errors = 0
        self.calls_this_turn: list[dict[str, Any]] = []

    # ------------------------------------------------------------------ phase

    def start_phase(self, name: str, phase_cap: float | None) -> None:
        self.phase, self.phase_cap, self.phase_start_spent = name, phase_cap, self.settled

    @property
    def phase_spent(self) -> float:
        return self.settled - self.phase_start_spent

    def headroom(self) -> float:
        total = self.cap - self.settled - self.reserved
        if self.phase_cap is not None:
            total = min(total, self.phase_cap - self.phase_spent - self.reserved)
        return total

    # ------------------------------------------------------------------ reserve / settle

    def reserve(self, amount: float) -> bool:
        with self._lock:
            if amount > self.headroom():
                self.refused += 1
                return False
            self.reserved += amount
            self.in_flight += 1
            return True

    def settle(self, reserved: float, entry: dict[str, Any]) -> None:
        with self._lock:
            self.reserved -= reserved
            self.in_flight -= 1
            self.settled += entry["costUsd"]
            entry |= {"phase": self.phase, "at": datetime.now(UTC).isoformat(timespec="milliseconds"),
                      "settledTotalUsd": round(self.settled, 6)}
            self.entries.append(entry)
            self.calls_this_turn.append(entry)
            ok = entry.get("httpStatus") == 200
            self.consecutive_errors = 0 if ok else self.consecutive_errors + 1
            self._write()

    def _write(self) -> None:
        tmp = self.path.with_suffix(".tmp")
        tmp.write_text(json.dumps({"capUsd": self.cap, "settledUsd": round(self.settled, 6), "entries": self.entries},
                                  ensure_ascii=False, indent=0), encoding="utf-8")
        os.replace(tmp, self.path)


LEDGER: Ledger | None = None


def _estimate(provider: str, body: bytes) -> tuple[float, str | None]:
    if provider == "gemini":
        return max(len(body) / 2, 1) * GEMINI_UPPER_PER_MTOK / 1e6, None
    try:
        payload = json.loads(body or b"{}")
    except ValueError:
        return UNKNOWN_MODEL_RESERVE_USD, None
    model = payload.get("model")
    prices = ANTHROPIC_PRICES.get(model or "")
    if prices is None:
        return UNKNOWN_MODEL_RESERVE_USD, model
    price_in, price_out, _, price_write = prices
    max_out = int(payload.get("max_tokens") or 16000)
    return (len(body) / 2 * max(price_in, price_write) + max_out * price_out) / 1e6, model


def _actual(provider: str, model: str | None, status: int, content: bytes, reserved: float) -> dict[str, Any]:
    if status != 200:
        # rejected / failed attempts are not billed by the providers; keep the provider's error type and message
        try:
            err = (json.loads(content).get("error") or {})
            detail = {"errorType": err.get("type") or err.get("status"), "errorMessage": str(err.get("message", ""))[:300]}
        except (ValueError, AttributeError):
            detail = {"errorMessage": content[:200].decode("utf-8", "replace")}
        return {"costUsd": 0.0, "usage": None, **detail}
    if provider == "gemini":
        return {"costUsd": reserved, "usage": None, "note": "embedding settled at the upper bound (no usage reported)"}
    try:
        usage = json.loads(content).get("usage") or {}
    except ValueError:
        return {"costUsd": reserved, "usage": None, "note": "unparsable body: settled at the reservation"}
    prices = ANTHROPIC_PRICES.get(model or "")
    if prices is None:
        return {"costUsd": reserved, "usage": usage, "note": f"unknown model {model}: settled at the reservation"}
    price_in, price_out, price_read, price_write = prices
    inp, out = usage.get("input_tokens") or 0, usage.get("output_tokens") or 0
    read, write = usage.get("cache_read_input_tokens") or 0, usage.get("cache_creation_input_tokens") or 0
    cost = (inp * price_in + out * price_out + read * price_read + write * price_write) / 1e6
    return {"costUsd": round(cost, 6), "usage": {"input": inp, "output": out, "cacheRead": read, "cacheWrite": write}}


def _patch(mod: Any) -> None:
    async_orig = mod.AsyncHTTPTransport.handle_async_request
    sync_orig = mod.HTTPTransport.handle_request

    def refuse(request: Any) -> Any:
        return mod.Response(400, request=request, json={"type": "error", "error": {
            "type": "invalid_request_error", "message": "evaluation budget cap reached (request not sent)"}})

    def rebuild(resp: Any, content: bytes, request: Any) -> Any:
        headers = [(k, v) for k, v in resp.headers.raw
                   if k.lower() not in (b"content-encoding", b"content-length", b"transfer-encoding")]
        return mod.Response(resp.status_code, headers=headers, content=content, request=request)

    def entry(provider: str, model: str | None, path: str, status: int | None, ms: float, actual: dict) -> dict:
        return {"provider": provider, "model": model, "path": path, "httpStatus": status, "ms": round(ms, 1), **actual}

    async def handle_async(self: Any, request: Any) -> Any:
        provider = PROVIDER_HOSTS.get(request.url.host)
        if provider is None:
            return await async_orig(self, request)
        body = await request.aread()
        worst, model = _estimate(provider, body)
        if LEDGER is None or not LEDGER.reserve(worst):
            return refuse(request)
        started = time.perf_counter()
        try:
            resp = await async_orig(self, request)
            content = await resp.aread()
        except BaseException as ex:
            LEDGER.settle(worst, entry(provider, model, request.url.path, None, (time.perf_counter() - started) * 1000,
                                       {"costUsd": 0.0, "usage": None, "error": type(ex).__name__}))
            raise
        LEDGER.settle(worst, entry(provider, model, request.url.path, resp.status_code,
                                   (time.perf_counter() - started) * 1000,
                                   _actual(provider, model, resp.status_code, content, worst)))
        return rebuild(resp, content, request)

    def handle_sync(self: Any, request: Any) -> Any:
        provider = PROVIDER_HOSTS.get(request.url.host)
        if provider is None:
            return sync_orig(self, request)
        body = request.read()
        worst, model = _estimate(provider, body)
        if LEDGER is None or not LEDGER.reserve(worst):
            return refuse(request)
        started = time.perf_counter()
        try:
            resp = sync_orig(self, request)
            content = resp.read()
        except BaseException as ex:
            LEDGER.settle(worst, entry(provider, model, request.url.path, None, (time.perf_counter() - started) * 1000,
                                       {"costUsd": 0.0, "usage": None, "error": type(ex).__name__}))
            raise
        LEDGER.settle(worst, entry(provider, model, request.url.path, resp.status_code,
                                   (time.perf_counter() - started) * 1000,
                                   _actual(provider, model, resp.status_code, content, worst)))
        return rebuild(resp, content, request)

    mod.AsyncHTTPTransport.handle_async_request = handle_async
    mod.HTTPTransport.handle_request = handle_sync


def install(ledger_path: Path, cap_usd: float) -> Ledger:
    global LEDGER
    LEDGER = Ledger(ledger_path, cap_usd)
    import httpx
    import httpx2

    _patch(httpx)
    _patch(httpx2)

    real_getaddrinfo = socket.getaddrinfo

    def guarded_getaddrinfo(host: Any, *args: Any, **kwargs: Any) -> Any:
        name = host.decode() if isinstance(host, bytes) else str(host)
        if name in PROVIDER_HOSTS and (LEDGER is None or LEDGER.in_flight == 0):
            raise OSError(f"unmetered call to {name} blocked by the evaluation budget meter")
        return real_getaddrinfo(host, *args, **kwargs)

    socket.getaddrinfo = guarded_getaddrinfo
    return LEDGER
