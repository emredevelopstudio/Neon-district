"""Read original binary FBX modules without modifying source geometry."""
from pathlib import Path
import struct,zlib,json,sys

class Fbx:
    def __init__(self,path):
        self.path=Path(path);self.data=self.path.read_bytes();self.version=struct.unpack_from('<I',self.data,23)[0]
        assert self.data.startswith(b'Kaydara FBX Binary  \x00\x1a\x00')
        self.nodes=[];offset=27
        while offset<len(self.data):
            node,offset=self.node(offset)
            if node is None:break
            self.nodes.append(node)
    def prop(self,offset):
        data=self.data;kind=chr(data[offset]);offset+=1
        primitive={'Y':('h',2),'C':('?',1),'I':('i',4),'F':('f',4),'D':('d',8),'L':('q',8)}
        if kind in primitive:
            fmt,n=primitive[kind];return struct.unpack_from('<'+fmt,data,offset)[0],offset+n
        if kind in 'SR':
            size=struct.unpack_from('<I',data,offset)[0];offset+=4;value=data[offset:offset+size]
            return (value.decode('utf-8',errors='replace') if kind=='S' else value),offset+size
        if kind in 'fdilbc':
            count,encoding,size=struct.unpack_from('<III',data,offset);offset+=12;raw=data[offset:offset+size]
            if encoding:raw=zlib.decompress(raw)
            fmt={'f':'f','d':'d','i':'i','l':'q','b':'?','c':'B'}[kind]
            return list(struct.unpack('<'+str(count)+fmt,raw)),offset+size
        raise ValueError('Unknown FBX property '+kind)
    def node(self,offset):
        wide=self.version>=7500;fmt='<QQQB' if wide else '<IIIB';size=25 if wide else 13
        end,count,length,name_length=struct.unpack_from(fmt,self.data,offset)
        if not end:return None,offset+size
        offset+=size;name=self.data[offset:offset+name_length].decode();offset+=name_length;props=[]
        for _ in range(count):value,offset=self.prop(offset);props.append(value)
        children=[]
        while offset<end-size:
            value,offset=self.node(offset)
            if value is None:break
            children.append(value)
        return dict(name=name,props=props,children=children),end
    def top(self,name):return next(n for n in self.nodes if n['name']==name)

def child(node,name):return next((n for n in node['children'] if n['name']==name),None)
def prop(node,name,default=None):
    c=child(node,name);return c['props'][0] if c and c['props'] else default

def inspect(path):
    source=Fbx(path);objects=source.top('Objects')['children'];geometry={n['props'][0]:n for n in objects if n['name']=='Geometry'}
    connections=source.top('Connections')['children'];children={}
    for connection in connections:
        if connection['props'][0]=='OO':children.setdefault(connection['props'][2],[]).append(connection['props'][1])
    models=[]
    for n in objects:
        if n['name']!='Model':continue
        properties=child(n,'Properties70');values={p['props'][0]:p['props'][4:] for p in properties['children']} if properties else {}
        row=dict(id=n['props'][0],name=n['props'][1].replace('\x00\x01','::'),kind=n['props'][2],properties=values,geometries=[])
        for key in children.get(n['props'][0],[]):
            if key not in geometry:continue
            g=geometry[key];v=prop(g,'Vertices',[]);polys=prop(g,'PolygonVertexIndex',[])
            row['geometries'].append(dict(id=key,name=g['props'][1],vertices=len(v)//3,faces=sum(i<0 for i in polys),min=[min(v[i::3]) for i in range(3)],max=[max(v[i::3]) for i in range(3)]))
        models.append(row)
    return dict(path=str(path),version=source.version,models=models,materials=[n['props'][1] for n in objects if n['name']=='Material'])

if __name__=='__main__':
    result=[inspect(Path(p)) for p in sys.argv[1:]]
    out=Path(__file__).with_name('Original-Module-Inventory.json');out.write_text(json.dumps(result,indent=2)+'\n')
    for r in result:
        print(r['path'],r['version'],len(r['models']),'models',len(r['materials']),'materials')
        for m in r['models']:
            if m['geometries']:print(m['name'],m['properties'].get('Lcl Translation'),m['properties'].get('Lcl Rotation'),m['properties'].get('Lcl Scaling'),m['geometries'])
