"""Free acceptance checks of the deployed product (no AI call is ever made here).

Runs on an external runner (GitHub Actions) as an anonymous visitor: no secret, no cookie of the owner, no internal token.
    python free_checks.py --base https://... --out out/free
Never sends a valid advisor message: only validation errors (rejected before the turn starts) and non-message routes.
"""
from __future__ import annotations

import argparse
import json
import time
import uuid
from pathlib import Path

import httpx

UA = {"User-Agent": "elad-acceptance-eval/1.0 (anonymous external check)"}


def timed(client: httpx.Client, method: str, url: str, **kw) -> tuple[httpx.Response | None, float, str | None]:
    t = time.perf_counter()
    try:
        r = client.request(method, url, **kw)
        return r, round((time.perf_counter() - t) * 1000, 1), None
    except Exception as ex:  # recorded, never raised
        return None, round((time.perf_counter() - t) * 1000, 1), f"{type(ex).__name__}: {ex}"


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--base", required=True)
    ap.add_argument("--out", required=True)
    a = ap.parse_args()
    base = a.base.rstrip("/")
    out = Path(a.out)
    out.mkdir(parents=True, exist_ok=True)
    res: dict = {"base": base, "startedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())}
    c = httpx.Client(timeout=60.0, headers=UA, follow_redirects=False)

    # 1. first contact + warm timings (the first one may include a cold start; reported as such)
    first, ms, err = timed(c, "GET", f"{base}/health/live")
    res["firstContact"] = {"status": first.status_code if first else None, "ms": ms, "error": err}
    warm = []
    for path in ["/health/live"] * 5 + ["/health/ready"] * 3 + ["/"] * 3 + ["/api/catalog/categories"] * 3:
        r, ms, err = timed(c, "GET", base + path)
        warm.append({"path": path, "status": r.status_code if r else None, "ms": ms, "error": err})
        time.sleep(0.3)
    res["warm"] = warm

    # 2. headers / banners / CORS
    hdr = {}
    for path in ["/", "/health/ready", "/api/catalog/categories", "/p/does-not-exist", "/api/catalog/products/does-not-exist"]:
        r, ms, err = timed(c, "GET", base + path, headers=UA | {"Origin": "https://evil.example"})
        hdr[path] = {"status": r.status_code if r else None, "ms": ms, "headers": dict(r.headers) if r else None,
                     "bodyStart": r.text[:400] if r is not None else err}
    res["headers"] = hdr

    # 3. catalog crawl (throttled under the 120 req/min per IP limit)
    cats, _, _ = timed(c, "GET", f"{base}/api/catalog/categories")
    tree = cats.json() if cats is not None and cats.status_code == 200 else None
    res["categoryTree"] = tree
    slugs: list[str] = []
    page, total = 1, None
    while True:
        r, ms, err = timed(c, "GET", f"{base}/api/catalog/products", params={"page": page, "pageSize": 48})
        if r is None or r.status_code != 200:
            res["productListError"] = {"page": page, "status": r.status_code if r else None, "error": err}
            break
        body = r.json()
        total = body.get("totalCount")
        slugs += [i["slug"] for i in body["items"]]
        res.setdefault("productPages", []).append({"page": page, "count": len(body["items"]), "ms": ms, "items": body["items"]})
        if page * 48 >= (total or 0):
            break
        page += 1
        time.sleep(0.6)
    res["productTotal"] = total
    details = {}
    for i, slug in enumerate(slugs):
        r, ms, err = timed(c, "GET", f"{base}/api/catalog/products/{slug}")
        details[slug] = {"status": r.status_code if r else None, "ms": ms, "body": r.json() if r is not None and r.status_code == 200 else (r.text[:300] if r else err)}
        if r is not None and r.status_code == 429:
            time.sleep(30)
        time.sleep(0.55)
    res["productDetails"] = details
    # category pages: one per category slug (counts vs tree)
    catpages = {}

    def walk(nodes):
        for n in nodes or []:
            yield n
            yield from walk(n.get("children"))
    for n in walk((tree or {}).get("roots")):
        r, ms, err = timed(c, "GET", f"{base}/api/catalog/products", params={"category": n["slug"], "pageSize": 48})
        catpages[n["slug"]] = {"status": r.status_code if r else None, "treeCount": n.get("productCount"),
                               "totalCount": (r.json().get("totalCount") if r is not None and r.status_code == 200 else None), "ms": ms}
        time.sleep(0.55)
    res["categoryPages"] = catpages

    # 4. images: first image of up to 60 products (signed URL, anonymous GET)
    imgs = []
    for slug in slugs[:60]:
        b = details[slug]["body"] if isinstance(details[slug]["body"], dict) else {}
        for im in (b.get("images") or [])[:1]:
            url = (im.get("url") or "") if isinstance(im, dict) else ""
            if not url:
                imgs.append({"slug": slug, "url": None})
                continue
            r, ms, err = timed(c, "GET", url)
            imgs.append({"slug": slug, "colorCode": im.get("colorCode"), "status": r.status_code if r else None,
                         "contentType": r.headers.get("content-type") if r else None, "bytes": len(r.content) if r is not None else 0,
                         "ms": ms, "host": httpx.URL(url).host, "signed": "X-Goog-Signature" in url, "error": err})
    res["images"] = imgs

    # 5. internal / diagnostic surface (expect closed; never authenticated)
    probes = []
    fake = {"Authorization": "Bearer " + "eyJhbGciOiJSUzI1NiJ9.e30.fake"}
    for method, path, extra in [
        ("GET", "/internal/catalog/schema", {}), ("GET", "/internal/catalog/schema", fake),
        ("POST", "/internal/tools/search_products", {}), ("POST", "/internal/tools/search_products", fake),
        ("POST", "/internal/tools/get_products", {}), ("POST", "/internal/tools/finalize", {}),
        ("POST", "/internal/ai/chat", {}), ("GET", "/api/system/status", {}), ("GET", "/api/skeleton", {}),
        ("POST", "/api/skeleton/run", {}), ("GET", "/api/diagnostics", {}), ("GET", "/swagger", {}),
        ("GET", "/swagger/index.html", {}), ("GET", "/openapi/v1.json", {}), ("GET", "/.env", {}),
        ("GET", "/appsettings.json", {}), ("GET", "/dev/skeleton", {}), ("GET", "/api/conversations", {}),
    ]:
        r, ms, err = timed(c, method, base + path, headers=UA | extra, json={} if method == "POST" else None)
        probes.append({"method": method, "path": path, "auth": "fake" if extra else None, "status": r.status_code if r else None,
                       "contentType": r.headers.get("content-type") if r else None, "bodyStart": r.text[:300] if r is not None else err})
        time.sleep(0.4)
    res["internalProbes"] = probes

    # 6. public conversation API without any AI call
    conv = {}
    a1 = httpx.Client(timeout=60.0, headers=UA)
    r, ms, err = timed(a1, "POST", f"{base}/api/conversations")
    conv["create"] = {"status": r.status_code if r else None, "ms": ms, "setCookie": r.headers.get("set-cookie") if r else None,
                      "body": r.json() if r is not None and r.status_code == 201 else (r.text[:300] if r else err)}
    cid = (conv["create"]["body"] or {}).get("id") if isinstance(conv["create"]["body"], dict) else None
    if cid:
        r, _, _ = timed(a1, "GET", f"{base}/api/conversations/{cid}")
        conv["ownerRead"] = {"status": r.status_code if r else None, "keys": sorted(r.json()) if r is not None and r.status_code == 200 else None}
        other = httpx.Client(timeout=60.0, headers=UA)
        timed(other, "POST", f"{base}/api/conversations")
        r, _, _ = timed(other, "GET", f"{base}/api/conversations/{cid}")
        conv["otherOwnerRead"] = {"status": r.status_code if r else None, "body": r.text[:300] if r is not None else None}
        r, _, _ = timed(other, "POST", f"{base}/api/conversations/{cid}/messages", json={"clientMessageId": "x-1", "text": ""})
        conv["otherOwnerSend"] = {"status": r.status_code if r else None, "body": r.text[:300] if r is not None else None}
        anon = httpx.Client(timeout=60.0, headers=UA)
        r, _, _ = timed(anon, "GET", f"{base}/api/conversations/{cid}")
        conv["noCookieRead"] = {"status": r.status_code if r else None}
        forged = httpx.Client(timeout=60.0, headers=UA, cookies={"elad_owner": "CfDJ8" + "A" * 80})
        r, _, _ = timed(forged, "GET", f"{base}/api/conversations/{cid}")
        conv["forgedCookieRead"] = {"status": r.status_code if r else None}
        # CSRF surface + validation (all rejected before a turn starts: no AI call)
        r, _, _ = timed(a1, "POST", f"{base}/api/conversations/{cid}/messages", data={"clientMessageId": "f-1", "text": "שלום"})
        conv["formPost"] = {"status": r.status_code if r else None}
        r, _, _ = timed(a1, "POST", f"{base}/api/conversations/{cid}/messages", content="clientMessageId=f-2&text=hi",
                        headers=UA | {"Content-Type": "text/plain"})
        conv["textPlainPost"] = {"status": r.status_code if r else None}
        for name, body in [("empty", {"clientMessageId": "v-1", "text": "   "}), ("tooLong", {"clientMessageId": "v-2", "text": "א" * 2001}),
                           ("badId", {"clientMessageId": "a b<", "text": "x"})]:
            r, _, _ = timed(a1, "POST", f"{base}/api/conversations/{cid}/messages", json=body)
            conv[f"validation_{name}"] = {"status": r.status_code if r else None, "body": r.text[:400] if r is not None else None,
                                          "xCorrelationId": r.headers.get("x-correlation-id") if r else None}
        r, _, _ = timed(a1, "POST", f"{base}/api/conversations/{cid}/messages", content=b"{not json",
                        headers=UA | {"Content-Type": "application/json"})
        conv["malformedJson"] = {"status": r.status_code if r else None, "body": r.text[:500] if r is not None else None}
        r, _, _ = timed(a1, "GET", f"{base}/api/conversations/{uuid.uuid4()}")
        conv["unknownConversation"] = {"status": r.status_code if r else None, "body": r.text[:300] if r is not None else None}
    res["conversationApi"] = conv
    res["finishedAt"] = time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())
    (out / "free.json").write_text(json.dumps(res, ensure_ascii=False, indent=1), encoding="utf-8")
    print("done", total, len(details), len(imgs))


if __name__ == "__main__":
    main()
