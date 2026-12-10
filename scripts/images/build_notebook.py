"""Builds scripts/images/drive_to_gcs.ipynb from the cell sources below (keeps the notebook JSON clean)."""
import json
import sys
from pathlib import Path

OUT = Path(sys.argv[1])
SHA = json.loads(sys.argv[2])  # pinned input hashes

cells = []


def md(s):
    cells.append({"cell_type": "markdown", "metadata": {}, "source": s.strip("\n").splitlines(keepends=True)})


def code(s):
    cells.append({"cell_type": "code", "metadata": {}, "execution_count": None, "outputs": [],
                  "source": s.strip("\n").splitlines(keepends=True)})


md("""
# העברת תמונות הקטלוג מ-Google Drive ל-Cloud Storage

המחברת מעבירה את 750 תמונות הקטלוג (R2.2) מהתיקייה `catalog-images/prod/final` ב-Drive אל ה-bucket הפרטי `shopping-product-images-517221`, בלי להוריד אותן למחשב המקומי.

- **הרשאות:** מתחברים בחשבון Google שלך (`auth.authenticate_user`). אין מפתחות, אין Service Account Key, ושום סוד לא נכתב במחברת.
- **ה-bucket נשאר פרטי.** המחברת לא משנה הרשאות, לא מוחקת ולא דורסת אובייקטים.
- **אידמפוטנטי:** אפשר להריץ שוב בכל שלב. קובץ שכבר עלה בתוכן זהה מדולג. קובץ קיים בתוכן שונה נעצר ומדווח (`conflict`).
- **הסדר:** מריצים את התאים מלמעלה למטה (Runtime ‏› Run all). כל תא נעצר עם הודעה ברורה אם משהו לא תקין, ואז התאים שאחריו לא מבצעים דבר.
- **דוחות:** נשמרים ב-Drive בתיקייה `catalog-images/gcs-transfer`, ומועתקים ל-`ops/image-transfer/runs/<זמן>/` ב-bucket (מחוץ ל-`catalog/`).
""")

code(f"""
# 1. הכנה: התחברות ל-Google Cloud ול-Drive, וטעינת קובצי הקלט (עם בדיקת SHA-256)
PROJECT = 'shopping-assistant-517221'
BUCKET = 'shopping-product-images-517221'
DRIVE_DIR = '/content/drive/MyDrive/catalog-images'
PREFIX = 'catalog/products/'
OPS = 'ops/image-transfer'
PINNED = {json.dumps(SHA, indent=4)}

import hashlib, json, os, sys, time, shutil, base64, datetime
from pathlib import Path
from google.colab import auth, drive
auth.authenticate_user()
drive.mount('/content/drive')
from google.cloud import storage
from google.api_core import exceptions as gexc
from google.cloud.storage.retry import DEFAULT_RETRY

client = storage.Client(project=PROJECT)
bucket = client.bucket(BUCKET)
RUN = datetime.datetime.now(datetime.timezone.utc).strftime('%Y%m%dT%H%M%SZ')
TOOLS = Path('/content/tools'); TOOLS.mkdir(exist_ok=True)
OUT = Path(DRIVE_DIR) / 'gcs-transfer'; OUT.mkdir(exist_ok=True)
FINAL = Path(DRIVE_DIR) / 'prod' / 'final'
REPORTS = Path(DRIVE_DIR) / 'prod' / 'reports'
STOP = []  # any entry here makes the later cells refuse to run

def sha256(p):
    return hashlib.sha256(Path(p).read_bytes()).hexdigest()

for name, want in PINNED.items():
    dest = TOOLS / name
    bucket.blob(f'{{OPS}}/inputs/{{name}}').download_to_filename(str(dest), timeout=60)
    got = sha256(dest)
    print(('OK   ' if got == want else 'BAD  ') + name, got[:16])
    if got != want:
        STOP.append(f'input {{name}} has sha256 {{got}}, expected {{want}}')
for p in (FINAL, REPORTS / 'images_manifest.json', REPORTS / 'image-attachments.json', Path(DRIVE_DIR) / 'prod' / 'state.json'):
    print(('OK   ' if p.exists() else 'MISSING  ') + str(p))
    if not p.exists():
        STOP.append(f'missing {{p}}')
sys.path.insert(0, str(TOOLS))
import check_images as ci
print('\\nSTOP:' if STOP else '\\nready', *STOP, sep='\\n  ')
""")

code("""
# 2. העתקת התמונות מ-Drive לדיסק הזמני של Colab (לא למחשב שלך), לבדיקה ולהעלאה יציבה
assert not STOP, STOP
LOCAL = Path('/content/final')
src_files = [p for p in FINAL.rglob('*') if p.is_file()]
copied = 0
for p in src_files:
    dest = LOCAL / p.relative_to(FINAL)
    if dest.exists() and dest.stat().st_size == p.stat().st_size:
        continue
    dest.parent.mkdir(parents=True, exist_ok=True)
    for attempt in range(1, 4):
        try:
            shutil.copyfile(p, dest); copied += 1; break
        except OSError as e:
            if attempt == 3: raise
            print('retry', p, e); time.sleep(2 * attempt)
print(f'files in Drive prod/final: {len(src_files)} | copied now: {copied}')
""")

code("""
# 3. בדיקת תקינות מלאה מול הקטלוג R2.2: מזהים, שיוכים, storageKey, WebP 1200x1500, גודל, פענוח, SHA-256, כפילויות, יתומים
assert not STOP, STOP
catalog = json.loads((TOOLS / 'catalog-products-r2.2.json').read_text('utf-8'))
registry = json.loads((TOOLS / 'catalog-registry.json').read_text('utf-8'))
pinned_manifest = json.loads((TOOLS / 'images_manifest.json').read_text('utf-8'))
final_manifest = json.loads((REPORTS / 'images_manifest.json').read_text('utf-8'))
attachments = json.loads((REPORTS / 'image-attachments.json').read_text('utf-8'))

# the manifest in Drive must describe exactly the same images as the approved one (extra production fields are allowed)
FIELDS = ci.SHARED_FIELDS + ('stage', 'view', 'visualSpec', 'referenceStorageKey')
pin = {i['storageKey']: {f: i.get(f) for f in FIELDS} for i in pinned_manifest['images']}
fin = {i['storageKey']: {f: i.get(f) for f in FIELDS} for i in final_manifest['images']}
manifest_diff = sorted(k for k in set(pin) | set(fin) if pin.get(k) != fin.get(k))
print('manifest differences vs the approved manifest:', len(manifest_diff), manifest_diff[:5])

result, counts, ledger = ci.check(catalog, registry, final_manifest, attachments, LOCAL)
for row in ledger:
    row['sourcePath'] = f'MyDrive/catalog-images/prod/final/{row["storageKey"]}'
    p = LOCAL / row['storageKey']
    row['md5Base64'] = base64.b64encode(hashlib.md5(p.read_bytes()).digest()).decode() if p.exists() else None
    row['uploadStatus'] = 'not_uploaded'
check_report = {'run': RUN, 'counts': counts, 'manifestDiff': manifest_diff,
                'errors': result.errors, 'warnings': result.warnings,
                'inputs': {**PINNED, 'drive:prod/reports/images_manifest.json': sha256(REPORTS / 'images_manifest.json'),
                           'drive:prod/reports/image-attachments.json': sha256(REPORTS / 'image-attachments.json')}}
(OUT / 'check-report.json').write_text(json.dumps(check_report, ensure_ascii=False, indent=1), 'utf-8')
print(json.dumps(counts, indent=1))
print(f'errors={len(result.errors)} warnings={len(result.warnings)}')
for e in result.errors[:30]:
    print('  ERROR', e['rule'], e['key'], e['message'])
if result.errors or manifest_diff:
    STOP.append('validation failed - see gcs-transfer/check-report.json')
print('STOP: ' + STOP[-1] if STOP else 'validation passed')
""")

code("""
# 4. סיכום בקרת האיכות הקיימת + בדיקות חזותיות אוטומטיות זולות (ללא AI בתשלום) + דפי סקירה לכל 750 התמונות
# This cell only reads and reports; it never blocks the upload. Its findings go to the owner's visual review.
assert not STOP, STOP
import numpy as np
from collections import Counter
from PIL import Image, ImageDraw, ImageFont, ImageFilter
state = json.loads((Path(DRIVE_DIR) / 'prod' / 'state.json').read_text('utf-8'))['images']
idx = {i['storageKey']: i for i in final_manifest['images']}
colors = {c['code']: c for c in registry['colors']}
BG = np.array([0xF2, 0xF1, 0xEE], dtype=np.float32)

def lab(rgb):
    c = np.asarray(rgb, dtype=np.float64) / 255.0
    c = np.where(c > 0.04045, ((c + 0.055) / 1.055) ** 2.4, c / 12.92)
    xyz = c @ np.array([[0.4124, 0.3576, 0.1805], [0.2126, 0.7152, 0.0722], [0.0193, 0.1192, 0.9505]]).T
    xyz = xyz / np.array([0.95047, 1.0, 1.08883])
    f = np.where(xyz > 216 / 24389, np.cbrt(xyz), (24389 / 27 * xyz + 16) / 116)
    return np.stack([116 * f[..., 1] - 16, 500 * (f[..., 0] - f[..., 1]), 200 * (f[..., 1] - f[..., 2])], -1)

def product_color(path):
    a = np.asarray(Image.open(path).convert('RGB').resize((240, 300)), dtype=np.float32)
    mask = np.abs(a - BG).max(-1) > 30
    if mask.sum() < 300:
        return None
    return np.median(a[mask], axis=0)

def edge_map(path):
    a = np.asarray(Image.open(path).convert('L').resize((240, 300)), dtype=np.float32)
    e = np.hypot(np.abs(np.diff(a, axis=1))[:-1, :], np.abs(np.diff(a, axis=0))[:, :-1])
    e = (e / (e.max() + 1e-6) * 255).astype(np.uint8)
    e = np.asarray(Image.fromarray(e).filter(ImageFilter.GaussianBlur(2)), dtype=np.float32)
    return (e - e.mean()) / (e.std() + 1e-6)

def dhash(path):
    a = np.asarray(Image.open(path).convert('L').resize((17, 16)), dtype=np.int16)
    return (a[:, 1:] > a[:, :-1]).flatten()

qc = {}
for k, img in idx.items():
    s = state.get(k, {})
    reasons = [str(x) for x in s.get('reasons', [])]
    v = s.get('vision') or {}
    origin = ('accepted_as_is' if any('accepted by owner' in x for x in reasons) else
              'approved_by_reviewer' if any('approved by reviewer' in x for x in reasons) else
              'auto_approved' if not reasons else 'approved_with_notes')
    pc = product_color(LOCAL / k)
    de = None if pc is None else float(np.linalg.norm(lab(pc) - lab([int(colors[img['colorCode']]['hexCode'][i:i + 2], 16) for i in (1, 3, 5)])))
    qc[k] = {'origin': origin, 'status': s.get('status'), 'attempts': s.get('attempts'), 'reasons': reasons,
             'visionPass': v.get('pass') if isinstance(v, dict) else None,
             'visionColorMatches': v.get('colorMatches') if isinstance(v, dict) else None,
             'productColor': None if pc is None else [int(x) for x in pc], 'deltaE': None if de is None else round(de, 1),
             'pattern': img['visualSpec'].get('pattern')}
for k, img in idx.items():
    if img['referenceStorageKey']:
        ref = img['referenceStorageKey']
        qc[k]['structureVsPrimary'] = round(float((edge_map(LOCAL / ref) * edge_map(LOCAL / k)).mean()), 3)
        a, b = qc[k]['productColor'], qc[ref]['productColor']
        qc[k]['deltaEVsPrimary'] = None if a is None or b is None else round(float(np.linalg.norm(lab(a) - lab(b))), 1)
hashes = {k: dhash(LOCAL / k) for k in idx}
keys = list(hashes)
near_dups = [(a, b) for i, a in enumerate(keys) for b in keys[i + 1:]
             if idx[a]['productSlug'] != idx[b]['productSlug'] and idx[a]['colorCode'] == idx[b]['colorCode']
             and int((hashes[a] != hashes[b]).sum()) <= 2]  # the rule calibrated in produce.py

def suspicion(k):
    q, why = qc[k], []
    if q['origin'] in ('accepted_as_is', 'approved_with_notes'): why.append(q['origin'])
    if q['visionPass'] is False: why.append('vision QA failed')
    if q['visionColorMatches'] is False: why.append('vision: color mismatch')
    if q['deltaE'] is not None and q['deltaE'] > 30 and not q['pattern']: why.append(f'color dE {q["deltaE"]}')
    if q.get('structureVsPrimary') is not None and q['structureVsPrimary'] < 0.5: why.append(f'shape vs primary {q["structureVsPrimary"]}')
    if q.get('deltaEVsPrimary') is not None and q['deltaEVsPrimary'] < 6: why.append('same color as primary?')
    if any(k in d for d in near_dups): why.append('near-duplicate of another product')
    return why
for k in qc:
    qc[k]['suspicion'] = suspicion(k)
suspects = [k for k in idx if qc[k]['suspicion']]
summary = {'origin': dict(Counter(q['origin'] for q in qc.values())), 'suspects': len(suspects),
           'nearDuplicatePairs': near_dups, 'byReason': dict(Counter(r.split(' ')[0] for k in suspects for r in qc[k]['suspicion']))}
(OUT / 'qc-summary.json').write_text(json.dumps({'run': RUN, 'summary': summary, 'images': qc}, ensure_ascii=False, indent=1), 'utf-8')
print(json.dumps({**summary, 'nearDuplicatePairs': len(near_dups)}, ensure_ascii=False, indent=1))

# review sheets: every image, one row per product (all its colors side by side), suspects outlined red
try:
    font = ImageFont.load_default(size=15)
except TypeError:
    font = ImageFont.load_default()
SHEETS = OUT / 'sheets'; SHEETS.mkdir(exist_ok=True)
for old in SHEETS.glob('*.jpg'): old.unlink()
TW, TH, LBL = 210, 262, 36
by_product = {}
for k, img in idx.items():
    by_product.setdefault(img['productSlug'], []).append(img)
products = [sorted(v, key=lambda i: i['displayOrder']) for v in by_product.values()]

def sheet(groups, path, tw=TW, th=TH, per_row=2):
    cols = 3 * per_row
    rows = (len(groups) + per_row - 1) // per_row
    canvas = Image.new('RGB', (cols * (tw + 8) + 8, rows * (th + LBL + 22) + 8), 'white')
    d = ImageDraw.Draw(canvas)
    for gi, group in enumerate(groups):
        r, c0 = divmod(gi, per_row)
        y = 8 + r * (th + LBL + 22)
        x0 = 8 + c0 * 3 * (tw + 8)
        d.text((x0, y), group[0]['productSlug'][:58], fill='black', font=font)
        for j, img in enumerate(group):
            x = x0 + j * (tw + 8)
            canvas.paste(Image.open(LOCAL / img['storageKey']).convert('RGB').resize((tw, th)), (x, y + 20))
            bad = bool(qc[img['storageKey']]['suspicion'])
            if bad: d.rectangle([x - 3, y + 17, x + tw + 2, y + 22 + th], outline='red', width=4)
            d.text((x, y + 22 + th), f"{img['displayOrder']:02d} {img['colorCode']}" + ('  !' if bad else ''), fill='red' if bad else 'black', font=font)
    canvas.save(path, 'JPEG', quality=85)

for n in range(0, len(products), 10):
    sheet(products[n:n + 10], SHEETS / f'all-{n // 10 + 1:02d}.jpg')
suspect_groups = [[idx[img['referenceStorageKey']]] + [img] if img['referenceStorageKey'] else [img]
                  for img in (idx[k] for k in suspects)]
for n in range(0, len(suspect_groups), 8):
    sheet(suspect_groups[n:n + 8], SHEETS / f'suspects-{n // 8 + 1:02d}.jpg', tw=300, th=375)
print('sheets:', len(list(SHEETS.glob('*.jpg'))), 'in', SHEETS)
""")

code("""
# 5. Dry run: תכנית ההעלאה, בלי לכתוב דבר ל-bucket
assert not STOP, STOP
existing = {b.name: b for b in client.list_blobs(BUCKET, prefix=PREFIX, timeout=60)}
plan = {'upload': [], 'skip_identical': [], 'conflict': []}
for row in ledger:
    b = existing.get(row['storageKey'])
    if b is None:
        plan['upload'].append(row['storageKey'])
    elif b.md5_hash == row['md5Base64'] and b.size == row['sizeBytes']:
        plan['skip_identical'].append(row['storageKey'])
    else:
        plan['conflict'].append(row['storageKey'])
unexpected = sorted(set(existing) - {r['storageKey'] for r in ledger})
dry = {'run': RUN, 'bucket': BUCKET, 'counts': {k: len(v) for k, v in plan.items()},
       'unexpectedObjectsUnderPrefix': unexpected, 'plan': plan}
(OUT / 'dry-run-report.json').write_text(json.dumps(dry, indent=1), 'utf-8')
print(json.dumps(dry['counts']), '| unexpected objects under', PREFIX, ':', len(unexpected))
for k in plan['conflict'][:20]: print('  CONFLICT (exists with different content, will NOT be overwritten):', k)
for k in unexpected[:20]: print('  UNEXPECTED object (never deleted automatically):', k)
if plan['conflict'] or unexpected:
    STOP.append('the bucket already holds different content - resolve before uploading')
print('STOP: ' + STOP[-1] if STOP else 'dry run clean')
""")

code("""
# 6. העלאה: רק מה שחסר. יצירה בלבד (if_generation_match=0), כך שאובייקט קיים לעולם לא נדרס
assert not STOP, STOP
from collections import Counter
rows = {r['storageKey']: r for r in ledger}
for k in plan['skip_identical']:
    rows[k]['uploadStatus'] = 'already_present_identical'

def save_ledger():
    (OUT / 'upload-ledger.json').write_text(json.dumps({'ledgerVersion': 1, 'run': RUN, 'bucket': BUCKET, 'images': ledger},
                                                       ensure_ascii=False, indent=1), 'utf-8')

def verify(blob, row):
    blob.reload(timeout=30)
    return blob.md5_hash == row['md5Base64'] and blob.size == row['sizeBytes'] and blob.content_type == 'image/webp'

for n, k in enumerate(plan['upload'], 1):
    row = rows[k]
    blob = bucket.blob(k)
    blob.cache_control = 'public, max-age=86400'
    blob.metadata = {'sha256': row['sha256'], 'catalogRelease': 'R2.2', 'source': 'drive:catalog-images/prod/final'}
    for attempt in range(1, 4):
        try:
            blob.upload_from_filename(str(LOCAL / k), content_type='image/webp', if_generation_match=0,
                                      checksum='md5', retry=DEFAULT_RETRY, timeout=120)
            row['uploadStatus'] = 'uploaded' if verify(blob, row) else 'uploaded_but_mismatch'
            break
        except gexc.PreconditionFailed:  # appeared meanwhile (e.g. an earlier interrupted run): check its identity
            row['uploadStatus'] = 'already_present_identical' if verify(bucket.blob(k), row) else 'conflict'
            break
        except Exception as e:  # network error: limited retry
            row['uploadStatus'] = f'failed: {type(e).__name__}: {str(e)[:120]}'
            time.sleep(3 * attempt)
    row['uploadedAt'] = datetime.datetime.now(datetime.timezone.utc).isoformat(timespec='seconds')
    if n % 25 == 0:
        save_ledger(); print(f'{n}/{len(plan["upload"])}')
save_ledger()
print(Counter(r['uploadStatus'].split(':')[0] for r in ledger))
""")

code("""
# 7. אימות סופי מול ה-bucket: בדיוק 750 אובייקטים, אותם נתיבים, MD5 וגודל זהים, image/webp, sha256 במטא-דאטה
final = {b.name: b for b in client.list_blobs(BUCKET, prefix=PREFIX, timeout=60)}
expected = {r['storageKey']: r for r in ledger}
problems = []
for k, r in expected.items():
    b = final.get(k)
    if b is None: problems.append(f'missing object {k}'); continue
    if b.md5_hash != r['md5Base64'] or b.size != r['sizeBytes']: problems.append(f'content differs {k}')
    if b.content_type != 'image/webp': problems.append(f'content-type {b.content_type} {k}')
    if (b.metadata or {}).get('sha256') != r['sha256']: problems.append(f'sha256 metadata {k}')
extra = sorted(set(final) - set(expected))
problems += [f'unexpected object {k}' for k in extra]
verification = {'run': RUN, 'objectsUnderPrefix': len(final), 'expected': len(expected), 'problems': problems,
                'uploadStatus': dict(Counter(r['uploadStatus'].split(':')[0] for r in ledger))}
(OUT / 'upload-verification.json').write_text(json.dumps(verification, indent=1), 'utf-8')
print(json.dumps({k: v for k, v in verification.items() if k != 'problems'}), '| problems:', len(problems))
for p in problems[:30]: print('  ', p)

# copy this run's reports (not the images) to the bucket, in a new folder per run - nothing is overwritten
def put(name, src, ctype=None):
    try:
        bucket.blob(f'{OPS}/runs/{RUN}/{name}').upload_from_filename(str(src), content_type=ctype, if_generation_match=0, timeout=120)
    except gexc.PreconditionFailed:
        pass  # this run's copy is already there
for name in ['check-report.json', 'qc-summary.json', 'dry-run-report.json', 'upload-ledger.json', 'upload-verification.json']:
    if (OUT / name).exists(): put(name, OUT / name, 'application/json')
for name in ['image-attachments.json', 'qa_report.json']:
    if (REPORTS / name).exists(): put(name, REPORTS / name, 'application/json')
for p in sorted((OUT / 'sheets').glob('*.jpg')):
    put(f'sheets/{p.name}', p, 'image/jpeg')
print('reports copied to', f'gs://{BUCKET}/{OPS}/runs/{RUN}/')
print('DONE - ALL GOOD' if not problems and not STOP else 'FINISHED WITH PROBLEMS - see above')
""")

nb = {"cells": cells, "metadata": {"colab": {"provenance": []}, "kernelspec": {"name": "python3", "display_name": "Python 3"},
                                    "language_info": {"name": "python"}}, "nbformat": 4, "nbformat_minor": 0}
OUT.write_text(json.dumps(nb, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
print("wrote", OUT, len(cells), "cells")
