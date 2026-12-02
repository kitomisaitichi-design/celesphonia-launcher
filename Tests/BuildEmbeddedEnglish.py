"""Deterministic, complete English release snapshot compiled into the launcher."""
import pathlib,json,zipfile,hashlib
HOME=pathlib.Path(__file__).resolve().parents[1]
sha=lambda b:hashlib.sha256(b).hexdigest()
ids=('gorpg-1-23','maple-1-7-2','three-in-one-3-3-4','three-in-one-3-3-5-trial','three-in-one-3-3-5-v1-01')
import sys
sys.path.insert(0,str(HOME));import EnglishCatalog as c
ids=c.IDS
payload={'EnglishRuntime.js':(HOME/'EnglishRuntime.js').read_bytes()}
art=HOME/'English/ImageLocalization'
if art.is_dir():
    for path in sorted(art.iterdir()):
        if path.is_file() and (path.suffix=='.png' or path.name=='manifest.json'):
            payload['English/ImageLocalization/'+path.name]=path.read_bytes()
for ident in ids:
    m=json.loads((HOME/'English'/ident/'manifest.json').read_text('utf8'))
    assert m['VersionId']==ident and m['Format']==1 and m['Mode']=='display-only'
    for name in ('manifest.json','dictionary.json','catalog.json'):
        payload['English/'+ident+'/'+name]=(HOME/'English'/ident/name).read_bytes()
    for name,key in [('dictionary.json','DictionaryHash'),('catalog.json','CatalogHash')]:
        assert sha(payload['English/'+ident+'/'+name])==m[key],(ident,name)
canonical={};aliases={}
for name,b in sorted(payload.items()):
    digest=sha(b)
    if digest in canonical:
        prior=canonical[digest];assert payload[prior]==b
        aliases[name]=prior
    else:canonical[digest]=name
def matching_prefix(left, right):
    low, high = 0, min(len(left), len(right))
    while low < high:
        middle = (low + high + 1) // 2
        if left[:middle] == right[:middle]:
            low = middle
        else:
            high = middle - 1
    return low


def matching_ends(left, right):
    prefix = matching_prefix(left, right)
    suffix = matching_prefix(left[prefix:][::-1], right[prefix:][::-1])
    return prefix, suffix


# Store only the differing middle when dictionaries share long exact spans.
# The public files and every logical file hash remain byte-for-byte complete.
stored = {}
splices = []
dictionaries = {}
for name, data in sorted(payload.items()):
    if name in aliases:
        continue
    stored[name] = data
    if not name.endswith('/dictionary.json'):
        continue
    candidates = (matching_ends(data, previous) + (base,) for base, previous in dictionaries.items())
    prefix, suffix, base = max(candidates, key=lambda x: x[0] + x[1], default=(0, 0, None))
    if prefix + suffix >= 64 * 1024:
        stored[name] = data[prefix:len(data) - suffix]
        splices.append({'file': name, 'base': base, 'prefix': prefix, 'suffix': suffix})
    dictionaries[name] = data

report={'format':1,'files':{name:sha(b) for name,b in sorted(payload.items())},
        'aliases':aliases,'splices':splices}
stored['release.json']=json.dumps(report,sort_keys=True,separators=(',',':')).encode()
dest=HOME/'Tests/embedded-english-release.zip'
with zipfile.ZipFile(dest,'w',zipfile.ZIP_DEFLATED,compresslevel=9) as z:
    for name,b in sorted(stored.items()):
        info=zipfile.ZipInfo(name,(2000,1,1,0,0,0));info.compress_type=zipfile.ZIP_DEFLATED
        z.writestr(info,b,compresslevel=9)
with zipfile.ZipFile(dest) as z:
    recovered={name:z.read(name) for name in z.namelist() if name!='release.json'}
    for patch in splices:
        base = recovered[patch['base']]
        name, prefix, suffix = patch['file'], patch['prefix'], patch['suffix']
        recovered[name] = base[:prefix] + recovered[name] + base[len(base) - suffix:]
    recovered.update({name: recovered[base] for name, base in aliases.items()})
    assert recovered == payload
print('Verified embedded English snapshot:',len(report['files']),'files;',len(aliases),
      'byte-identical aliases;',len(splices),'shared dictionaries;',dest.stat().st_size,'bytes')
