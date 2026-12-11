"""Ad-hoc independent catalog oracle for labelling live turns (R2.2 file of the package; no product code).

    uv run python live/oracle.py "<python expression using q(...)/p(...)>"
q(cat=, color=, family=, size=, lte=, lt=, eq=, gte=, attrs={k: v}, stock=1) -> matching products (recommendable SKUs:
active, stock >= stock) with their matching SKUs; p(slug) -> one product with all SKUs.
Category matches the category or any descendant (primary or additional categories), product active.
"""
import json
import sys
from decimal import Decimal

sys.path.insert(0, ".")
from evalrunner.package import Package  # noqa: E402

P = Package.load() if hasattr(Package, "load") else Package()
C = P.catalog
PARENTS = P.registry["parents"]
FAMILY = P.registry["colors"]


def under(cat: str, root: str) -> bool:
    while cat and cat != "—":
        if cat == root:
            return True
        cat = PARENTS.get(cat, "—")
    return False


def eff(v):
    return Decimal(v["salePrice"]) if v.get("salePrice") else Decimal(v["price"])


def q(cat=None, color=None, family=None, size=None, lte=None, lt=None, eq=None, gte=None, attrs=None, stock=1, show=True):
    out = []
    for x in C["products"]:
        if not x["isActive"]:
            continue
        cats = [x["primaryCategorySlug"], *(x.get("additionalCategorySlugs") or [])]
        if cat and not any(under(c, cat) for c in cats):
            continue
        ok_attr = True
        for k, v in (attrs or {}).items():
            a = x["attributes"].get(k)
            if isinstance(a, list):
                ok_attr &= (v in a) if not isinstance(v, list) else bool(set(v) & set(a))
            else:
                ok_attr &= a == v
        if not ok_attr:
            continue
        skus = []
        for v in x["variants"]:
            if not v["isActive"] or v["stockQuantity"] < stock:
                continue
            if color and v["colorCode"] not in ([color] if isinstance(color, str) else color):
                continue
            if family and FAMILY.get(v["colorCode"]) != family:
                continue
            if size and f"{v['sizeSystem']}:{v['sizeLabel']}" not in ([size] if isinstance(size, str) else size):
                continue
            e = eff(v)
            if (lte is not None and e > Decimal(str(lte))) or (lt is not None and e >= Decimal(str(lt))) or \
               (eq is not None and e != Decimal(str(eq))) or (gte is not None and e < Decimal(str(gte))):
                continue
            skus.append(f"{v['sku']}:{e}:{v['stockQuantity']}")
        if skus:
            out.append((x["slug"], x["nameHe"], skus))
    if show:
        print(len(out), "products")
        for o in out:
            print(" ", o[0], o[1], o[2][:6], "…" if len(o[2]) > 6 else "")
    return out


def p(slug):
    x = next(y for y in C["products"] if y["slug"] == slug)
    print(x["slug"], x["nameHe"], x["primaryCategorySlug"], x["isActive"], json.dumps(x["attributes"], ensure_ascii=False))
    for v in x["variants"]:
        print("  ", v["sku"], v["colorCode"], v["sizeLabel"], v["price"], v.get("salePrice"), v["stockQuantity"], v["isActive"])
    return x


if __name__ == "__main__":
    for expr in sys.argv[1:]:
        print(">>>", expr)
        eval(expr)
