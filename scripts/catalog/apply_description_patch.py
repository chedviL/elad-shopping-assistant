"""Deterministic description patch: builds a new catalog release in which ONLY products[].descriptionHe changes.

Input:
  --base       the base release folder (e.g. catalog-data/releases/r2.1, with its MANIFEST-<name>.json)
  --patch      {"formatVersion": 1, "descriptions": [{"slug", "descriptionHe"}, ...]}
  --notes      the human-written release notes (Markdown), copied byte-for-byte into the release
  --out        the new release folder (must not exist yet: a release is never overwritten)
  --release    the new release name, e.g. R2.2

Output (in --out), all byte-for-byte reproducible from the same inputs:
  catalog-products-<r>.json        the base catalog with the description string literals replaced in place;
                                   every other byte of the file is unchanged
  image-briefs-<r>.json            byte-identical copy of the base briefs
  catalog-changelog-<b>-<r>.json   one entry per changed product (old and new value)
  description-ledger-<r>.json      provenance: input hashes, applier version, invariants that were checked
  RELEASE-NOTES-<r>.md             copy of --notes
  MANIFEST-<r>.json                sha256 and size of every file above

Refuses (exit 1) instead of guessing: a base file that does not match its MANIFEST, a patch that does not
cover exactly the base products, duplicate slugs, extra fields, empty or non-normalized text, or any
difference other than descriptionHe after the rewrite. Standard library only. Usage:

  python -I scripts/catalog/apply_description_patch.py --base catalog-data/releases/r2.1 \
      --patch catalog-data/patches/catalog-descriptions-refined.json \
      --notes <notes.md> --out catalog-data/releases/r2.2 --release R2.2
"""
import argparse
import decimal
import hashlib
import json
import os
import re
import sys
import unicodedata

APPLIER_VERSION = "1.0.0"
DESCRIPTION_LINE = re.compile(r'^( *)"descriptionHe": ("(?:[^"\\]|\\.)*")(,?)$')


class PatchError(Exception):
    """The inputs are not what the patch expects. Never repaired silently."""


def sha256(data):
    return hashlib.sha256(data).hexdigest()


def dumps(obj):
    return (json.dumps(obj, ensure_ascii=False, indent=2) + "\n").encode("utf-8")


def load_json(data, what):
    try:
        return json.loads(data.decode("utf-8"), parse_float=decimal.Decimal)
    except (UnicodeDecodeError, ValueError) as e:
        raise PatchError(f"{what} is not valid UTF-8 JSON: {e}") from e


def suffix(release):
    """'R2.1' -> 'r2.1' (the file-name form used by the releases)."""
    if not re.fullmatch(r"R\d+(\.\d+)?", release):
        raise PatchError(f"Release name '{release}' must look like R2 or R2.2.")
    return release.lower()


def model_prefix(product):
    return "-".join(product["variants"][0]["sku"].split("-")[:3])


# ---------------------------------------------------------------------------------------------- checks
def check_base(base_dir):
    """Reads the base release and verifies every file listed in its MANIFEST (size and sha256)."""
    manifests = [n for n in os.listdir(base_dir) if re.fullmatch(r"MANIFEST-r[\d.]+\.json", n)]
    if len(manifests) != 1:
        raise PatchError(f"{base_dir}: expected exactly one MANIFEST-*.json, found {manifests}.")
    manifest_name = manifests[0]
    with open(os.path.join(base_dir, manifest_name), "rb") as f:
        manifest_bytes = f.read()
    manifest = load_json(manifest_bytes, manifest_name)
    files = {}
    for entry in manifest["files"]:
        with open(os.path.join(base_dir, entry["name"]), "rb") as f:
            data = f.read()
        if len(data) != entry["bytes"] or sha256(data) != entry["sha256"]:
            raise PatchError(f"{entry['name']} does not match {manifest_name} (size or sha256 differs).")
        files[entry["name"]] = data
    products_name = manifest["importFiles"]["products"]
    briefs_name = manifest["importFiles"]["briefs"]
    return {
        "release": manifest["release"],
        "manifest": manifest,
        "manifestName": manifest_name,
        "manifestSha256": sha256(manifest_bytes),
        "productsName": products_name,
        "products": files[products_name],
        "briefsName": briefs_name,
        "briefs": files[briefs_name],
    }


def check_patch(patch, base_products):
    if set(patch) != {"formatVersion", "descriptions"} or patch["formatVersion"] != 1:
        raise PatchError("Patch must be {formatVersion: 1, descriptions: [...]} with no other fields.")
    descriptions = patch["descriptions"]
    problems = []
    seen = {}
    for i, d in enumerate(descriptions):
        if not isinstance(d, dict) or set(d) != {"slug", "descriptionHe"}:
            problems.append(f"descriptions[{i}]: exactly the fields slug and descriptionHe are required")
            continue
        slug, text = d["slug"], d["descriptionHe"]
        if slug in seen:
            problems.append(f"descriptions[{i}]: duplicate slug {slug}")
        seen[slug] = text
        if not isinstance(text, str) or not text.strip():
            problems.append(f"{slug}: empty descriptionHe")
        elif text != unicodedata.normalize("NFC", text) or text != text.strip() or re.search(r"\s{2,}|[\r\n\t]", text):
            problems.append(f"{slug}: descriptionHe is not normalized (NFC, single spaces, no line breaks, trimmed)")
    base_slugs = [p["slug"] for p in base_products]
    missing = sorted(set(base_slugs) - set(seen))
    extra = sorted(set(seen) - set(base_slugs))
    if missing:
        problems.append(f"missing products: {missing}")
    if extra:
        problems.append(f"unknown products: {extra}")
    if problems:
        raise PatchError("Patch rejected:\n  " + "\n  ".join(problems))
    return seen


# ---------------------------------------------------------------------------------------------- rewrite
def rewrite(products_bytes, base_products, new_by_slug):
    """Replaces each product's descriptionHe string literal in place; every other byte stays identical."""
    lines = products_bytes.decode("utf-8").split("\n")
    positions = [i for i, line in enumerate(lines) if DESCRIPTION_LINE.match(line)]
    if len(positions) != len(base_products):
        raise PatchError(f"Expected {len(base_products)} descriptionHe lines, found {len(positions)}.")
    for index, (line_no, product) in enumerate(zip(positions, base_products)):
        indent, literal, comma = DESCRIPTION_LINE.match(lines[line_no]).groups()
        if json.loads(literal) != product["descriptionHe"]:
            raise PatchError(f"descriptionHe line {index} does not belong to product {product['slug']}.")
        new_literal = json.dumps(new_by_slug[product["slug"]], ensure_ascii=False)
        lines[line_no] = f'{indent}"descriptionHe": {new_literal}{comma}'
    return "\n".join(lines).encode("utf-8")


def verify(base_doc, new_bytes, new_by_slug):
    """The full structural comparison: identical documents except products[i].descriptionHe."""
    new_doc = load_json(new_bytes, "rewritten catalog")
    if [p["slug"] for p in new_doc["products"]] != [p["slug"] for p in base_doc["products"]]:
        raise PatchError("Product order or slugs changed.")
    strip = lambda doc: {**doc, "products": [{k: v for k, v in p.items() if k != "descriptionHe"} for p in doc["products"]]}
    if strip(new_doc) != strip(base_doc):
        raise PatchError("A field other than descriptionHe differs after the rewrite.")
    for p in new_doc["products"]:
        if p["descriptionHe"] != new_by_slug[p["slug"]]:
            raise PatchError(f"{p['slug']}: the rewritten description is not the patch value.")
    if [list(p) for p in new_doc["products"]] != [list(p) for p in base_doc["products"]]:
        raise PatchError("Field order changed.")
    return new_doc


# ---------------------------------------------------------------------------------------------- build
def build(base_dir, patch_bytes, patch_name, notes_bytes, release):
    """Returns {file name: bytes} for the new release. Pure apart from reading base_dir."""
    r = suffix(release)
    base = check_base(base_dir)
    b = suffix(base["release"])
    base_doc = load_json(base["products"], base["productsName"])
    patch = load_json(patch_bytes, patch_name)
    new_by_slug = check_patch(patch, base_doc["products"])

    new_products = rewrite(base["products"], base_doc["products"], new_by_slug)
    verify(base_doc, new_products, new_by_slug)

    changed = [p for p in base_doc["products"] if p["descriptionHe"] != new_by_slug[p["slug"]]]
    changelog = {
        "from": base["release"],
        "to": release,
        "contractVersion": base["manifest"]["contractVersion"],
        "productsScope": "changed products only; the only changed field is descriptionHe",
        "slugRenames": {},
        "modelPrefixChanges": [],
        "addedSkuCount": 0,
        "removedSkuCount": 0,
        "retainedSkuFieldChanges": 0,
        "briefsChanged": False,
        "products": [
            {
                "modelPrefix": model_prefix(p),
                "slug": p["slug"],
                "productFieldChanges": [
                    {"op": "replace", "path": "/descriptionHe", "oldValue": p["descriptionHe"],
                     "value": new_by_slug[p["slug"]]}
                ],
                "reason": ["Commercial and semantic rewrite of the description by the external model "
                           f"({patch_name}); reviewed before release. No other field changed."],
            }
            for p in changed
        ],
    }
    ledger = {
        "release": release,
        "basedOn": {"release": base["release"], "manifest": base["manifestName"],
                    "manifestSha256": base["manifestSha256"]},
        "applier": {"script": "scripts/catalog/apply_description_patch.py", "version": APPLIER_VERSION},
        "patch": {"file": patch_name, "bytes": len(patch_bytes), "sha256": sha256(patch_bytes),
                  "producer": "external model", "entries": len(patch["descriptions"])},
        "invariants": {
            "productCount": len(base_doc["products"]),
            "productsWithChangedDescription": len(changed),
            "fieldsChangedOtherThanDescriptionHe": 0,
            "productOrderUnchanged": True,
            "bytesOutsideDescriptionLiteralsUnchanged": True,
            "briefsByteIdentical": True,
        },
        "baseCatalogSha256": sha256(base["products"]),
        "catalogSha256": sha256(new_products),
        "briefsSha256": sha256(base["briefs"]),
        "descriptions": [
            {"slug": p["slug"], "oldSha256": sha256(p["descriptionHe"].encode("utf-8")),
             "newSha256": sha256(new_by_slug[p["slug"]].encode("utf-8")),
             "oldLength": len(p["descriptionHe"]), "newLength": len(new_by_slug[p["slug"]])}
            for p in base_doc["products"]
        ],
        "note": f"Statistics, coverage evidence and generation history of {base['release']} and earlier "
                "releases remain valid: no field other than descriptionHe changed.",
    }
    files = {
        f"catalog-products-{r}.json": new_products,
        f"image-briefs-{r}.json": base["briefs"],
        f"catalog-changelog-{b}-{r}.json": dumps(changelog),
        f"description-ledger-{r}.json": dumps(ledger),
        f"RELEASE-NOTES-{r}.md": notes_bytes,
    }
    manifest = {
        "release": release,
        "contractVersion": base["manifest"]["contractVersion"],
        "contractSha256": base["manifest"]["contractSha256"],
        "contractSha256Note": base["manifest"].get("contractSha256Note"),
        "basedOn": {"release": base["release"], "manifest": base["manifestName"],
                    "manifestSha256": base["manifestSha256"], "catalogSha256": sha256(base["products"]),
                    "briefsSha256": sha256(base["briefs"])},
        "hashAlgorithm": "SHA-256",
        "hashScope": "Exact file bytes. The digest of this manifest is reported separately to avoid a self-reference.",
        "products": base["manifest"]["products"],
        "skus": base["manifest"]["skus"],
        "imageBriefs": base["manifest"]["imageBriefs"],
        "importFiles": {"products": f"catalog-products-{r}.json", "briefs": f"image-briefs-{r}.json"},
        "files": [{"name": n, "bytes": len(d), "sha256": sha256(d)} for n, d in files.items()],
    }
    if manifest["contractSha256Note"] is None:
        del manifest["contractSha256Note"]
    files[f"MANIFEST-{r}.json"] = dumps(manifest)
    return files


def main(argv):
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--base", required=True)
    ap.add_argument("--patch", required=True)
    ap.add_argument("--notes", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--release", required=True)
    args = ap.parse_args(argv)
    if os.path.exists(args.out):
        raise PatchError(f"{args.out} already exists; a release is never overwritten.")
    with open(args.patch, "rb") as f:
        patch_bytes = f.read()
    with open(args.notes, "rb") as f:
        notes_bytes = f.read()
    files = build(args.base, patch_bytes, os.path.basename(args.patch), notes_bytes, args.release)
    os.makedirs(args.out)
    for name, data in files.items():
        with open(os.path.join(args.out, name), "wb") as f:
            f.write(data)
    manifest_name = f"MANIFEST-{suffix(args.release)}.json"
    print(f"{args.release}: {len(files)} files written to {args.out}")
    print(f"{manifest_name} sha256 {sha256(files[manifest_name])}")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main(sys.argv[1:]))
    except PatchError as e:
        print(f"error: {e}", file=sys.stderr)
        sys.exit(1)
