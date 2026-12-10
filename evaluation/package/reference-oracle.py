"""Standalone snapshot oracle. No application imports. Python 3.10+."""
from decimal import Decimal as D
from pathlib import Path
import json,hashlib,sys
root=Path(__file__).resolve().parent
def read(n):return json.loads((root/n).read_text(encoding='utf8'),parse_float=D)
reg=read('registry.json')
raw=(root/'catalog.json').read_bytes()
assert hashlib.sha256(raw).hexdigest()==reg['sha256']
P=json.loads(raw,parse_float=D)['products']
def path(c):
    seen=set()
    while c and c!='—':
        if c in seen:raise ValueError('cycle')
        seen.add(c)
        c=reg['parents'][c]
    return set() if 'archive' in seen else seen
def rows():
    for p in P:
        cats=path(p['primaryCategorySlug'])
        if not p['isActive'] or not cats:continue
        for a in p['additionalCategorySlugs'] or []:cats.update(path(a))
        for v in p['variants']:
            if not v['isActive'] or v['stockQuantity']<1:continue
            price=D(v['price'])
            sale=v['salePrice']
            assert sale is None or D(sale)<=price
            yield dict(p['attributes'],category=cats,product=p['slug'],sku=v['sku'],color=v['colorCode'],
                family=reg['colors'].get(v['colorCode']),size=v['sizeSystem']+':'+v['sizeLabel'] if v['sizeSystem'] else None,
                price=D(sale) if sale is not None else price,sale=sale is not None and sale<price,stock=v['stockQuantity'])
R=list(rows())
def match(r,c):
    key,op,x=c
    y=r.get(key)
    if y is None:return False
    if key=='category':return x in y
    if isinstance(y,(int,D)) and not isinstance(y,bool):
        if op=='in':x=list(map(D,x))
        else:x=D(x)
    return {'eq':lambda:y==x,'neq':lambda:y!=x,'in':lambda:y in x,
        'lt':lambda:y<x,'lte':lambda:y<=x,'gt':lambda:y>x,'gte':lambda:y>=x,
        'contains':lambda:x in y,'not_contains':lambda:x not in y,
        'contains_any':lambda:bool(set(y)&set(x)),'contains_all':lambda:set(x)<=set(y)}[op]()
def solve(q):
    groups={}
    for r in R:
        if any(all(match(r,c) for c in b) for b in q['branches']):
            groups.setdefault(r['product'],{})[r['sku']]=r['price']
    out={'products':sorted(groups),'skus':sorted(s for g in groups.values() for s in g),
         'productCount':len(groups),'skuCount':sum(map(len,groups.values()))}
    if 'sort' in q:
        desc=q['sort']=='desc'
        best={k:(max if desc else min)(g.values()) for k,g in groups.items()}
        out['priceGroups']=[{'price':format(a,'.2f'),'eligibleRepresentatives':{k:sorted(s for s,v in groups[k].items() if v==a) for k in sorted(best) if best[k]==a}} for a in sorted(set(best.values()),reverse=desc)]
    return out
def compute():
    return {c['id']:solve(c['query']) for f in sorted(root.glob('*-cases.json')) for c in read(f.name) if 'query' in c}
if __name__=='__main__':
    found=compute()
    if '--emit' in sys.argv:print(json.dumps(found,ensure_ascii=False,indent=1))
    else:
        expected=read('expected-results.json')
        if found!=expected:raise SystemExit('Snapshot mismatch')
        print('Verified',len(found),'sets;',len(R),'eligible rows')
