"""Validate the catalog images against the final catalog release (contract §11.3, §14.2, §14.5, I-01..I-10).

Python stdlib only, so it runs both locally and in Colab. Pillow is used for a full decode when installed.

The expected image set is DERIVED from the catalog, never from the manifest or a folder listing:
one image per (product, color), colors in order of first appearance in the variants, the first one primary.
Manifest, attachments file and files on disk are then compared to that set in both directions.

Usage
    python -I check_images.py --catalog catalog-products-r2.2.json --registry catalog-registry.json \
        --manifest images_manifest.json \
        [--attachments image-attachments.json] [--files-dir <dir holding catalog/products/...>] \
        [--report report.json] [--ledger ledger.json]

Exit code: 0 = no errors, 1 = errors found, 2 = bad input.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import re
import struct
import sys
from collections import Counter, defaultdict
from pathlib import Path

WIDTH, HEIGHT = 1200, 1500
MAX_BYTES = 300 * 1024
MIN_BYTES = 8 * 1024  # a real 1200x1500 packshot is never this small
VIEWS = {"front", "back", "side", "three_quarter", "top", "detail", "interior", "pair"}
SHARED_FIELDS = ("storageKey", "productSlug", "colorCode", "isPrimary", "displayOrder", "altText")
HEBREW = re.compile(r"[֐-׿]")


class Report:
    def __init__(self):
        self.errors: list[dict] = []
        self.warnings: list[dict] = []

    def error(self, rule, key, msg):
        self.errors.append({"rule": rule, "key": key, "message": msg})

    def warn(self, rule, key, msg):
        self.warnings.append({"rule": rule, "key": key, "message": msg})


def load(path):
    return json.loads(Path(path).read_text(encoding="utf-8"))


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def webp_header(data: bytes):
    """Returns (width, height, codec) from the WebP container header, or raises ValueError."""
    if len(data) < 30 or data[:4] != b"RIFF" or data[8:12] != b"WEBP":
        raise ValueError("not a RIFF/WEBP file")
    riff_size = struct.unpack("<I", data[4:8])[0]
    if riff_size + 8 != len(data):
        raise ValueError(f"RIFF size {riff_size + 8} != file size {len(data)} (truncated or padded)")
    chunk = data[12:16]
    if chunk == b"VP8 ":
        if data[23:26] != b"\x9d\x01\x2a":
            raise ValueError("bad VP8 start code")
        w, h = struct.unpack("<HH", data[26:30])
        return w & 0x3FFF, h & 0x3FFF, "VP8"
    if chunk == b"VP8L":
        if data[20] != 0x2F:
            raise ValueError("bad VP8L signature")
        b = data[21:25]
        w = 1 + (b[0] | ((b[1] & 0x3F) << 8))
        h = 1 + ((b[1] >> 6) | (b[2] << 2) | ((b[3] & 0x0F) << 10))
        return w, h, "VP8L"
    if chunk == b"VP8X":
        w = 1 + int.from_bytes(data[24:27], "little")
        h = 1 + int.from_bytes(data[27:30], "little")
        return w, h, "VP8X"
    raise ValueError(f"unknown WebP chunk {chunk!r}")


def full_decode(path: Path):
    """Decodes the whole image with Pillow when available. Returns (ok, detail, pixel_stddev or None)."""
    try:
        from PIL import Image, ImageStat
    except ImportError:
        return True, "pillow-not-installed", None
    try:
        with Image.open(path) as im:
            fmt, size = im.format, im.size
            im.load()
            std = sum(ImageStat.Stat(im.convert("L").resize((120, 150))).stddev)
        if fmt != "WEBP" or size != (WIDTH, HEIGHT):
            return False, f"decoded as {fmt} {size}", std
        return True, "decoded", std
    except Exception as e:  # noqa: BLE001 - any decoder failure means a broken file
        return False, f"decode failed: {e}", None


def expected_images(catalog):
    """(slug, colorCode) -> displayOrder, derived from the catalog only (contract §11.3)."""
    exp = {}
    for p in catalog["products"]:
        seen = []
        for v in p["variants"]:
            c = v.get("colorCode")
            if c is not None and c not in seen:
                seen.append(c)
        for order, c in enumerate(seen):
            exp[(p["slug"], c)] = order
    return exp


def check(catalog, registry, manifest, attachments=None, files_dir: Path | None = None):
    r = Report()
    products = {p["slug"]: p for p in catalog["products"]}
    colors = {c["code"]: c for c in registry["colors"]}
    colors.update({c["code"]: c for c in catalog.get("colors", [])})
    exp = expected_images(catalog)
    images = manifest.get("images", [])

    # ---- manifest-level structure
    keys = Counter(i["storageKey"] for i in images)
    for k, n in keys.items():
        if n > 1:
            r.error("U-08", k, f"storageKey appears {n} times in the manifest")
    pairs = Counter((i["productSlug"], i["colorCode"]) for i in images)
    for (s, c), n in pairs.items():
        if n > 1:
            r.error("I-09", f"{s}/{c}", f"{n} images for the same product and color")
    d = manifest.get("defaults", {})
    if (d.get("format"), d.get("width"), d.get("height"), d.get("aspectRatio")) != ("webp", WIDTH, HEIGHT, "4:5"):
        r.error("I-10", "defaults", f"manifest defaults are not webp {WIDTH}x{HEIGHT} 4:5: {d}")

    by_product = defaultdict(list)
    for i in images:
        by_product[i["productSlug"]].append(i)

    primary_of = {}
    for slug, imgs in by_product.items():
        prim = [i for i in imgs if i["isPrimary"]]
        if len(prim) != 1:
            r.error("I-01", slug, f"{len(prim)} primary images (expected exactly 1)")
        else:
            primary_of[slug] = prim[0]

    # ---- per image
    for i in images:
        k, slug, color = i["storageKey"], i["productSlug"], i["colorCode"]
        p = products.get(slug)
        if p is None:
            r.error("I-06", k, f"product {slug!r} is not in the catalog")
            continue
        if color not in colors:
            r.error("I-02", k, f"color {color!r} is not in the color registry")
            continue
        variant_colors = {v.get("colorCode") for v in p["variants"]}
        if color not in variant_colors:
            owners = sorted(s for s, q in products.items() if color in {v.get("colorCode") for v in q["variants"]})[:3]
            r.error("I-02", k, f"color {color!r} is not a color of {slug} (variants: {sorted(variant_colors)}); "
                               f"it belongs to e.g. {owners}")
            continue
        order = exp[(slug, color)]
        if i["displayOrder"] != order:
            r.error("I-03", k, f"displayOrder {i['displayOrder']} != {order} (order of first appearance of the color)")
        stage = "primary" if order == 0 else "color"
        if i.get("stage") != stage or i["isPrimary"] != (order == 0):
            r.error("I-01", k, f"stage/isPrimary {i.get('stage')}/{i['isPrimary']} but the color is #{order} -> {stage}")
        view = i.get("view")
        if view not in VIEWS:
            r.error("I-03", k, f"view {view!r} is not one of {sorted(VIEWS)}")
        want = f"catalog/products/{slug}/{order:02d}-{view}-{color}.webp"
        if k != want:
            r.error("I-03", k, f"storageKey != expected {want}")
        prim = primary_of.get(slug)
        if prim and view != prim.get("view"):
            r.error("I-03", k, f"view {view} differs from the primary's view {prim.get('view')}")
        if (i.get("width"), i.get("height"), i.get("aspectRatio")) != (WIDTH, HEIGHT, "4:5"):
            r.error("I-10", k, "width/height/aspectRatio are not 1200/1500/4:5")
        vs = i.get("visualSpec") or {}
        if (vs.get("colorHex") or "").upper() != colors[color]["hexCode"].upper():
            r.error("I-02", k, f"visualSpec.colorHex {vs.get('colorHex')} != registry {colors[color]['hexCode']}")
        ref = i.get("referenceStorageKey")
        if stage == "primary" and ref is not None:
            r.error("I-06", k, "primary image has a referenceStorageKey")
        if stage == "color" and (prim is None or ref != prim["storageKey"]):
            r.error("I-06", k, f"referenceStorageKey {ref} is not the product's primary image")
        alt = i.get("altText") or ""
        if not (1 <= len(alt) <= 200) or not HEBREW.search(alt):
            r.error("I-04", k, "altText must be 1-200 characters of Hebrew")
        elif colors[color]["nameHe"] not in alt:
            r.warn("I-05", k, f"altText does not mention the color name {colors[color]['nameHe']!r}")

    # ---- catalog primary image == manifest primary (I-06), all catalog fields identical
    for slug, p in products.items():
        cat = p["images"]
        if len(cat) != 1 or not cat[0]["isPrimary"]:
            r.error("I-01", slug, f"catalog has {len(cat)} images (expected exactly one primary)")
            continue
        m = primary_of.get(slug)
        if m is None:
            continue
        cat_img = {**cat[0], "productSlug": slug}
        diff = [f for f in SHARED_FIELDS if cat_img.get(f) != m.get(f)]
        if diff:
            r.error("I-06", m["storageKey"], f"manifest primary differs from the catalog in {diff}")
        if p["variants"][0].get("colorCode") != m["colorCode"]:
            r.error("V-13", slug, "primary color is not the color of the first variant")

    # ---- the expected set vs the manifest, both directions
    have = {(i["productSlug"], i["colorCode"]) for i in images}
    missing = sorted(set(exp) - have)
    extra = sorted(have - set(exp))
    for s, c in missing:
        r.error("I-09", f"{s}/{c}", "catalog color has no image in the manifest")
    for s, c in extra:
        r.error("I-06", f"{s}/{c}", "manifest image has no matching (product, color) in the catalog")

    # ---- attachments file == manifest color stage, one to one with identical fields
    if attachments is not None:
        if attachments.get("formatVersion") != 1:
            r.error("S-03", "attachments", "formatVersion must be 1")
        att = attachments.get("attachments", [])
        want = {i["storageKey"]: {f: i[f] for f in SHARED_FIELDS} for i in images if i.get("stage") == "color"}
        got = Counter(a["storageKey"] for a in att)
        for k, n in got.items():
            if n > 1:
                r.error("U-08", k, f"storageKey appears {n} times in the attachments file")
        for a in att:
            if set(a) != set(SHARED_FIELDS):
                r.error("S-01", a.get("storageKey"), f"attachment fields {sorted(a)} != {sorted(SHARED_FIELDS)}")
            w = want.get(a.get("storageKey"))
            if w is None:
                r.error("I-06", a.get("storageKey"), "attachment is not a color-stage image of the manifest")
            elif {f: a.get(f) for f in SHARED_FIELDS} != w:
                r.error("I-06", a["storageKey"], "attachment differs from the manifest")
        for k in sorted(set(want) - set(got)):
            r.error("I-06", k, "color-stage manifest image is missing from the attachments file")

    # ---- files on disk (optional)
    ledger = []
    if files_dir is not None:
        on_disk = {p.relative_to(files_dir).as_posix() for p in files_dir.rglob("*") if p.is_file()}
        manifest_keys = set(keys)
        for k in sorted(on_disk - manifest_keys):
            r.error("I-06", k, "file on disk has no manifest entry (orphan)")
        digests = defaultdict(list)
        for i in images:
            k = i["storageKey"]
            row = {"storageKey": k, "productSlug": i["productSlug"], "colorCode": i["colorCode"],
                   "isPrimary": i["isPrimary"], "displayOrder": i["displayOrder"], "altText": i["altText"],
                   "sourcePath": k, "sha256": None, "sizeBytes": None, "width": None, "height": None,
                   "checkStatus": "failed", "checkNotes": []}
            ledger.append(row)
            path = files_dir / k
            if k not in on_disk:
                r.error("I-07", k, "manifest entry has no file")
                row["checkNotes"].append("missing")
                continue
            data = path.read_bytes()
            row["sizeBytes"], row["sha256"] = len(data), hashlib.sha256(data).hexdigest()
            digests[row["sha256"]].append(k)
            notes = row["checkNotes"]
            try:
                w, h, codec = webp_header(data)
                row["width"], row["height"] = w, h
                if (w, h) != (WIDTH, HEIGHT):
                    notes.append(f"{w}x{h}")
                    r.error("I-10", k, f"dimensions {w}x{h} != {WIDTH}x{HEIGHT}")
            except ValueError as e:
                notes.append(str(e))
                r.error("I-10", k, f"not a valid WebP: {e}")
            if len(data) > MAX_BYTES:
                notes.append("too large")
                r.error("I-10", k, f"{len(data)} bytes > {MAX_BYTES}")
            if len(data) < MIN_BYTES:
                notes.append("suspiciously small")
                r.error("I-10", k, f"{len(data)} bytes < {MIN_BYTES} (empty or broken image?)")
            ok, detail, std = full_decode(path)
            if not ok:
                notes.append(detail)
                r.error("I-10", k, detail)
            if std is not None and std < 2.0:
                notes.append("near-uniform image")
                r.error("I-10", k, f"image is almost uniform (stddev {std:.2f}): blank?")
            row["decode"] = detail
            if not notes:
                row["checkStatus"] = "passed"
        for dg, ks in digests.items():
            if len(ks) > 1:
                for k in ks:
                    r.error("U-09", k, f"byte-identical to {[x for x in ks if x != k]}")
                    next(x for x in ledger if x["storageKey"] == k)["checkStatus"] = "failed"

    counts = {
        "catalogProducts": len(products),
        "catalogSkus": sum(len(p["variants"]) for p in products.values()),
        "expectedImages": len(exp),
        "expectedPrimary": sum(1 for o in exp.values() if o == 0),
        "expectedColor": sum(1 for o in exp.values() if o > 0),
        "manifestImages": len(images),
        "manifestPrimary": sum(1 for i in images if i["isPrimary"]),
        "manifestColor": sum(1 for i in images if not i["isPrimary"]),
        "missingFromManifest": len(missing),
        "extraInManifest": len(extra),
    }
    if attachments is not None:
        counts["attachments"] = len(attachments.get("attachments", []))
    if files_dir is not None:
        counts["filesChecked"] = len(ledger)
        counts["filesPassed"] = sum(1 for x in ledger if x["checkStatus"] == "passed")
    return r, counts, ledger


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--catalog", required=True)
    ap.add_argument("--registry", required=True)
    ap.add_argument("--manifest", required=True)
    ap.add_argument("--attachments")
    ap.add_argument("--files-dir")
    ap.add_argument("--report")
    ap.add_argument("--ledger")
    a = ap.parse_args(argv)
    try:
        catalog, registry, manifest = load(a.catalog), load(a.registry), load(a.manifest)
        attachments = load(a.attachments) if a.attachments else None
    except (OSError, json.JSONDecodeError) as e:
        print(f"bad input: {e}", file=sys.stderr)
        return 2
    files_dir = Path(a.files_dir) if a.files_dir else None
    r, counts, ledger = check(catalog, registry, manifest, attachments, files_dir)
    inputs = {n: {"path": Path(p).name, "sha256": sha256_file(Path(p))}
              for n, p in (("catalog", a.catalog), ("registry", a.registry), ("manifest", a.manifest), ("attachments", a.attachments)) if p}
    out = {"tool": "check_images.py", "inputs": inputs, "counts": counts,
           "errors": r.errors, "warnings": r.warnings}
    if a.report:
        Path(a.report).write_text(json.dumps(out, ensure_ascii=False, indent=1), encoding="utf-8")
    if a.ledger and files_dir is not None:
        Path(a.ledger).write_text(json.dumps({"ledgerVersion": 1, "images": ledger}, ensure_ascii=False, indent=1),
                                  encoding="utf-8")
    print(json.dumps(counts))
    print(f"errors={len(r.errors)} warnings={len(r.warnings)}")
    for e in r.errors[:40]:
        print(f"  ERROR {e['rule']} {e['key']}: {e['message']}")
    return 1 if r.errors else 0


if __name__ == "__main__":
    sys.exit(main())
