"""Run with qrenderdoc --python. Freeze real D3D11 commands, geometry, time,
lighting inputs and TAA history. Replay the visible night programs from each
Windows release on those same inputs and compare all four swapchain channels.
"""
import hashlib
import ast
import json
import math
import os
from pathlib import Path
import sys
import traceback

import renderdoc as rd
# qrenderdoc executes the file as a console script without defining __file__.
sys.path.insert(0,str(Path(sys._getframe().f_code.co_filename).resolve().parents[1]/"Umgebung"))
from dxbc_programs import program_key

root=Path(os.environ["NEON_RDC_QA"])
phase=os.environ["NEON_RDC_PHASE"]
out=Path(os.environ["NEON_RDC_RESULT"])
cache=root/"Nachtprogramme"
cache.mkdir(exist_ok=True)
out.mkdir(parents=True,exist_ok=True)


def static_maps(c):
    # GPU resources sampled by this draw stream. Runtime render targets contain
    # history from an independent launch, so only compare named imported maps.
    names={r.resourceId:r.name for r in c.GetResources() if r.type==rd.ResourceType.Texture}
    maps={}
    for tex in c.GetTextures():
        name=names.get(tex.resourceId,"")
        if not name or name.startswith(("Texture","Render","_","Unity","Camera","Hidden")):continue
        if tex.creationFlags & (rd.TextureCategory.ColorTarget | rd.TextureCategory.DepthTarget | rd.TextureCategory.ShaderReadWrite):continue
        usage=c.GetUsage(tex.resourceId)
        if not any("Resource" in str(u.usage) for u in usage):continue
        key=(name,tex.width,tex.height,tex.mips,tex.arraysize,tex.format.Name())
        digest=hashlib.sha256()
        for face in range(tex.arraysize):
            for mip in range(tex.mips):
                sub=rd.Subresource();sub.slice=face;sub.mip=mip
                digest.update(bytes(c.GetTextureData(tex.resourceId,sub)))
        maps.setdefault(str(key),set()).add(digest.hexdigest())
    return {k:sorted(v) for k,v in maps.items()}


def source_inputs(maps):
    # These are regenerated each launch or selected by the temporal frame index.
    # The full replay still uses their exact captured contents, including gauges,
    # glyph atlas, blue noise, TAA, reflection history and readback staging.
    def authored(k):
        name=ast.literal_eval(k)[0]
        return name not in ("R34 original cockpit with live gauges","Font Texture","AsyncReadbackData-Staging") and not name.startswith(("2D Texture ","LDR_LLL1_"))
    return {k:v for k,v in maps.items() if authored(k)}


def round_lamp_reference():
    # The incumbent Skyline creates this texture at runtime in
    # NeonLampLensDetail.RoundProfile. It is absent when a different car
    # spawns. Recreate every texel of the unchanged four-column linear RGBA8 map.
    rgba=bytearray()
    for y in range(128):
        r=(y+0.5)/128
        t=r*r*(3-2*r)
        center=0.5*(1-(0.55+0.15*t))
        ring=math.exp(-((r-0.74)/0.13)**2)
        light=max(center,ring)*(1-(0.93+0.07*t)*0.85)
        level=round(light*255)
        rgba.extend(bytes((level,level,level,255))*4)
    return hashlib.sha256(rgba).hexdigest()


def replay(path,maps_only=False):
    file=rd.OpenCaptureFile()
    if file.OpenFile(str(path),"",None)!=rd.ResultCode.Succeeded: raise IOError(str(path))
    status,c=file.OpenCapture(rd.ReplayOptions(),None)
    if status!=rd.ResultCode.Succeeded:raise RuntimeError(str(status))
    replacements=[]; missing=[]; affected=[]; count=0
    try:
        present=c.GetRootActions()[-1]
        target=present.copyDestination
        c.SetFrameEvent(present.eventId,True)
        if maps_only:return static_maps(c)
        maps=static_maps(c) if phase=="Nachher" else {}
        def pixels():return bytes(c.GetTextureData(target,rd.Subresource()))
        def save(name):
            spec=rd.TextureSave();spec.resourceId=target;spec.destType=rd.FileType.PNG
            c.SaveTexture(spec,str(out/(name+".png")))
        for r in c.GetResources():
            if r.type!=rd.ResourceType.Shader:continue
            entry=c.GetShaderEntryPoints(r.resourceId)[0]
            shader=c.GetShader(rd.ResourceId.Null(),r.resourceId,entry)
            blob=bytes(shader.rawBytes);key=program_key(blob)
            disk=cache/(key+".dxbc");count+=1
            if phase=="Vorher":
                if not disk.exists():disk.write_bytes(blob)
                continue
            # Compilers may emit a different container checksum/debug record.
            # The key binds the actual instructions and the I/O signatures.
            if not disk.exists():
                missing.append((r.name,str(entry.stage),key))
                continue
            if r.name.startswith("NeonDistrict/") or r.name.startswith("Hidden/Neon"):
                affected.append(r.name)
            new,errors=c.BuildTargetShader(entry.name,rd.ShaderEncoding.DXBC,disk.read_bytes(),rd.ShaderCompileFlags(),entry.stage)
            if new==rd.ResourceId.Null():raise RuntimeError(errors)
            replacements.append((r.resourceId,new))
        if phase=="Vorher":return {"shaders":count}
        stem=path.stem.split("_frame")[0]
        first=pixels()
        if len(first)!=1920*1080*4:raise ValueError("Unexpected swapchain dimensions")
        save(stem+"-Nachher")
        for original,copy in replacements:c.ReplaceResource(original,copy)
        c.SetFrameEvent(present.eventId,True);second=pixels()
        save(stem+"-Vorher")
        diff=sum(a!=b for a,b in zip(memoryview(first).cast("I"),memoryview(second).cast("I")))
        # Change an actual pixel shader that writes to the backbuffer. A live
        # positive control catches accidental comparisons against a cached image.
        def walk(rows):
            for row in rows:
                yield row
                yield from walk(row.children)
        draws=[a for a in walk(c.GetRootActions()) if a.flags & rd.ActionFlags.Drawcall and target in a.outputs]
        positive=0
        test,errors=c.BuildTargetShader("main",rd.ShaderEncoding.HLSL,b"float4 main():SV_Target{return float4(1,0,1,1);}",rd.ShaderCompileFlags(),rd.ShaderStage.Pixel)
        if test==rd.ResourceId.Null():raise RuntimeError(errors)
        for draw in reversed(draws[-8:]):
            c.SetFrameEvent(draw.eventId,True)
            original=c.GetPipelineState().GetShader(rd.ShaderStage.Pixel)
            if original==rd.ResourceId.Null():continue
            c.ReplaceResource(original,test);c.SetFrameEvent(present.eventId,True)
            third=pixels();positive=sum(a!=b for a,b in zip(memoryview(first).cast("I"),memoryview(third).cast("I")))
            if positive:break
        result=dict(shaders=count,replaced=len(replacements),unmatched=missing,nightShaders=sorted(set(affected)),
                    pixels=len(first)//4,differentPixels=diff,positiveControlPixels=positive,
                    afterRgbaSha256=hashlib.sha256(first).hexdigest(),beforeRgbaSha256=hashlib.sha256(second).hexdigest())
        result["inputTextures"]=maps
        return result
    finally:
        c.Shutdown();file.Shutdown()


try:
    result={}
    files=sorted((root/("Frames-"+phase)).glob("*.rdc"))
    if len(files)!=3:raise ValueError("Three night frames required")
    if phase=="Vorab" and os.environ.get("NEON_RDC_SITE"):
        files=[p for p in files if p.stem.split("_frame")[0]==os.environ["NEON_RDC_SITE"]]
        if len(files)!=1:raise ValueError("Probe frame missing")
    for file in files:
        site=file.stem.split("_frame")[0]
        ref_maps=root/"Nachtprogramme"/(site+"-Texturen.json")
        if os.environ.get("NEON_RDC_TEXTURES")=="1":
            dest=ref_maps if phase=="Vorher" else out/(site+"-Texturen.json")
            dest.write_text(json.dumps(replay(file,True)),encoding="utf8")
            continue
        result[site]=replay(file)
        if phase=="Nachher":
            old=next((root/"Frames-Vorher").glob(site+"_frame*.rdc"))
            ref=json.loads(ref_maps.read_text(encoding="utf8")) if ref_maps.is_file() else replay(old,True)
            actual=result[site].pop("inputTextures")
            ref=source_inputs(ref);actual=source_inputs(actual)
            pool={}
            for archive in cache.glob("*-Texturen.json"):
                for key,hashes in source_inputs(json.loads(archive.read_text())).items():
                    pool.setdefault(key,set()).update(hashes)
            for key,hashes in ref.items():pool.setdefault(key,set()).update(hashes)
            lamp_key=str(("Round lamp profile",4,128,1,1,"R8G8B8A8_UNORM"))
            if lamp_key in actual:
                pool.setdefault(lamp_key,set()).add(round_lamp_reference())
                result[site]["roundLampReferenceSha256"]=round_lamp_reference()
            # Cars can spawn in different locations on independent launches. A
            # same-named map has to match the actual bytes of an incumbent map.
            shared=set(ref)&set(actual)
            delta=[k for k in sorted(actual) if set(actual[k])-pool.get(k,set())]
            (out/(site+"-Texturen.json")).write_text(json.dumps({"before":ref,"after":actual},indent=2),encoding="utf8")
            result[site]["sharedInputTextures"]=len(shared)
            result[site]["verifiedStaticInputMaps"]=sum(len(v) for v in actual.values())
            result[site]["changedInputTextures"]=delta
            if (not shared or delta) and os.environ.get("NEON_RDC_TOLERATE")!="1":raise ValueError(site+" Abweichende Texturdaten "+str(delta))
        (out/(phase+".json")).write_text(json.dumps(result,indent=2),encoding="utf8")
    if phase!="Vorher" and any(r["differentPixels"] or (r["unmatched"] and os.environ.get("NEON_RDC_TOLERATE")!="1") or r["positiveControlPixels"]<=0 for r in result.values()):
        raise ValueError("Night replay incomplete or different")
except:
    (out/(phase+"-Fehler.txt")).write_text(traceback.format_exc(),encoding="utf8")
    os._exit(1)
os._exit(0)
