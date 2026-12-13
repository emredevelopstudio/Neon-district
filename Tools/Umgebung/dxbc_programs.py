"""Index executable night programs directly from a shipped Windows player's shader assets."""
from pathlib import Path
import argparse
import hashlib
import json
import struct
import sys


def program_key(blob):
    if blob[:4]!=b"DXBC":raise ValueError("D3D11 bytecode expected")
    length,count=struct.unpack_from("<II",blob,24)
    if length!=len(blob) or count>64:raise ValueError("Invalid DXBC header")
    parts={}
    for offset in struct.unpack_from("<"+"I"*count,blob,32):
        tag=blob[offset:offset+4]
        size=struct.unpack_from("<I",blob,offset+4)[0]
        if offset+8+size>length:raise ValueError("Invalid DXBC chunk")
        if tag in (b"SHDR",b"SHEX",b"ISGN",b"OSGN",b"ISG1",b"OSG1",b"PCSG",b"OSG5"):
            parts[tag]=blob[offset:offset+8+size]
    if b"SHDR" not in parts and b"SHEX" not in parts:raise ValueError("Shader instructions missing")
    return hashlib.sha256(b"".join(parts[k] for k in sorted(parts))).hexdigest()


def archive(player,cache,names):
    root=Path(__file__).resolve().parents[2]
    sys.path.insert(0,str(root/"Tools/StartupFast20261118/python"))
    import UnityPy
    from lz4.block import decompress
    found={}
    cache.mkdir(exist_ok=True,parents=True)
    for path in (player/"NeonDistrictOpenWorld_Data").glob("*.assets"):
        with path.open("rb") as stream:
            asset=next(iter(UnityPy.load(stream).files.values()))
            for obj in asset.objects.values():
                if obj.type.name!="Shader":continue
                raw=obj.get_raw_data()
                for name in names:
                    token=name.encode()
                    pos=raw.find(struct.pack("<I",len(token))+token)
                    if pos<0:continue
                    # Unity 6 serializes platform IDs (D3D11, D3D12), followed by
                    # three jagged uint arrays, then the complete compressed blob.
                    start=raw.find(struct.pack("<3I",2,4,28),pos+4+len(token))
                    if start<0:raise ValueError("Missing Windows programs: "+name)
                    # The shader name is the first of three serialized strings
                    # (name, custom editor, fallback), followed by the dependency
                    # and custom-editor arrays and a padded boolean. An asset can
                    # also reference the requested shader as its fallback.
                    cursor=pos
                    for _ in range(3):
                        size=struct.unpack_from("<I",raw,cursor)[0]
                        cursor=(cursor+4+size+3)&~3
                    if start-cursor<12:continue
                    at=start+12
                    def uint():
                        nonlocal at
                        value=struct.unpack_from("<I",raw,at)[0];at+=4
                        return value
                    def segments():
                        assert uint()==2
                        return [[uint() for _ in range(uint())] for _ in range(2)]
                    offsets,compressed,expanded=segments(),segments(),segments()
                    total=uint();payload=raw[at:at+total]
                    if len(payload)!=total:raise ValueError("Incomplete Windows shader")
                    programs=set()
                    for offset,size,result_size in zip(offsets[0],compressed[0],expanded[0],strict=True):
                        data=decompress(payload[offset:offset+size],result_size)
                        cursor=0
                        while (begin:=data.find(b"DXBC",cursor))>=0:
                            length=struct.unpack_from("<I",data,begin+24)[0]
                            blob=data[begin:begin+length]
                            key=program_key(blob);programs.add(key);cursor=begin+length
                            if not (cache/(key+".dxbc")).exists():(cache/(key+".dxbc")).write_bytes(blob)
                    if programs:
                        if name in found:raise ValueError("Ambiguous serialized shader "+name)
                        found[name]={"asset":path.name,"objectId":obj.path_id,"serializedSha256":hashlib.sha256(raw).hexdigest(),
                                     "programs":sorted(programs)}
    if set(found)!=set(names):raise ValueError("Shader assets missing: "+str(set(names)-found.keys()))
    (cache/"Installierte-Shader.json").write_text(json.dumps(found,indent=2),encoding="utf8")


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("player",type=Path);parser.add_argument("cache",type=Path);parser.add_argument("shader",nargs="+")
    args=parser.parse_args();archive(args.player,args.cache,args.shader)
