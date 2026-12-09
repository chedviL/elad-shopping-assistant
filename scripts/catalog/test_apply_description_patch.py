"""Tests for apply_description_patch.py (standard library unittest; synthetic releases, no catalog data needed).

Run:  python -I scripts/catalog/test_apply_description_patch.py
"""
import hashlib
import json
import os
import shutil
import sys
import tempfile
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import apply_description_patch as ap  # noqa: E402

CATALOG = """{
  "formatVersion": 1,
  "colors": [],
  "sizes": [],
  "attributeDefinitions": [],
  "categories": [],
  "products": [
    {
      "slug": "kalia-panel-dress",
      "primaryCategorySlug": "dresses",
      "additionalCategorySlugs": null,
      "nameHe": "שמלת פאנלים",
      "descriptionHe": "תיאור ישן של השמלה.",
      "attributes": {
        "brand": "kalia"
      },
      "isActive": true,
      "variants": [
        {
          "sku": "W-DRS-0001-NVY-38",
          "price": 249.90,
          "salePrice": null
        }
      ],
      "images": []
    },
    {
      "slug": "stride-lab-tab-sneaker",
      "primaryCategorySlug": "casual-sneakers",
      "additionalCategorySlugs": null,
      "nameHe": "סניקרס",
      "descriptionHe": "תיאור ישן של הנעל.",
      "attributes": {},
      "isActive": false,
      "variants": [
        {
          "sku": "F-SNK-0003-WHT-38",
          "price": 300.00,
          "salePrice": 279.90
        }
      ],
      "images": []
    }
  ]
}
"""
BRIEFS = '{\n  "formatVersion": 1,\n  "briefs": []\n}\n'


def sha(b):
    return hashlib.sha256(b).hexdigest()


class ApplyDescriptionPatchTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.mkdtemp()
        self.base = os.path.join(self.tmp, "r2.1")
        os.makedirs(self.base)
        files = {"catalog-products-r2.1.json": CATALOG.encode("utf-8"), "image-briefs-r2.1.json": BRIEFS.encode("utf-8")}
        for name, data in files.items():
            with open(os.path.join(self.base, name), "wb") as f:
                f.write(data)
        manifest = {
            "release": "R2.1", "contractVersion": "2.1", "contractSha256": "c" * 64,
            "products": 2, "skus": 2, "imageBriefs": 0,
            "importFiles": {"products": "catalog-products-r2.1.json", "briefs": "image-briefs-r2.1.json"},
            "files": [{"name": n, "bytes": len(d), "sha256": sha(d)} for n, d in files.items()],
        }
        with open(os.path.join(self.base, "MANIFEST-r2.1.json"), "wb") as f:
            f.write(json.dumps(manifest).encode("utf-8"))

    def tearDown(self):
        shutil.rmtree(self.tmp)

    def patch(self, descriptions):
        return json.dumps({"formatVersion": 1, "descriptions": descriptions}, ensure_ascii=False).encode("utf-8")

    def good(self):
        return self.patch([
            {"slug": "kalia-panel-dress", "descriptionHe": "שמלת מידי לאירוע, עם \"כיס\" נסתר."},
            {"slug": "stride-lab-tab-sneaker", "descriptionHe": "סניקרס לנשים ליום בעיר."},
        ])

    def build(self, patch_bytes):
        return ap.build(self.base, patch_bytes, "patch.json", b"# notes\n", "R2.2")

    def test_only_description_literals_change(self):
        files = self.build(self.good())
        new = files["catalog-products-r2.2.json"].decode("utf-8").split("\n")
        old = CATALOG.split("\n")
        self.assertEqual(len(old), len(new))
        changed = [i for i, (a, b) in enumerate(zip(old, new)) if a != b]
        self.assertEqual(2, len(changed))
        self.assertTrue(all('"descriptionHe"' in old[i] for i in changed))
        self.assertIn('          "price": 249.90,', new)  # number text kept as written, not re-serialized
        doc = json.loads(files["catalog-products-r2.2.json"])
        self.assertEqual("שמלת מידי לאירוע, עם \"כיס\" נסתר.", doc["products"][0]["descriptionHe"])

    def test_briefs_are_copied_and_manifest_hashes_every_file(self):
        files = self.build(self.good())
        self.assertEqual(BRIEFS.encode("utf-8"), files["image-briefs-r2.2.json"])
        manifest = json.loads(files["MANIFEST-r2.2.json"])
        self.assertEqual("R2.2", manifest["release"])
        self.assertEqual("R2.1", manifest["basedOn"]["release"])
        listed = {e["name"]: e for e in manifest["files"]}
        self.assertEqual(set(files) - {"MANIFEST-r2.2.json"}, set(listed))
        for name, entry in listed.items():
            self.assertEqual((len(files[name]), sha(files[name])), (entry["bytes"], entry["sha256"]))

    def test_changelog_and_ledger_describe_the_change(self):
        files = self.build(self.good())
        changelog = json.loads(files["catalog-changelog-r2.1-r2.2.json"])
        self.assertEqual(["W-DRS-0001", "F-SNK-0003"], [p["modelPrefix"] for p in changelog["products"]])
        self.assertEqual("תיאור ישן של השמלה.", changelog["products"][0]["productFieldChanges"][0]["oldValue"])
        ledger = json.loads(files["description-ledger-r2.2.json"])
        self.assertEqual(2, ledger["invariants"]["productsWithChangedDescription"])
        self.assertEqual(sha(self.good()), ledger["patch"]["sha256"])

    def test_output_is_deterministic(self):
        self.assertEqual(self.build(self.good()), self.build(self.good()))

    def test_rejects_missing_extra_and_duplicate_products(self):
        cases = [
            [{"slug": "kalia-panel-dress", "descriptionHe": "טקסט."}],
            [{"slug": "kalia-panel-dress", "descriptionHe": "טקסט."}, {"slug": "stride-lab-tab-sneaker", "descriptionHe": "טקסט."},
             {"slug": "unknown-product", "descriptionHe": "טקסט."}],
            [{"slug": "kalia-panel-dress", "descriptionHe": "א."}, {"slug": "kalia-panel-dress", "descriptionHe": "ב."},
             {"slug": "stride-lab-tab-sneaker", "descriptionHe": "טקסט."}],
        ]
        for descriptions in cases:
            with self.assertRaises(ap.PatchError):
                self.build(self.patch(descriptions))

    def test_rejects_extra_fields_and_unnormalized_text(self):
        for bad in [{"slug": "kalia-panel-dress", "descriptionHe": "טקסט.", "nameHe": "x"},
                    {"slug": "kalia-panel-dress", "descriptionHe": "שני  רווחים."},
                    {"slug": "kalia-panel-dress", "descriptionHe": " "},
                    {"slug": "kalia-panel-dress", "descriptionHe": "שורה\nשנייה."}]:
            with self.assertRaises(ap.PatchError, msg=str(bad)):
                self.build(self.patch([bad, {"slug": "stride-lab-tab-sneaker", "descriptionHe": "טקסט."}]))

    def test_rejects_a_base_file_that_does_not_match_its_manifest(self):
        with open(os.path.join(self.base, "image-briefs-r2.1.json"), "ab") as f:
            f.write(b" ")
        with self.assertRaises(ap.PatchError):
            self.build(self.good())

    def test_never_overwrites_an_existing_release(self):
        out = os.path.join(self.tmp, "r2.2")
        os.makedirs(out)
        patch_file = os.path.join(self.tmp, "patch.json")
        notes = os.path.join(self.tmp, "notes.md")
        for path, data in ((patch_file, self.good()), (notes, b"# notes\n")):
            with open(path, "wb") as f:
                f.write(data)
        with self.assertRaises(ap.PatchError):
            ap.main(["--base", self.base, "--patch", patch_file, "--notes", notes, "--out", out, "--release", "R2.2"])


if __name__ == "__main__":
    unittest.main()
