"""Validate the 1080p Windows captures, turn 360 raw frames into medians and
compare the same vehicle pixels using the car-removed control photographs.
"""
from pathlib import Path
import hashlib
import json
import re

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy.ndimage import binary_erosion, gaussian_filter, label

ROOT=Path(__file__).resolve().parents[2]
QA=ROOT/"Projektmaterial/Umgebung"
SITES=["Boulevard","Wohnviertel","Gewerbe","Waldstrasse"]
PICS=["Waldstrasse","Landschaft-Horizont","Wohnviertel","Gewerbe"]
NIGHT=["Gleis-7-Nacht","Driftkai-Nacht","Boulevard-Nacht"]
NAMES={"Waldstrasse":"Waldstraße","Wohnviertel":"Wohnviertel","Gewerbe":"Gewerbe","Landschaft-Horizont":"Offene Landschaft und Horizont"}
def source(folder,stem):
    return QA/folder/(stem+".png")
def image(path):
    arr=np.asarray(Image.open(path).convert("RGB"))
    if arr.shape!=(1080,1920,3):raise ValueError(str(path)+" – Auflösung")
    # Pure shader-error magenta is also preserved by neighbouring quantization.
    count=((arr[:,:,0]>=245)&(arr[:,:,1]<=12)&(arr[:,:,2]>=245)).sum()
    if count or arr.std()<6:raise ValueError(f"{path} – {count} Magentapixel oder leeres Bild")
    return arr
def y(a):
    return np.einsum("...c,c->...",a.astype(np.float32)/255,[.2126,.7152,.0722],dtype=np.float32,casting="unsafe")
def maskedcar(folder):
    a=image(source(folder,"Lack-und-Umgebung"))
    b=image(source(folder,"Messmaske"))
    mask=np.max(np.abs(a.astype(np.int16)-b),axis=2)>16
    mask[:340]=False;mask[875:]=False;mask[:,:250]=False;mask[:,1680:]=False
    blobs,n=label(gaussian_filter(mask.astype(np.float32),2)>.66)
    hist=np.bincount(blobs.ravel());hist[0]=0
    car=binary_erosion(blobs==np.argmax(hist),iterations=3)
    if car.sum()<12000:raise ValueError("Karosseriemaske zu klein: "+str(car.sum()))
    return a,car
def medians(folder):
    log=(QA/folder/"Player.log").read_text(encoding="utf8",errors="replace")
    if "LandscapeCapture COMPLETE" not in log or "Exception:" in log:raise ValueError(folder+" Windows-Protokoll")
    device=re.search(r"ENV DEVICE (.*?) build=([0-9a-f]+)",log)
    assert device and "Intel" in device[1]
    results={}
    for s in SITES:
        results[s]={}
        for quality in ("Hoch","Ultra"):
            key=s+"-"+quality
            row=re.search("ENV DRIVE "+key+r" median=[.\d,]+ uploads=(\d+) scale=([.,\d]+) filter=(\w+)",log)
            if not row or int(row[1]) or float(row[2].replace(",","."))!=(.9 if quality=="Hoch" else 1) or row[3]!=("STP" if quality=="Hoch" else "Linear"):
                raise ValueError("Messung oder Warmup "+key)
            times=np.loadtxt(QA/folder/(key+".csv"))
            assert len(times)==360 and np.all(times>0)
            results[s][quality]=round(float(np.median(times)),3)
    return {"gpu":device[1],"build":device[2],"framesPerDrive":360,"createdGpuPrograms":0,"medianMilliseconds":results}
def hashfile(p):
    with p.open("rb") as f:return hashlib.file_digest(f,"sha256").hexdigest()
def nav():
    receipt=json.loads((QA/"Vorher/Bestand.json").read_text())
    manifest=json.loads((ROOT/"Assets/Resources/NeonMap/ExactNavigationInputs.json").read_text())
    assert manifest["sourceRevision"]==receipt["sourceRevision"]
    for group in ["sourcePins","runtimePins"]:
        for ref in manifest[group]:
            b=(ROOT/ref["path"]).read_bytes()
            if not any(hashlib.sha256(x).hexdigest()==ref["sha256"] for x in (b,b.replace(b"\r\n",b"\n"))):
                raise ValueError(ref["path"])
    player=ROOT/"Builds/OpenWorldWindows/NeonDistrictOpenWorld_Data"
    for key,wanted in receipt["files"].items():
        file=Path(key)
        if "Navigation" in file.name or file.name=="NeonCabinDonors.dll":
            if not file.is_relative_to("Assets"):file=player/str(file).split("NeonDistrictOpenWorld_Data\\",1)[1]
            if hashfile(file)!=wanted:raise ValueError("Bytevergleich "+str(file))
    return {"revision":manifest["sourceRevision"],"sourcePins":len(manifest["sourcePins"]),"runtimePins":len(manifest["runtimePins"]),"streamingSha256":hashfile(player/"StreamingAssets/NeonMap/Navigation-2b28eb0c.bytes")}
def main():
    before,after="Vorher","Hauptbuild"
    comparison=QA/"Vergleich"; comparison.mkdir(exist_ok=True)
    result={"before":medians(before),"after":medians(after),"navigation":nav(),"night":{},"day":{}}
    for folder in (before,after,"Vorher-Details","Nachher-Details"):
        for path in (QA/folder).glob("*.png"):image(path)
    font=ImageFont.truetype("C:/Windows/Fonts/segoeui.ttf",24)
    for name in PICS:
        wide={"Waldstrasse":"Waldstrasse-Weitwinkel","Landschaft-Horizont":"Landschaft-Panorama"}
        if name in wide:
            a,b=image(source("Vorher-Details",wide[name])),image(source("Nachher-Details",wide[name]))
        else:
            a,b=image(source(before,name)),image(source(after,name))
        out=Image.new("RGB",(3840,1080))
        for i,(arr,title) in enumerate([(a,"Vorher"),(b,"Nachher")]):
            out.paste(Image.fromarray(arr),(1920*i,0))
            d=ImageDraw.Draw(out);left=i*1920+18
            d.rounded_rectangle((left,16,left+125,62),radius=8,fill=(25,29,32))
            d.text((left+13,21),title,fill="white",font=font)
        out.save(comparison/(name+".png"))
        ya,yb=y(a),y(b)
        result["day"][name]={"meanDisplayLumaBefore":round(float(ya.mean()),4),"meanDisplayLumaAfter":round(float(yb.mean()),4),
            "p98Before":round(float(np.quantile(ya,.98)),4),"p98After":round(float(np.quantile(yb,.98)),4),
            "nearWhitePercentBefore":round(float(100*(ya>.97).mean()),3),"nearWhitePercentAfter":round(float(100*(yb>.97).mean()),3),
            "nearBlackPercentBefore":round(float(100*(ya<.025).mean()),3),"nearBlackPercentAfter":round(float(100*(yb<.025).mean()),3)}
    for name in NIGHT:
        a,b=y(image(source(before,name))),y(image(source(after,name)))
        # Local low-frequency error in display luma measures exposure and colour
        # changes without charging subpixel foliage shimmer as light changes.
        delta=np.abs(gaussian_filter(a,5)-gaussian_filter(b,5))
        result["night"][name]={"meanBefore":round(float(a.mean()),4),"meanAfter":round(float(b.mean()),4),
            "meanAbsSmoothedDifference":round(float(delta.mean()),5),
            "upperHalfMeanAbsSmoothedDifference":round(float(delta[:540].mean()),5)}
    controlled=QA/"Nachtkontrolle"
    poses=[]
    for folder in (before,after):
        log=(controlled/folder/"Player.log").read_text(encoding="utf8",errors="replace")
        if "LandscapeCapture COMPLETE" not in log or "Exception:" in log:
            raise ValueError("Nachtkontrolle "+folder)
        poses.append(re.findall(r"^ENV NIGHT POSE (.+)$",log,re.M))
    if len(poses[0])!=3 or poses[0]!=poses[1]:
        raise ValueError("Die Fahrzeugposen in den Nachtaufnahmen unterscheiden sich")
    for name in NIGHT:
        for suffix,key in [("","fixedPose"),("-Umfeld","staticSurroundings")]:
            filename=name+suffix+".png"
            a,b=(y(image(controlled/folder/filename)) for folder in (before,after))
            delta=np.abs(gaussian_filter(a,5)-gaussian_filter(b,5))
            result["night"][name][key]={"meanBefore":round(float(a.mean()),4),
                "meanAfter":round(float(b.mean()),4),"meanAbsSmoothedDifference":round(float(delta.mean()),5)}
    a,ma=maskedcar("Vorher-Details");b,mb=maskedcar("Nachher-Details")
    shared=ma&mb
    if shared.sum()<10000:raise ValueError("Messbilder nicht deckungsgleich")
    result["car"]={"maskPixels":int(shared.sum()),"displayLumaP90Before":round(float(np.quantile(y(a)[shared],.9)),4),
        "displayLumaP90After":round(float(np.quantile(y(b)[shared],.9)),4)}
    if result["car"]["displayLumaP90After"]>=result["car"]["displayLumaP90Before"]:raise ValueError("Lackaufhellung nicht korrigiert")
    for folder in ["Kandidatenstart","Hauptbuildstart"]:
        report=json.loads((QA/folder/"Startpruefung.json").read_text())
        if report["size"]!=[1920,1080] or report["screenshots"]<5:raise ValueError(folder)
        result[folder]=report
    if result["Kandidatenstart"]["assemblySha256"]!=result["Hauptbuildstart"]["assemblySha256"]:
        raise ValueError("Kandidat und installierter Player unterscheiden sich")
    details=(QA/"Nachher-Details/Player.log").read_text(encoding="utf8",errors="replace")
    if "ENV DEVICE "+result["after"]["gpu"]+" build="+result["after"]["build"] not in details:
        raise ValueError("Die Detailfotos gehören zu einem anderen Build")
    build=(QA/"Windows-Abnahmeexport.log").read_text(encoding="utf8",errors="replace")
    if "GRAFIK WINDOWS BUILD PASS:" not in build:raise ValueError("Windows-Export unvollständig")
    audit=re.findall(r"^WINDOWS NAV CANDIDATE [^\r\n]*",build,re.M)
    if not audit:raise ValueError("Navigationsprüfung im Export fehlt")
    result["navigation"]["buildAudit"]=audit[-1]
    result["car"]["p90ReductionPercent"]=round(float(100*(1-np.quantile(y(b)[shared],.9)/np.quantile(y(a)[shared],.9))),2)
    result["magentaPixels"]=0
    result["missingReferenceExceptions"]=0
    (QA/"Abnahme.json").write_text(json.dumps(result,ensure_ascii=False,indent=2),encoding="utf-8")
    print(json.dumps(result,ensure_ascii=False,indent=2))
if __name__=="__main__": main()
