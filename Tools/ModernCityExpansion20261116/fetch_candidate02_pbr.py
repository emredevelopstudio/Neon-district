"""Official CC0 downloads into Tools only; no Unity assets or current pins changed."""
from pathlib import Path
import urllib.request,json,hashlib,concurrent.futures,datetime
HERE=Path(__file__).resolve().parent;OUT=HERE/'Candidate02Sources';OUT.mkdir(exist_ok=True)
def get(url):return urllib.request.urlopen(urllib.request.Request(url,headers={'User-Agent':'NeonDistrictAssetResearch/1.0'}),timeout=45).read()
def fetch(ident):
    metadata=get('https://api.polyhaven.com/files/'+ident);(OUT/(ident+'.api.json')).write_bytes(metadata);api=json.loads(metadata);rows=[]
    for role in ['Diffuse','nor_gl','arm']:
        info=api[role]['1k']['png'];target=OUT/Path(info['url']).name
        if not target.exists():target.write_bytes(get(info['url']))
        data=target.read_bytes();assert hashlib.md5(data).hexdigest()==info['md5'] and len(data)==info['size']
        rows.append(dict(role=role,path=target.as_posix(),sourceUrl='https://polyhaven.com/a/'+ident,url=info['url'],officialMd5=info['md5'],sha256=hashlib.sha256(data).hexdigest(),license='CC0-1.0',licenseUrl='https://polyhaven.com/license'))
    return dict(id=ident,sourceUrl='https://polyhaven.com/a/'+ident,license='CC0-1.0',licenseUrl='https://polyhaven.com/license',maps=rows)
if __name__=='__main__':
    with concurrent.futures.ThreadPoolExecutor(3) as pool:models=list(pool.map(fetch,['white_stucco_02','painted_concrete_02','bitumen']))
    (OUT/'Downloaded-PBR.json').write_text(json.dumps(dict(format=1,utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),models=models),indent=2)+'\n');print([(m['id'],len(m['maps'])) for m in models])
