"""Fetch the two CC0 surfaces and pack Unity smoothness from source roughness."""
from pathlib import Path
import hashlib,json,re,urllib.request,uuid,io,concurrent.futures
from PIL import Image
art=Path('Assets/Art/FontanellesQuartier')
mats=Path('Assets/Resources/QuartierFontanelles')
def guid(name): return uuid.uuid5(uuid.NAMESPACE_URL,'neondistrict-places/'+name).hex
def data(url):return urllib.request.urlopen(urllib.request.Request(url,headers={'User-Agent':'NeonDistrict / Fontanelles game art'}),timeout=45).read()
template=Path('Assets/Resources/NeonCity50/StoneCool.mat').read_text('utf-8-sig')
texture_path=Path('Assets/Resources/VillaSurfaceRefresh/Marble006/color.jpg.meta')
texmeta=texture_path.read_text('utf-8-sig')
def texture(name,img,mode):
    dest=art/(name+'.png');img.save(dest)
    s=re.sub(r'^guid: .*','guid: '+guid(name),texmeta,flags=re.M)
    for k,v in [('textureType',1 if mode=='normal' else 0),('sRGBTexture',1 if mode=='color' else 0),('maxTextureSize',1024),('enableMipMap',1),('isReadable',0)]:
        s=re.sub(r'(?m)^(\s*'+k+r': )\d+',lambda m:m[1]+str(v),s)
    Path(str(dest)+'.meta').write_text(s,'utf-8')
    return guid(name)
def material(name,albedo,normal,mask,metric):
    s=template.replace('m_Name: StoneCool','m_Name: '+name)
    for prop,g in [('_BaseMap',albedo),('_MainTex',albedo),('_BumpMap',normal),('_MetallicGlossMap',mask),('_OcclusionMap','')]:
        s=re.sub('(- '+prop+r':\s*\n\s*m_Texture:) [^\n]+',lambda m:m[1]+(' {fileID: 2800000, guid: '+g+', type: 3}' if g else ' {fileID: 0}'),s)
    s=s.replace('  - _OCCLUSIONMAP\n','')
    if not normal:s=s.replace('  - _NORMALMAP\n','')
    if not mask:s=s.replace('  - _METALLICSPECGLOSSMAP\n','')
    s=re.sub(r'm_Scale: \{x: 0.65, y: 0.65\}',f'm_Scale: {{x: {metric}, y: {metric}}}',s)
    s=re.sub(r'- _BaseColor: .*','- _BaseColor: {r: 1, g: 1, b: 1, a: 1}',s)
    s=re.sub(r'- _Color: .*','- _Color: {r: 1, g: 1, b: 1, a: 1}',s)
    dest=mats/(name+'.mat');dest.write_text(s,'utf-8')
    mt=Path('Assets/Resources/NeonCity50/StoneCool.mat.meta').read_text('utf-8-sig')
    Path(str(dest)+'.meta').write_text(re.sub(r'guid: \w+','guid: '+guid(name+'.mat'),mt,count=1),'utf-8')
def fetch(pair):
    slug,name=pair
    info=json.loads(data('https://api.polyhaven.com/files/'+slug))
    used={}
    for key in ('Diffuse','nor_gl','Rough'):
        entry=info[key]['1k']['jpg'];raw=data(entry['url'])
        assert hashlib.md5(raw).hexdigest()==entry['md5']
        used[key]=Image.open(io.BytesIO(raw)).convert('RGB')
    col=texture(name+'-Farbe',used['Diffuse'],'color')
    norm=texture(name+'-Normal',used['nor_gl'],'normal')
    smooth=used['Rough'].convert('L').point(lambda x:255-x)
    mask=Image.new('RGBA',smooth.size,(0,0,0,255));mask.putalpha(smooth)
    material(name,col,norm,texture(name+'-Glanz',mask,'linear'),0.55)
if __name__=='__main__':
    with concurrent.futures.ThreadPoolExecutor(2) as pool:list(pool.map(fetch,[('concrete_pavement','Kalksteinpflaster'),('concrete_floor_03','Werkbeton')]))
