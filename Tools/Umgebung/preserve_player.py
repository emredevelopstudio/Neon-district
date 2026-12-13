"""Merge the verified graphics export into the current installed managed feature set."""
from pathlib import Path
import hashlib, json, os, shutil, subprocess, tempfile

import argparse

root=Path(__file__).resolve().parents[2]
parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument("export",type=Path,help="Successful separate NeonGrafikBuild.Run export")
parser.add_argument("work",type=Path,help="Fresh private assembly comparison folder")
parser.add_argument("graft",type=Path,help="Built Tools/Weltkarte20261125/graft executable")
parser.add_argument("log",type=Path,help="Unity export log belonging to this candidate")
parser.add_argument("--surface-fixes",action="store_true",help="Retain the installed feature set and apply local daytime corrections")
args=parser.parse_args()
export=args.export.resolve()
live=root/"Builds/OpenWorldWindows"
lab=args.work.resolve()
lab.mkdir(parents=True,exist_ok=True)
if export==live.resolve() or (lab/"Export-original.dll").exists():
    raise ValueError("Separate export and fresh comparison folder required")
data=Path('NeonDistrictOpenWorld_Data')
managed=data/'Managed'
assembly=managed/'Assembly-CSharp.dll'
info=Path('Build-Info.txt')
tool=args.graft.resolve()
types=['NeonDayLandscape','NeonGraphicsPresentation','NeonCityLighting','NeonExteriorPlaces','NeonInstancedGrass']
known={'NeonGraphicsPresentation':{'UpdateSceneExposure'},'NeonCityLighting':{'SetNight','OnDestroy'},'NeonExteriorPlaces':{'CollectWarmup','Populate'},'NeonInstancedGrass':{'NativeCoverMesh','get_NativeCoverMaterial','Draw','DrawPatch'}}
note="Tagesumgebung mit abgestimmter Belichtung, fotografischen Bodenschichten und Wolkenschatten."
if args.surface_fixes:
    types=['NeonTyreSeating','SkylineNeuVisuals','NeonStreetParking','NeonStreetSet','NeonDayLandscape','NeonExteriorPlaces']
    known={'SkylineNeuVisuals':{'Configure','LateUpdate'},'NeonStreetParking':{'Place'},
           'NeonExteriorPlaces':{'DayLeaf','Place','CollectWarmup'},'NeonStreetSet':{'SetNight'},
           'NeonDayLandscape':{'WarmSurfaces','RegisterForestLod','CreateGrassTuft','SetDay','Awake','Start','ReadFernSites','LateUpdate','OnEnable','OnDisable','.ctor','.cctor'}}
    note="Lokale Tageskorrekturen an Wiesen, Bankett, Waldboden, Horizont, Ahornlaub und Reifenauflage."

def sha(path):
    with path.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
def put(source,dest):
    if dest.is_file() and os.path.samefile(source,dest):return
    dest.parent.mkdir(parents=True,exist_ok=True)
    f=tempfile.NamedTemporaryFile(dir=dest.parent,delete=False);f.close()
    shutil.copy2(source,f.name);os.replace(f.name,dest)
def graft(target,out,suffix,name):
    log=subprocess.run([tool,target,lab/'Export-original.dll',out,suffix,*types],env={**os.environ,'GRAFT_REFS':str(live/managed)},capture_output=True,text=True,errors='replace')
    (lab/name).write_text(log.stdout+'\n'+log.stderr,encoding='utf8')
    log.check_returncode()
    return log.stdout.splitlines()
def stamp(folder):
    return {p.relative_to(folder).as_posix():[p.stat().st_mtime_ns,p.stat().st_size] for p in folder.rglob('*') if p.is_file() and not any('BackUpThisFolder' in k for k in p.parts)}
assert 'GRAFIK WINDOWS BUILD PASS:' in args.log.read_text(errors='replace')
baseline=stamp(live)
if not (lab/'Export-original.dll').exists():put(export/assembly,lab/'Export-original.dll')
changes=graft(live/assembly,lab/'MitBestand.dll','$fs1' if args.surface_fixes else '$ld1','Export-Differenzen.txt')
for line in changes:
    if line.startswith(('~ body ','+ method ')):
        m=line.split('(',1)[0].split()[-1]
        cls,member=m.split('::')
        if cls not in known or member not in known[cls]:raise ValueError('Unerwartete Ã„nderung '+line)
control=graft(lab/'MitBestand.dll',lab/'Kontrolle.dll','$ck1','Export-Kontrolle.txt')
if any(l.startswith(('~ body ','+ method ','+ type ')) for l in control): raise RuntimeError('RÃ¼ckvergleich: '+str(control))
put(lab/'MitBestand.dll',export/assembly)
# Every external addition and all existing streaming overrides travel with the release.
# Only the rendering assets in Unity's serialized files have been requested.
for p in (live/data/'StreamingAssets').rglob('*'):
    if p.is_file():put(p,export/p.relative_to(live))
for p in (live/managed).glob('*'):
    if p.is_file() and p.name!='Assembly-CSharp.dll' and (p.name=='NeonCabinDonors.dll' or not (export/p.relative_to(live)).exists()):put(p,export/p.relative_to(live))
for f in (live/data).glob('*.json'):
    if f.name in ('ScriptingAssemblies.json','RuntimeInitializeOnLoads.json'):put(f,export/data/f.name)
for rel in baseline:
    if rel=='Build-Info.txt' or (export/rel).is_file():continue
    put(live/rel,export/rel)
put(live/info,export/info)
with (export/info).open('a',encoding='utf-8') as f:f.write('\n'+note+'\n')
assert stamp(live)==baseline,'Hauptbuild wurde wÃ¤hrend des Abgleichs geÃ¤ndert'
(lab/'Installationsbasis.json').write_text(json.dumps(baseline),encoding='utf8')
print('Grafikabgleich abgeschlossen. Eingesetzte Assembly',sha(live/assembly),'Kandidat',sha(export/assembly),flush=True)
