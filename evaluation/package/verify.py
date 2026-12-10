from pathlib import Path
import json,runpy,collections
from jsonschema import Draft202012Validator as Validator
base=Path(__file__).resolve().parent
data={f.stem:json.loads(f.read_text(encoding='utf8')) for f in base.glob('*.json')}
schema=data['evaluation-schema']
Validator.check_schema(schema)
validator=Validator(schema)
cases=[]
for name,items in data.items():
    if name.endswith('-cases'):
        validator.validate(items)
        cases.extend(items)
p=data['catalog']['products']
products={x['slug'] for x in p}
sku={v['sku']:x['slug'] for x in p for v in x['variants']}
assert len(products)==len(p)==300 and len(sku)==sum(len(x['variants']) for x in p)==2068
assert len({c['id'] for c in cases})==len(cases)
def key(c):
    return json.dumps([c.get(k) for k in ['message','query','input','turns','draft','fault','mutation','load']],sort_keys=True)
assert len({key(c) for c in cases})==len(cases)
hold=data.get('heldout-cases',[])
dev=[c for c in cases if c['layer']!='heldout']
for k in ('message','query'):
    assert not {json.dumps(c[k],sort_keys=True) for c in hold}&{json.dumps(c[k],sort_keys=True) for c in dev if k in c}
for c in cases:
    for j in c.get('judgments',[]):assert j['product'] in products
    for s in c.get('display',[])+c.get('declaredRefs',[]):assert s in sku
    if 'mutation' in c:assert c['mutation']['sku'] in sku
    if 'query' in c:assert c['expectedRef']=='expected-results.json#/'+c['id']
E=data['expected-results']
for e in E.values():
    assert set(e['skus'])<=sku.keys() and {sku[s] for s in e['skus']}==set(e['products'])
    assert len(set(e['skus']))==e['skuCount'] and len(set(e['products']))==e['productCount']
assert E==runpy.run_path(str(base/'reference-oracle.py'))['compute']()
assert E['SMOKE-001']['skuCount']==4 and not E['SMOKE-023']['skus']
assert [E['SMOKE-%03d'%i]['skuCount'] for i in range(18,23)]==[1,0,1,0,1]
assert {c['query']['branches'][0][0][0] if 'query' in c else c['input']['field'] for c in data['attribute-cases']}==set(data['registry']['types'])
print('PASS',len(cases),'cases',len(E),'snapshot checks')
