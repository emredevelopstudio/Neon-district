"""Verify the five Windows views, tyre geometry, protected inputs and frozen D3D11 replays."""
import json
import hashlib
from pathlib import Path
import re
import struct
import sys

import numpy as np
from PIL import Image,ImageDraw,ImageFont
from scipy.ndimage import binary_dilation,binary_erosion,label as components
import report

ROOT=Path(__file__).resolve().parents[2]
QA=ROOT/"Projektmaterial/Bildkorrekturen"

def material_settings(player):
    # Read the real release's saved colours, floats, integers, UV transforms
    # and keywords. Local object IDs can be renumbered by a Unity build.
    sys.path.insert(0,str(ROOT/"Tools/StartupFast20261118/python"))
    import UnityPy
    saved={}
    for file in (player/"NeonDistrictOpenWorld_Data").glob("*.assets"):
        with file.open("rb") as stream:
            asset=next(iter(UnityPy.load(stream).files.values()))
            for obj in asset.objects.values():
                if obj.type.name!="Material":continue
                raw=obj.get_raw_data();length=struct.unpack_from("<I",raw)[0]
                name=raw[4:4+length].decode("utf8",errors="replace")
                if not re.search(r"brick|^(BodyPaint1Mtl|Body1Mtl|FrontBumper1Mtl)$",name,re.I):continue
                data=obj.read_typetree()
                props=data["m_SavedProperties"]
                for _,binding in props["m_TexEnvs"]:
                    binding["m_Texture"]=bool(binding["m_Texture"]["m_PathID"])
                state=[props,data["m_ValidKeywords"],data["m_InvalidKeywords"],data["m_CustomRenderQueue"]]
                digest=hashlib.sha256(json.dumps(state,sort_keys=True).encode()).hexdigest()
                saved.setdefault(name,[]).append(digest)
    if "Body1Mtl" not in saved or "BrickRed" not in saved:raise ValueError("Lack- und Ziegelmaterialien fehlen")
    return {name:sorted(rows) for name,rows in saved.items()}


def forest_samples(before,after):
    # Locate the exposed native terrain using the reference player's isolation
    # render. Compare each patch interior with the vegetation around its perimeter.
    probe=QA/"Vorher-Details"
    a,b=(report.image(probe/("Landschaft-Panorama"+suffix+".png")).astype(np.int16)
         for suffix in ("","-ohne-terrain"))
    mask=(np.max(abs(a-b),axis=2)>22)&(np.ptp(b,axis=2)<12)&(b[:,:,1]>45)
    mask[:700]=False
    ids,_=components(mask)
    sizes=np.bincount(ids.ravel())
    gaps=[[],[]]
    luma=[report.y(frame)*255 for frame in (before,after)]
    for ident in np.flatnonzero((sizes>450)&(sizes<18000)):
        rows,cols=np.where(ids==ident)
        crop=np.s_[max(0,rows.min()-15):rows.max()+16,max(0,cols.min()-15):cols.max()+16]
        patch=ids[crop]==ident
        rim=binary_dilation(patch,iterations=12)&~binary_dilation(patch,iterations=4)
        foot=binary_erosion(patch)
        for values,lum in zip(gaps,luma):
            values.append(float(np.median(lum[crop][foot])-np.median(lum[crop][rim])))
    if len(gaps[0])<8:raise ValueError("Waldboden-Referenzmaske")
    return dict(independentPatches=len(gaps[0]),medianLumaDifference8bit=[round(float(np.median(v)),2) for v in gaps])


def comparisons(log):
    views={}
    view=QA/"Vergleich";view.mkdir(exist_ok=True)
    font=ImageFont.truetype("C:/Windows/Fonts/segoeui.ttf",24)
    chosen={"Lack-und-Umgebung":"Lack-und-Umgebung","Waldstrasse":"Waldstrasse-Weitwinkel",
            "Landschaft-Horizont":"Landschaft-Panorama","Wohnviertel":"Wohnviertel","Gewerbe":"Gewerbe"}
    for label,stem in chosen.items():
        a,b=(report.image(QA/"Ansichten"/p/(stem+".png")) for p in ("Vorher-Details","Nachher-Details"))
        pose=re.search(r"^FIX PHOTO "+re.escape(stem)+r" (position=[^\r\n]+)",log,re.M)
        if not pose:raise ValueError("Kamera-Messwert "+stem)
        out=Image.new("RGB",(3840,1080));stats={"camera":pose[1]}
        for i,pixels in enumerate((a,b)):
            out.paste(Image.fromarray(pixels),(i*1920,0))
            x=i*1920+16;d=ImageDraw.Draw(out);d.rounded_rectangle((x,16,x+126,62),7,fill=(25,29,32))
            d.text((x+12,22),("Vorher","Nachher")[i],font=font,fill="white")
        if label in ("Wohnviertel","Gewerbe"):
            x0,y0,x1,y1=(1410,580,1800,671) if label=="Wohnviertel" else (1230,630,1810,850)
            def green(p):
                crop=p[y0:y1,x0:x1].astype(float)
                return round(float(np.median(crop[:,:,1]-crop[:,:,0])),2)
            stats["grassSampleRect"]=[x0,y0,x1,y1]
            stats["grassMedianGreenMinusRed8bit"]=[green(a),green(b)]
            if green(b)<=max(0,green(a)):raise ValueError(label+" Wiesenfarbe")
        if label=="Wohnviertel":
            bg=report.image(QA/"Ansichten/Nachher-Details/Ahorn-Referenzmaske.png")
            mask=np.max(np.abs(b.astype(int)-bg.astype(int)),axis=2)>32
            mask[435:]=False;mask[:,:1000]=False
            if mask.sum()<5000:raise ValueError("Ahornmaske")
            stats["mapleMaskPixels"]=int(mask.sum())
            stats["mapleP95Luma"]=[round(float(np.quantile(report.y(p)[mask],.95)),4) for p in (a,b)]
            if stats["mapleP95Luma"][1]>=stats["mapleP95Luma"][0]:raise ValueError("Ahorn-Spitzenlichter")
        if label=="Landschaft-Horizont":
            stats["forestFloor"]=forest_samples(a,b)
            old_gap,new_gap=stats["forestFloor"]["medianLumaDifference8bit"]
            if abs(new_gap)>=abs(old_gap)*.5:raise ValueError("Sichtbare Stammflecken "+str(new_gap))
        out.save(view/(label+".png"));views[label]=stats
    return views


def main():
    incumbent=json.loads((QA/"Bestand.json").read_text(encoding="utf8"))
    for rel,expected in incumbent["protectedFiles"].items():
        if report.hashfile(ROOT/rel)!=expected:raise ValueError("Geschützte Datei "+rel)
    pins=report.nav()
    mat=material_settings(ROOT/"Builds/OpenWorldWindows")
    if mat!=json.loads((QA/"Materialwerte-Vorher.json").read_text(encoding="utf8")):
        raise ValueError("Lack- oder Ziegelmaterialwerte")
    build=(QA/"Windows-Final.log").read_text(encoding="utf8",errors="replace")
    audit=re.findall(r"^WINDOWS NAV CANDIDATE [^\r\n]*",build,re.M)
    if "GRAFIK WINDOWS BUILD PASS:" not in build or not audit:raise ValueError("Windows-Export")
    report.QA=QA
    result={"navigation":dict(pins,buildAudit=audit[-1]),"protectedFiles":incumbent["protectedFiles"],"reference":incumbent["graphicsReference"],
            "current":report.medians("Hauptbuild"),"views":{},"identicalPaintAndBrickMaterialSettings":mat}
    for phase in ("Kandidatenstart","Hauptbuildstart"):
        r=json.loads((QA/phase/"Startpruefung.json").read_text(encoding="utf8"))
        if r["screenshots"]<5 or r["size"]!=[1920,1080]:raise ValueError(phase)
        result[phase]=r
    if result["Kandidatenstart"]["assemblySha256"]!=result["Hauptbuildstart"]["assemblySha256"]:raise ValueError("Release-Abgleich")
    logs=[]
    for folder in ("Vorher-Details","Nachher-Details"):
        text=(QA/"Ansichten"/folder/"Player.log").read_text(encoding="utf8",errors="replace")
        if "LandscapeCapture COMPLETE" not in text or "Exception:" in text:raise ValueError(folder)
        logs.append(text)
    if "build="+result["current"]["build"] not in logs[1]:raise ValueError("Aufnahme eines anderen Players")
    result["coupeWheelGapsMm"]=[[float(x) for x in re.findall(r"FIX TREAD [^\n]*?gapMm=([\d.-]+)",log)] for log in logs]
    before,after=result["coupeWheelGapsMm"]
    if len(before)!=4 or len(after)!=4 or max(map(abs,after))>2:raise ValueError("Reifen-Aufstand "+str(after))
    entries=re.findall(r"^FIX STALL (.*?) wheelMm=([\d.,-]+)$",logs[1],re.M)
    result["parkedWheelGapsMm"]={name:[float(x) for x in values.split(",")] for name,values in entries}
    if len(result["parkedWheelGapsMm"])!=16:raise ValueError("Abdeckung von acht Stellplätzen und zwei LODs")
    if any(len(gaps)!=4 or max(map(abs,gaps))>2.0 for gaps in result["parkedWheelGapsMm"].values()):
        raise ValueError("Aufstandsprüfung der Stellplätze "+str(result["parkedWheelGapsMm"]))
    result["clubWheelGapsMm"]={name:float(v) for name,v in re.findall(r"^FIX CLUB (.*?) gapMm=([\d.-]+)$",logs[1],re.M)}
    if len(result["clubWheelGapsMm"])!=8:raise ValueError("Aufstandsprüfung der beiden Clubfahrzeuge")
    if max(map(abs,result["clubWheelGapsMm"].values()))>2.0:raise ValueError("Reifen am Club "+str(result["clubWheelGapsMm"]))
    result["views"]=comparisons(logs[1])
    frozen=json.loads((QA/"Nacht/GPU-Vergleich/Nachher.json").read_text(encoding="utf8"))
    if len(frozen)!=3 or any(v["differentPixels"] or v["positiveControlPixels"]==0 or v["unmatched"] or
                             not v["sharedInputTextures"] or v["changedInputTextures"] for v in frozen.values()):
        raise ValueError("D3D11-Nachtvergleich")
    result["frozenNight"]=frozen
    result["nightComparisonMethod"]=(
        "Je Standort ein eingefrorener D3D11-Frame des Kandidaten mit identischer Geometrie, "
        "Beleuchtung, Animation und TAA-Historie. Alle aktiven Programme werden durch "
        "entsprechenden Bytecode des vorherigen Players ersetzt. Vergleich sämtlicher "
        "RGBA-Pixel und Positivkontrolle mit verfärbtem Ausgang. Separater Abgleich der "
        "importierten, gelesenen GPU-Texturen und der zur Nacht zurückgeschalteten Szenenobjekte. "
        "Die unabhängigen Aufnahmen stammen aus zwei Spielstarts mit laufender Simulation.")
    nightlog=(QA/"Nacht/Hauptbuild/Player.log").read_text(encoding="utf8",errors="replace")
    owners=re.findall(r"^FIX NIGHT OWNERS [^\r\n]+",nightlog,re.M)
    if len(owners)!=3 or "LandscapeCapture COMPLETE" not in nightlog or "Exception:" in nightlog:
        raise ValueError("Nachtzustand der Szene")
    result["nightSceneOwners"]=owners
    # Independent application launches include different wind, TAA history and
    # streaming times. Keep that measurement distinct from the frozen replay.
    result["independentNightCaptures"]={}
    for site in report.NIGHT:
        a,b=(report.image(QA/"Nacht"/folder/(site+".png")) for folder in ("Vorher","Hauptbuild"))
        delta=np.abs(a.astype(np.int16)-b)
        result["independentNightCaptures"][site]={"differentPixels":int(np.any(delta,axis=2).sum()),
            "meanAbsoluteChannelDifference8bit":round(float(delta.mean()),4)}
    for folder in [QA/"Hauptbuild",QA/"Kandidatenstart",QA/"Hauptbuildstart",QA/"Nacht"/"GPU-Vergleich"]:
        for pic in folder.glob("*.png"):report.image(pic)
    result.update(errorMagentaPixels=0,missingReferenceExceptions=0)
    controls=QA/"Waldkosten/Hauptbuild"
    control_log=controls/"Player.log"
    if control_log.is_file():
        log=control_log.read_text(encoding="utf8",errors="replace")
        if "LandscapeCapture COMPLETE" in log:
            if "Exception:" in log or "build="+result["current"]["build"] not in log:
                raise ValueError("Waldkosten-Kontrollfahrt")
            trials={}
            for stage in ("Vegetation-1","Ohne-Gras-und-Farne","Vegetation-2"):
                times=np.loadtxt(controls/(stage+".csv"))
                if len(times)!=360 or not np.all(times>0):raise ValueError(stage)
                trials[stage]=round(float(np.median(times)),3)
            result["forestVegetationControl"]={"preset":"Ultra nativ","framesPerDrive":360,
                "medianMilliseconds":trials,"method":"Identische Kamerafahrt mit Gras und Farnen, ohne beide, anschließend wieder mit beiden."}
    (QA/"Abnahme.json").write_text(json.dumps(result,ensure_ascii=False,indent=2),encoding="utf8")


if __name__=="__main__":main()
