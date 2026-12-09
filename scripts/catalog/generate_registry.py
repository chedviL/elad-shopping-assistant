"""Deterministic catalog registry generator (contract v2.1).

Reads the catalog contract (docs/CATALOG_GENERATION_REVIEW.md) and writes, byte-for-byte reproducibly:

  catalog-registry.json        colors, sizes, attribute definitions and categories in the import format
                               (formatVersion 1, every field explicit, products: []). Contract §2, §3, §6-§8.
  catalog-rules.json           contract tables the validator needs and that are not import data:
                               SKU leaf codes, brands, color skuAbbr, price ranges, tier bands,
                               the exact product distribution and collection minimums. Contract §3-§5, §7, §10.
  catalog-products.schema.json the JSON Schema of a products file (contract §12.3, draft 2020-12).
  REGISTRY-MANIFEST.json       contract hash, generator version and sha256 of every generated file.

No LLM, no randomness, no network: the same contract bytes always give the same output bytes.
Standard library only. Usage:

  python -I scripts/catalog/generate_registry.py --contract docs/CATALOG_GENERATION_REVIEW.md \
      --out catalog-data/registry/contract-2.1
"""
import argparse
import hashlib
import json
import os
import re
import sys

GENERATOR_VERSION = "1.1.0"
CONTRACT_VERSION = "2.1"
SIZE_SYSTEM_ORDER = ["clothing_alpha", "clothing_eu", "kids_eu", "footwear_eu"]
ROOTS_WITH_ATTRIBUTES = ["clothing", "footwear", "bags", "accessories"]


class ContractError(Exception):
    """The contract text does not have the expected shape. Never guessed around."""


# ------------------------------------------------------------------------------------------- parsing helpers
def _cells(line):
    return [p.strip() for p in line.strip().strip("|").split("|")]


def _plain(s):
    return s.replace("`", "").replace("**", "").replace("‏", "").strip()


def _section(text, start, end):
    try:
        i = text.index(start)
        return text[i:text.index(end, i + 1)]
    except ValueError as e:
        raise ContractError(f"section not found: {start!r} .. {end!r}") from e


def _table(block, header_prefix):
    rows, started = [], False
    for line in block.splitlines():
        if not started:
            started = line.startswith(header_prefix)
            continue
        if re.match(r"^\|[-:| ]+\|$", line):
            continue
        if not line.startswith("|"):
            break
        rows.append(_cells(line))
    if not rows:
        raise ContractError(f"table not found or empty: {header_prefix!r}")
    return rows


def _count(cell):
    """'10 (2)' -> (10, 2); '—' -> (0, 0); '2 (ילקוטים)' -> (2, 0)."""
    c = _plain(cell)
    if c in ("—", ""):
        return 0, 0
    m = re.match(r"^(\d+)(?:\s*\((\d+)\))?", c)
    if not m:
        raise ContractError(f"bad count cell {cell!r}")
    return int(m.group(1)), int(m.group(2) or 0)


def _range(cell):
    c = _plain(cell)
    if c in ("—", ""):
        return None
    lo, hi = [x.strip() for x in c.split("–")]
    return [lo, hi]


# ------------------------------------------------------------------------------------------- contract model
def parse_contract(text):
    c = {}

    # §3 categories and attribute assignments
    sec3 = _section(text, "## 3. היררכיית הקטגוריות המלאה", "### 3.1")
    root_attrs = {}
    for root in ROOTS_WITH_ATTRIBUTES:
        m = re.search(r"- `" + root + r"`: ‏?(.+?)\.\n", sec3)
        if not m:
            raise ContractError(f"root attributes for {root} not found")
        items = [x.strip() for x in m.group(1).split(",")]
        root_attrs[root] = [(x.replace("\\*", "").replace("\\", ""), x.endswith("\\*")) for x in items]
    categories = []
    for r in _table(sec3, "| # | slug"):
        _, slug, name, parent, order, leaf, code, sizes, extra = r[:9]
        sizes_c = _plain(sizes)
        if sizes_c == "↑":
            allowed = None
        elif sizes_c == "[]":
            allowed = []
        else:
            allowed = [s.replace("🔧", "").strip() for s in sizes_c.split(",")]
        extra_c = _plain(extra)
        extras = [] if extra_c in ("—", "") or "ראו" in extra_c else [x.strip() for x in extra_c.split(",")]
        categories.append({
            "slug": _plain(slug),
            "parent": None if _plain(parent) in ("—", "") else _plain(parent),
            "nameHe": re.sub(r"\s*\(.*\)$", "", _plain(name)).strip(),
            "displayOrder": int(order),
            "isActive": "isActive: false" not in name,
            "leaf": leaf.strip() == "✔",
            "code": _plain(code) or None,
            "allowedSizeSystems": allowed,
            "extraAttributes": extras,
        })
    c["categories"], c["rootAttributes"] = categories, root_attrs

    # §4 distribution: per leaf, products per audience code. M excludes U everywhere in the output.
    sec4 = _section(text, "## 4. חלוקה מדויקת של 300 המוצרים", "### 4.4")
    dist = {}
    for header in ("| עלה | נשים W", "| עלה | W | M (מתוכם U)"):
        for r in _table(sec4, header):
            leaf = _plain(r[0])
            if leaf.startswith("סה"):
                continue
            w, _ = _count(r[1])
            m_total, u = _count(r[2])
            g, _ = _count(r[3])
            b, _ = _count(r[4])
            dist[leaf] = {"W": w, "M": m_total - u, "U": u, "G": g, "B": b, "K": 0}
    for r in _table(sec4, "| עלה | W | M | U | G | B | K"):
        leaf = _plain(r[0])
        if leaf.startswith("סה"):
            continue
        dist[leaf] = dict(zip(["W", "M", "U", "G", "B", "K"], (_count(x)[0] for x in r[1:7])))
    c["distribution"] = dist

    sec44 = _section(text, "### 4.4", "## 5. מותגים")
    m = re.search(r"\| מוצרים בקולקציה אחת לפחות \| (\d+)–(\d+)\. (.+?) \|", sec44)
    if not m:
        raise ContractError("collection minimums row not found")
    c["collections"] = {
        "productsInAtLeastOne": [int(m.group(1)), int(m.group(2))],
        "minimumPerCollection": {k: int(v) for k, v in re.findall(r"‏?([a-z-]+) ≥(\d+)", m.group(3))},
    }
    m2 = re.search(r"\| מוצרים בשתי קולקציות לפחות \| ≥(\d+) \|", sec44)
    if not m2:
        raise ContractError("two-collections row not found")
    c["collections"]["productsInAtLeastTwo"] = int(m2.group(1))

    # §5 brands
    sec5 = _section(text, "## 5. מותגים", "## 6. Attribute Registry")
    brands = {}
    for r in _table(sec5, "| code | labelHe"):
        code, label, tier, leaves, aud, _design, target = r[:7]
        brands[_plain(code)] = {
            "labelHe": label.strip(),
            "tier": tier.strip(),
            "leavesRaw": leaves.strip(),
            "audiences": [a.strip() for a in aud.split(",")],
            "target": [int(x) for x in re.findall(r"\d+", target)],
        }
    c["brands"] = brands

    # §6.1 attributes + §6.2 descriptions and synonyms
    sec61 = _section(text, "### 6.1 טבלת המאפיינים", "### 6.2")
    attrs = {}
    for r in _table(sec61, "| # | key"):
        _, key, label, typ, values, _rng, _nature, f, s, _assign, order = r[:11]
        key, typ_c = _plain(key), _plain(typ)
        unit = None
        if "," in typ_c:
            typ_c, unit = [x.strip() for x in typ_c.split(",", 1)]
        allowed = None
        if typ_c in ("enum", "enum_list") and key != "brand":
            allowed = []
            for pair in values.split(","):
                v, lbl = pair.strip().split("=", 1)
                allowed.append({"value": _plain(v), "labelHe": lbl.strip()})
        attrs[key] = {"key": key, "labelHe": label.strip(), "dataType": typ_c, "unit": unit,
                      "allowedValues": allowed, "isFilterable": f.strip() == "✔",
                      "isSearchable": s.strip() == "✔", "order": int(order)}
    if "brand" not in attrs:
        raise ContractError("brand attribute missing")
    attrs["brand"]["allowedValues"] = [{"value": k, "labelHe": b["labelHe"]} for k, b in brands.items()]
    sec62 = _section(text, "### 6.2 תיאורים", "**הגדרות הסולמות**")
    for r in _table(sec62, "| key | description"):
        key, desc, syn = r[:3]
        attrs[_plain(key)]["description"] = desc.strip()
        attrs[_plain(key)]["synonyms"] = json.loads(syn.strip())
    missing = [k for k, a in attrs.items() if "description" not in a]
    if missing:
        raise ContractError(f"attributes without description/synonyms: {missing}")
    c["attributes"] = attrs

    # §7 colors
    sec7 = _section(text, "## 7. מילון צבעים", "## 8. מערכות מידות")
    colors = {}
    for r in _table(sec7, "| code | nameHe"):
        code, name, fam, hexc, abbr = r[:5]
        colors[code.strip()] = {"nameHe": name.strip(), "colorFamily": fam.strip(), "hexCode": hexc.strip(),
                                "skuAbbr": abbr.strip()}
    c["colors"] = colors
    fams = re.search(r"14 משפחות סגורות\*\*: (.+?)\.\n", sec7)
    if not fams:
        raise ContractError("color families not found")
    c["colorFamilies"] = [_plain(x) for x in fams.group(1).split(",")]

    # §8 sizes
    sec8 = _section(text, "## 8. מערכות מידות", "## 9. יחידות")
    sizes = {}
    for r in _table(sec8, "| מערכת | שימוש"):
        system = _plain(r[0])
        if system not in SIZE_SYSTEM_ORDER:
            continue
        if system == "footwear_eu":
            m = re.match(r"(\d+)…(\d+) בשלמים, sortOrder = מידה×10", _plain(r[2]))
            if not m:
                raise ContractError("footwear_eu size rule not recognized")
            sizes[system] = [(str(n), n * 10) for n in range(int(m.group(1)), int(m.group(2)) + 1)]
        else:
            sizes[system] = [(a.strip(), int(b.strip())) for a, b in (p.split("→") for p in r[2].split(","))]
    c["sizes"] = sizes

    # §10.1 prices and tier bands
    sec10 = _section(text, "### 10.1 טווחי מחיר", "**כללי מחיר:**")
    bands = {t: [int(a), int(b)] for t, a, b in re.findall(r"\*\*(value|mid|premium):\*\* ‏?(\d+)–(\d+)%", sec10)}
    if set(bands) != {"value", "mid", "premium"}:
        raise ContractError("tier bands not found")
    prices = {}
    for r in _table(sec10, "| עלה | מבוגרים"):
        l1, a1, k1, _, l2, a2, k2 = r[:7]
        for leaf, adult, kids in ((l1, a1, k1), (l2, a2, k2)):
            if _plain(leaf):
                prices[_plain(leaf)] = {"adult": _range(adult), "kids": _range(kids)}
    c["prices"], c["tierBands"] = prices, bands

    # §12.3 products file JSON Schema
    sec12 = _section(text, "### 12.3 JSON Schema", "## 13.")
    m = re.search(r"```json\n(.+?)\n```", sec12, re.S)
    if not m:
        raise ContractError("JSON Schema block not found")
    c["schema"] = json.loads(m.group(1))
    return c


def _root_of(by_slug, slug):
    while by_slug[slug]["parent"]:
        slug = by_slug[slug]["parent"]
    return slug


def _subtree(categories, slug):
    out = {slug}
    for x in categories:
        if x["parent"] in out and x["slug"] not in out:
            out.add(x["slug"])
    return out


def brand_leaves(c):
    """Expands 'כל עלי הביגוד חוץ מ-heels, וגם …' into an explicit, sorted leaf list."""
    by = {x["slug"]: x for x in c["categories"]}
    clothing = {x["slug"] for x in c["categories"] if x["code"] and _root_of(by, x["slug"]) == "clothing"}
    out = {}
    for code, b in c["brands"].items():
        raw = b["leavesRaw"]
        if raw.startswith("כל עלי הביגוד"):
            leaves = set(clothing) | {x.strip() for x in raw.split("וגם", 1)[1].split(",")}
            leaves.discard("heels")
        else:
            leaves = {x.strip() for x in raw.split(",")}
        unknown = leaves - {x["slug"] for x in c["categories"] if x["code"]}
        if unknown:
            raise ContractError(f"brand {code} lists unknown leaves {sorted(unknown)}")
        out[code] = sorted(leaves)
    return out


# ------------------------------------------------------------------------------------------- outputs
def build_registry(c):
    attrs = c["attributes"]
    order = {k: a["order"] for k, a in attrs.items()}

    def assignment(keys_required):
        for key, _ in keys_required:
            if key not in attrs:
                raise ContractError(f"category assigns unknown attribute {key}")
        return [{"key": k, "isRequired": req, "displayOrder": order[k]} for k, req in keys_required]

    categories = []
    for x in c["categories"]:
        if x["slug"] in c["rootAttributes"]:
            assigned = assignment(c["rootAttributes"][x["slug"]])
        elif x["extraAttributes"]:
            assigned = assignment([(k, False) for k in x["extraAttributes"]])
        else:
            assigned = None
        categories.append({
            "slug": x["slug"], "parentSlug": x["parent"], "nameHe": x["nameHe"], "descriptionHe": None,
            "displayOrder": x["displayOrder"], "isActive": x["isActive"],
            "allowedSizeSystems": x["allowedSizeSystems"], "attributes": assigned,
        })
    return {
        "formatVersion": 1,
        "colors": [{"code": k, "nameHe": v["nameHe"], "colorFamily": v["colorFamily"], "hexCode": v["hexCode"]}
                   for k, v in c["colors"].items()],
        "sizes": [{"sizeSystem": s, "label": lbl, "sortOrder": so}
                  for s in SIZE_SYSTEM_ORDER for lbl, so in c["sizes"][s]],
        "attributeDefinitions": [
            {"key": a["key"], "labelHe": a["labelHe"], "description": a["description"], "dataType": a["dataType"],
             "allowedValues": a["allowedValues"], "unit": a["unit"], "synonyms": a["synonyms"],
             "isFilterable": a["isFilterable"], "isSearchable": a["isSearchable"]}
            for a in sorted(attrs.values(), key=lambda a: a["order"])],
        "categories": categories,
        "products": [],
    }


def build_rules(c, contract_sha):
    by = {x["slug"]: x for x in c["categories"]}
    leaves = brand_leaves(c)
    return {
        "rulesVersion": 1,
        "contractVersion": CONTRACT_VERSION,
        "contractSha256Lf": contract_sha,
        "leafCodes": {x["slug"]: x["code"] for x in c["categories"] if x["code"]},
        "collections": sorted(_subtree(c["categories"], "collections") - {"collections"}),
        "colorSkuAbbr": {k: v["skuAbbr"] for k, v in c["colors"].items()},
        "colorFamilies": c["colorFamilies"],
        "brands": {k: {"labelHe": b["labelHe"], "tier": b["tier"], "leaves": leaves[k], "audiences": b["audiences"],
                       "targetProducts": b["target"]} for k, b in c["brands"].items()},
        "tierBandsPercent": c["tierBands"],
        "prices": c["prices"],
        "distribution": c["distribution"],
        "collectionTargets": c["collections"],
        "roots": {x["slug"]: _root_of(by, x["slug"]) for x in c["categories"]},
    }


def dumps(obj):
    return json.dumps(obj, ensure_ascii=False, indent=2) + "\n"


def sha256_text(s):
    return hashlib.sha256(s.encode("utf-8")).hexdigest()


def generate(contract_bytes):
    """Returns {file name: text}. Pure function of the contract bytes."""
    text = contract_bytes.decode("utf-8").replace("\r\n", "\n")
    contract_sha = sha256_text(text)
    c = parse_contract(text)
    files = {
        "catalog-registry.json": dumps(build_registry(c)),
        "catalog-rules.json": dumps(build_rules(c, contract_sha)),
        "catalog-products.schema.json": dumps(c["schema"]),
    }
    manifest = {
        "generator": "scripts/catalog/generate_registry.py",
        "generatorVersion": GENERATOR_VERSION,
        "contractVersion": CONTRACT_VERSION,
        "contractSha256Lf": contract_sha,
        # The same text with CRLF line endings (how a Windows checkout or an external delivery may record it).
        "contractSha256Crlf": sha256_text(text.replace("\n", "\r\n")),
        "contractSha256Raw": hashlib.sha256(contract_bytes).hexdigest(),
        "files": [{"file": k, "bytes": len(v.encode("utf-8")), "sha256": sha256_text(v)} for k, v in files.items()],
    }
    files["REGISTRY-MANIFEST.json"] = dumps(manifest)
    return files


def main(argv):
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--contract", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--check", action="store_true", help="do not write; fail if the files on disk differ")
    args = ap.parse_args(argv)
    with open(args.contract, "rb") as f:
        files = generate(f.read())
    if args.check:
        stale = []
        for name, content in files.items():
            path = os.path.join(args.out, name)
            if not os.path.exists(path) or open(path, "rb").read() != content.encode("utf-8"):
                stale.append(name)
        print("up to date" if not stale else "differs: " + ", ".join(stale))
        return 1 if stale else 0
    os.makedirs(args.out, exist_ok=True)
    for name, content in files.items():
        with open(os.path.join(args.out, name), "w", encoding="utf-8", newline="\n") as f:
            f.write(content)
    reg = json.loads(files["catalog-registry.json"])
    print(f"colors={len(reg['colors'])} sizes={len(reg['sizes'])} attributes={len(reg['attributeDefinitions'])} "
          f"categories={len(reg['categories'])}")
    for entry in json.loads(files["REGISTRY-MANIFEST.json"])["files"]:
        print(f"  {entry['sha256']}  {entry['file']}")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main(sys.argv[1:]))
    except ContractError as e:
        print(f"contract error: {e}", file=sys.stderr)
        sys.exit(2)
