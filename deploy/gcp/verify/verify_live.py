"""Read-only check of the live deployment: first as an anonymous visitor (closed routes, catalog refused), then signed
in with the public demo account 1 (no Google identity, no cookies carried over).

Run by deploy/gcp/verify.ps1 inside Cloud Build: python -I verify_live.py <api-url> <ai-url>. Standard library only.
Covers: health, store shell + security headers, internal/AI routes closed, every category count, every product page,
image color = SKU color, and every signed image URL actually downloadable from the private bucket. Exit code 1 on
any failure. Spends no model calls (the browser check does the advisor turns).
"""
import json
import re
import sys
import time
import urllib.error
import urllib.request

API, AI = sys.argv[1].rstrip('/'), sys.argv[2].rstrip('/')
failures: list[str] = []
retries = 0


def fail(msg: str) -> None:
    failures.append(msg)
    print('FAIL', msg)


def fetch(url: str, *, pace: float = 0.0, headers: dict | None = None):
    """Returns (status, headers, body, seconds). Honors 429 Retry-After (the public limit is 120/min per IP)."""
    global retries
    if pace:
        time.sleep(pace)
    while True:
        start = time.time()
        try:
            with urllib.request.urlopen(urllib.request.Request(url, headers=headers or {}), timeout=60) as r:
                return r.status, r.headers, r.read(), time.time() - start
        except urllib.error.HTTPError as e:
            if e.code == 429 and url.startswith(API):
                retries += 1
                time.sleep(int(e.headers.get('Retry-After', '10')) + 1)
                continue
            return e.code, e.headers, e.read(), time.time() - start


def api(path: str):
    status, _, body, seconds = fetch(API + path, pace=0.55)
    if status != 200:
        fail(f'{path} -> {status}')
        return None, seconds
    return json.loads(body), seconds


def color_of(url: str | None):
    m = re.search(r'.*-([a-z0-9_]+)\.webp\?', url or '')
    return m.group(1) if m else None


# 1. Health, store shell, security headers, closed routes.
for i in range(20):
    if fetch(API + '/health/ready')[0] == 200:
        break
    time.sleep(3)
status, headers, body, _ = fetch(API + '/')
print('store / ->', status, len(body), 'bytes')
if status != 200 or b'<app-root' not in body:
    fail('store shell not served')
csp = headers.get('Content-Security-Policy', '')
for needle in ("default-src 'self'", "script-src 'self'", 'img-src', "frame-ancestors 'none'"):
    if needle not in csp:
        fail(f'CSP missing {needle!r}')
for name, value in (('X-Content-Type-Options', 'nosniff'), ('X-Frame-Options', 'DENY')):
    if headers.get(name) != value:
        fail(f'header {name}={headers.get(name)!r}')
status, headers, _, _ = fetch(API + '/c/clothing')
print('deep link /c/clothing ->', status)
if status != 200:
    fail('SPA deep link')
for path, expected in (('/health/ready', 200), ('/internal/catalog/schema', 401), ('/api/does-not-exist', 404)):
    got = fetch(API + path)[0]
    print(f'{path} -> {got} (expected {expected})')
    if got != expected:
        fail(f'{path} -> {got}, expected {expected}')
got = fetch(AI + '/health')[0]
print(f'AI service without identity -> {got} (expected 403)')
if got != 403:
    fail(f'AI service reachable anonymously: {got}')
status, _, body, _ = fetch(API + '/internal/catalog/schema', headers={'Authorization': 'Bearer not-a-real-token'})
print('internal tool with a forged token ->', status)
if status != 401:
    fail('forged token accepted')

# 2. Sign-in: the catalog is closed to anonymous visitors, open to a signed-in demo account.
got = fetch(API + '/api/catalog/categories')[0]
print('/api/catalog/categories anonymous ->', got)
if got != 401:
    fail(f'catalog open anonymously: {got}')
import http.cookiejar  # noqa: E402
jar = http.cookiejar.CookieJar()
urllib.request.install_opener(urllib.request.build_opener(urllib.request.HTTPCookieProcessor(jar)))
fetch(API + '/api/auth/me')
xsrf = next((c.value for c in jar if c.name == 'XSRF-TOKEN'), '')
req = urllib.request.Request(API + '/api/auth/login', method='POST', headers={'Content-Type': 'application/json', 'X-XSRF-TOKEN': xsrf},
                             data=json.dumps({'email': 'demo1@forma.example', 'password': 'FormaDemo1!'}).encode())
try:
    with urllib.request.urlopen(req, timeout=60) as r:
        print('sign-in demo1 ->', r.status)
except urllib.error.HTTPError as e:
    fail(f'sign-in demo1 -> {e.code}')

# 3. Catalog: categories and every product.
cats, _ = api('/api/catalog/categories')
if cats is None:
    sys.exit(1)


def walk(nodes):
    for n in nodes:
        yield n
        yield from walk(n['children'])


all_cats = list(walk(cats['roots']))
print('categories:', len(all_cats), 'roots:', [(c['slug'], c['productCount']) for c in cats['roots']])
items, page = [], 1
while True:
    p, _ = api(f'/api/catalog/products?page={page}&pageSize=48')
    items += p['items']
    if len(items) >= p['totalCount']:
        break
    page += 1
print('products listed:', len(items), 'of', p['totalCount'])
for i in items:
    url = (i['variant'].get('image') or {}).get('url')
    if not url:
        fail(f"card without image: {i['slug']}")
    elif color_of(url) != i['variant']['colorCode']:
        fail(f"card image color {color_of(url)} != SKU color {i['variant']['colorCode']} ({i['slug']})")

image_urls: dict[str, str] = {}
page_times = []
for i in items:
    d, seconds = api('/api/catalog/products/' + i['slug'])
    page_times.append(seconds)
    if d is None:
        continue
    sale_colors = {v['colorCode'] for v in d['variants']}
    for img in d['images']:
        if not img['url']:
            fail(f"{i['slug']}: image without URL ({img['colorCode']})")
            continue
        if img['colorCode'] and color_of(img['url']) != img['colorCode']:
            fail(f"{i['slug']}: gallery color mismatch {img['colorCode']}")
        image_urls[img['url'].split('?')[0]] = img['url']
    with_img = {img['colorCode'] for img in d['images'] if img['colorCode']}
    for c in sale_colors - with_img:
        fail(f"{i['slug']}: color {c} on sale without its own image")
    if d['defaultVariantId'] not in {v['variantId'] for v in d['variants']}:
        fail(f"{i['slug']}: default variant not on sale")
page_times.sort()
print('product pages:', len(page_times), 'latency p50/p95/max: %.2f / %.2f / %.2f s'
      % (page_times[len(page_times) // 2], page_times[int(len(page_times) * .95)], page_times[-1]))
for c in all_cats:
    p, _ = api(f"/api/catalog/products?category={c['slug']}&pageSize=1")
    if p and p['totalCount'] != c['productCount']:
        fail(f"category {c['slug']}: {p['totalCount']} products listed, {c['productCount']} counted")
print('category counts checked:', len(all_cats))

# 3. Every signed image downloads from the private bucket; unsigned access is refused.
sizes, bad = [], 0
for key, url in image_urls.items():
    status, headers, body, _ = fetch(url)
    if status != 200 or headers.get('Content-Type') != 'image/webp' or len(body) < 1000 or body[8:12] != b'WEBP':
        bad += 1
        fail(f'image {key.rsplit("/", 1)[-1]} -> {status} {headers.get("Content-Type")} {len(body)} bytes')
    else:
        sizes.append(len(body))
print(f'signed images downloaded: {len(sizes)}/{len(image_urls)}, {sum(sizes) // 1024} KB total')
unsigned = fetch(next(iter(image_urls)))[0] if image_urls else None
print('same object without signature ->', unsigned, '(expected 403: bucket is private)')
if unsigned not in (401, 403):
    fail(f'bucket object readable without a signature: {unsigned}')

print('429 retries honored:', retries)
print('RESULT:', 'PASS' if not failures else f'FAIL ({len(failures)})')
sys.exit(1 if failures else 0)
