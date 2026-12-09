"""Tests for generate_registry.py (standard library unittest).

Run:  python -I scripts/catalog/test_generate_registry.py
The contract (docs/CATALOG_GENERATION_REVIEW.md) is part of the repository. If it is missing the tests FAIL, never skip:
a silent skip would hide that the registry can no longer be reproduced.
"""
import hashlib
import json
import os
import sys
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import generate_registry as gen  # noqa: E402

CONTRACT = os.path.join(HERE, "..", "..", "docs", "CATALOG_GENERATION_REVIEW.md")


# sha256 of contract v2.1 with LF line endings, as recorded in the catalog releases (R-08). Changing the contract is a
# deliberate, approved step: update this value together with the contract version.
CONTRACT_SHA256_LF = "b34ca765a4263260ad70bc56d5a8626efb9daed9df0348ad9f3276022f2d5da0"


class GenerateRegistryTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        if not os.path.exists(CONTRACT):
            raise AssertionError(f"Contract document missing: {os.path.normpath(CONTRACT)} must be in the repository.")
        with open(CONTRACT, "rb") as f:
            cls.raw = f.read()
        cls.files = gen.generate(cls.raw)
        cls.registry = json.loads(cls.files["catalog-registry.json"])
        cls.rules = json.loads(cls.files["catalog-rules.json"])

    def test_the_contract_is_the_approved_version(self):
        lf = self.raw.replace(b"\r\n", b"\n")
        self.assertEqual(CONTRACT_SHA256_LF, hashlib.sha256(lf).hexdigest())

    def test_output_is_byte_for_byte_deterministic(self):
        self.assertEqual(self.files, gen.generate(self.raw))

    def test_line_endings_of_the_contract_do_not_change_the_output(self):
        crlf = self.raw.replace(b"\r\n", b"\n").replace(b"\n", b"\r\n")
        lf = self.raw.replace(b"\r\n", b"\n")
        a, b = gen.generate(crlf), gen.generate(lf)
        for name in ("catalog-registry.json", "catalog-rules.json", "catalog-products.schema.json"):
            self.assertEqual(a[name], b[name])

    def test_registry_counts_match_the_contract(self):
        r = self.registry
        self.assertEqual((40, 56, 39, 53), (len(r["colors"]), len(r["sizes"]), len(r["attributeDefinitions"]),
                                            len(r["categories"])))
        self.assertEqual([], r["products"])
        self.assertEqual(1, r["formatVersion"])
        per_system = {}
        for s in r["sizes"]:
            per_system[s["sizeSystem"]] = per_system.get(s["sizeSystem"], 0) + 1
        self.assertEqual({"clothing_alpha": 8, "clothing_eu": 8, "kids_eu": 13, "footwear_eu": 27}, per_system)

    def test_every_import_field_is_explicit(self):
        expected = {
            "colors": {"code", "nameHe", "colorFamily", "hexCode"},
            "sizes": {"sizeSystem", "label", "sortOrder"},
            "attributeDefinitions": {"key", "labelHe", "description", "dataType", "allowedValues", "unit", "synonyms",
                                     "isFilterable", "isSearchable"},
            "categories": {"slug", "parentSlug", "nameHe", "descriptionHe", "displayOrder", "isActive",
                           "allowedSizeSystems", "attributes"},
        }
        for collection, fields in expected.items():
            for item in self.registry[collection]:
                self.assertEqual(fields, set(item), f"{collection}: {item}")

    def test_parents_come_before_children_and_units_are_canonical(self):
        seen = set()
        for c in self.registry["categories"]:
            self.assertTrue(c["parentSlug"] is None or c["parentSlug"] in seen, c["slug"])
            seen.add(c["slug"])
        units = {a["unit"] for a in self.registry["attributeDefinitions"] if a["unit"]}
        self.assertEqual({"cm", "l", "g", "in"}, units)

    def test_rules_match_the_contract_targets(self):
        d = self.rules["distribution"]
        self.assertEqual(36, len(d))
        self.assertEqual(300, sum(sum(v.values()) for v in d.values()))
        self.assertEqual(30, sum(v["U"] for v in d.values()))
        self.assertEqual(4, sum(v["K"] for v in d.values()))
        self.assertEqual(set(self.rules["leafCodes"]), set(self.rules["prices"]))
        self.assertEqual(16, len(self.rules["brands"]))
        self.assertNotIn("heels", self.rules["brands"]["keshet_kids"]["leaves"])
        abbr = list(self.rules["colorSkuAbbr"].values())
        self.assertEqual(len(abbr), len(set(abbr)))

    def test_manifest_records_the_contract_hash_for_both_line_endings(self):
        manifest = json.loads(self.files["REGISTRY-MANIFEST.json"])
        lf = self.raw.replace(b"\r\n", b"\n")
        self.assertEqual(gen.hashlib.sha256(lf).hexdigest(), manifest["contractSha256Lf"])
        self.assertEqual(gen.hashlib.sha256(lf.replace(b"\n", b"\r\n")).hexdigest(), manifest["contractSha256Crlf"])

    def test_a_contract_with_a_missing_table_fails_loudly(self):
        broken = self.raw.decode("utf-8").replace("| code | nameHe", "| kode | nameHe").encode("utf-8")
        with self.assertRaises(gen.ContractError):
            gen.generate(broken)


if __name__ == "__main__":
    unittest.main(verbosity=2)
