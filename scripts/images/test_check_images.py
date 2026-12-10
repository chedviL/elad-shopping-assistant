"""Tests for check_images.py (standard library unittest; synthetic catalog, no catalog data needed).

Every test corrupts one thing and expects the matching rule to fire, so a clean run on the real data means something.
Run:  python -I scripts/images/test_check_images.py
"""
import copy
import os
import struct
import sys
import tempfile
import unittest
from pathlib import Path

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import check_images as ci  # noqa: E402

REGISTRY = {"colors": [
    {"code": "white", "nameHe": "לבן", "hexCode": "#FFFFFF"},
    {"code": "navy", "nameHe": "כחול נייבי", "hexCode": "#1F2A44"},
    {"code": "black", "nameHe": "שחור", "hexCode": "#000000"},
]}


def variant(sku, color):
    return {"sku": sku, "colorCode": color}


CATALOG = {"products": [
    {"slug": "court-sneaker", "variants": [variant("A-1", "white"), variant("A-2", "white"), variant("A-3", "navy")],
     "images": [{"storageKey": "catalog/products/court-sneaker/00-three_quarter-white.webp", "colorCode": "white",
                 "altText": "נעל סניקרס בצבע לבן", "displayOrder": 0, "isPrimary": True}]},
    {"slug": "city-bag", "variants": [variant("B-1", "black")],
     "images": [{"storageKey": "catalog/products/city-bag/00-front-black.webp", "colorCode": "black",
                 "altText": "תיק בצבע שחור", "displayOrder": 0, "isPrimary": True}]},
]}


def img(slug, order, view, color, alt, hexcode):
    key = f"catalog/products/{slug}/{order:02d}-{view}-{color}.webp"
    return {"storageKey": key, "productSlug": slug, "stage": "primary" if order == 0 else "color", "colorCode": color,
            "isPrimary": order == 0, "displayOrder": order, "altText": alt, "view": view, "aspectRatio": "4:5",
            "width": 1200, "height": 1500, "visualSpec": {"colorHex": hexcode},
            "referenceStorageKey": None if order == 0 else f"catalog/products/{slug}/00-{view}-white.webp"}


MANIFEST = {"defaults": {"format": "webp", "width": 1200, "height": 1500, "aspectRatio": "4:5"}, "images": [
    img("court-sneaker", 0, "three_quarter", "white", "נעל סניקרס בצבע לבן", "#FFFFFF"),
    img("court-sneaker", 1, "three_quarter", "navy", "נעל סניקרס בצבע כחול נייבי", "#1F2A44"),
    img("city-bag", 0, "front", "black", "תיק בצבע שחור", "#000000"),
]}
ATTACHMENTS = {"formatVersion": 1, "attachments": [
    {f: MANIFEST["images"][1][f] for f in ci.SHARED_FIELDS}]}


def fake_webp(w=1200, h=1500, size=20000, salt=b""):
    vp8x = b"VP8X" + struct.pack("<I", 10) + b"\x00" * 4 + (w - 1).to_bytes(3, "little") + (h - 1).to_bytes(3, "little")
    pad_len = size - 12 - len(vp8x) - 8
    pad = b"XTRA" + struct.pack("<I", pad_len) + (salt + b"\x01" * pad_len)[:pad_len]
    body = b"WEBP" + vp8x + pad
    return b"RIFF" + struct.pack("<I", len(body)) + body


def rules(result):
    return {e["rule"] for e in result[0].errors}


class MetadataTests(unittest.TestCase):
    def run_check(self, catalog=CATALOG, manifest=MANIFEST, attachments=ATTACHMENTS, files_dir=None):
        return ci.check(catalog, REGISTRY, manifest, attachments, files_dir)

    def test_clean_input_has_no_errors(self):
        r, counts, _ = self.run_check()
        self.assertEqual(r.errors, [])
        self.assertEqual((counts["expectedImages"], counts["expectedPrimary"], counts["expectedColor"]), (3, 2, 1))

    def mutate(self, fn):
        m = copy.deepcopy(MANIFEST)
        fn(m["images"])
        return m

    def test_color_of_another_product(self):
        def f(im):
            im[1].update(colorCode="black", storageKey="catalog/products/court-sneaker/01-three_quarter-black.webp")
        self.assertIn("I-02", rules(self.run_check(manifest=self.mutate(f))))

    def test_unknown_product(self):
        self.assertIn("I-06", rules(self.run_check(manifest=self.mutate(lambda im: im[2].update(productSlug="gone")))))

    def test_wrong_display_order_and_key(self):
        def f(im):
            im[1].update(displayOrder=2, storageKey="catalog/products/court-sneaker/02-three_quarter-navy.webp")
        self.assertIn("I-03", rules(self.run_check(manifest=self.mutate(f))))

    def test_two_primaries(self):
        def f(im):
            im[1].update(isPrimary=True)
        self.assertIn("I-01", rules(self.run_check(manifest=self.mutate(f))))

    def test_missing_image(self):
        r = self.run_check(manifest=self.mutate(lambda im: im.pop(1)), attachments=None)
        self.assertIn("I-09", rules(r))

    def test_duplicate_key(self):
        self.assertIn("U-08", rules(self.run_check(manifest=self.mutate(lambda im: im.append(dict(im[2]))))))

    def test_primary_differs_from_catalog(self):
        self.assertIn("I-06", rules(self.run_check(manifest=self.mutate(lambda im: im[0].update(altText="נעל אחרת לבן")))))

    def test_wrong_hex(self):
        self.assertIn("I-02", rules(self.run_check(manifest=self.mutate(
            lambda im: im[1]["visualSpec"].update(colorHex="#000000")))))

    def test_view_mismatch_within_product(self):
        def f(im):
            im[1].update(view="front", storageKey="catalog/products/court-sneaker/01-front-navy.webp")
        self.assertIn("I-03", rules(self.run_check(manifest=self.mutate(f))))

    def test_attachment_differs(self):
        a = copy.deepcopy(ATTACHMENTS)
        a["attachments"][0]["altText"] = "משהו אחר"
        self.assertIn("I-06", rules(self.run_check(attachments=a)))

    def test_attachment_missing(self):
        self.assertIn("I-06", rules(self.run_check(attachments={"formatVersion": 1, "attachments": []})))


class FileTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.root = Path(self.tmp.name)
        for n, i in enumerate(MANIFEST["images"]):
            self.write(i["storageKey"], fake_webp(salt=bytes([n])))
        self._decode = ci.full_decode
        ci.full_decode = lambda p: (True, "test", 50.0)  # header checks only; Pillow is not required

    def tearDown(self):
        ci.full_decode = self._decode
        self.tmp.cleanup()

    def write(self, key, data):
        p = self.root / key
        p.parent.mkdir(parents=True, exist_ok=True)
        p.write_bytes(data)

    def run_check(self):
        return ci.check(CATALOG, REGISTRY, MANIFEST, ATTACHMENTS, self.root)

    def test_clean_files(self):
        r, counts, ledger = self.run_check()
        self.assertEqual(r.errors, [])
        self.assertEqual(counts["filesPassed"], 3)
        self.assertTrue(all(len(x["sha256"]) == 64 for x in ledger))

    def test_missing_file(self):
        (self.root / MANIFEST["images"][0]["storageKey"]).unlink()
        self.assertIn("I-07", rules(self.run_check()))

    def test_orphan_file(self):
        self.write("catalog/products/court-sneaker/02-three_quarter-black.webp", fake_webp(salt=b"z"))
        self.assertIn("I-06", rules(self.run_check()))

    def test_wrong_dimensions(self):
        self.write(MANIFEST["images"][0]["storageKey"], fake_webp(w=1024, h=1024))
        self.assertIn("I-10", rules(self.run_check()))

    def test_truncated(self):
        self.write(MANIFEST["images"][0]["storageKey"], fake_webp()[:-100])
        self.assertIn("I-10", rules(self.run_check()))

    def test_not_webp(self):
        self.write(MANIFEST["images"][0]["storageKey"], b"\x89PNG" + b"\x00" * 20000)
        self.assertIn("I-10", rules(self.run_check()))

    def test_too_large(self):
        self.write(MANIFEST["images"][0]["storageKey"], fake_webp(size=400 * 1024))
        self.assertIn("I-10", rules(self.run_check()))

    def test_identical_files(self):
        self.write(MANIFEST["images"][1]["storageKey"], (self.root / MANIFEST["images"][0]["storageKey"]).read_bytes())
        self.assertIn("U-09", rules(self.run_check()))


if __name__ == "__main__":
    unittest.main()
