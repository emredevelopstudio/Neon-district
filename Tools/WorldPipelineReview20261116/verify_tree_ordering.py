"""Exercise actual delivery row readers against unchanged QA04 on real files."""
from pathlib import Path
import ast, copy, datetime, hashlib, importlib.util, json

ROOT=Path(__file__).resolve().parents[2]
HERE=Path(__file__).resolve().parent
OBSERVER=ROOT/'WorldRecovery20261115/WindowsQa04/launch_windows_qa.py'
EXPECTED='3e2c30e3311aa2ba1ade1cc857cc5cf8e1f62a767955e85db9c4ef7104fa46d0'

def need(value,message):
    if not value:raise RuntimeError(message)

def sha(path):return hashlib.sha256(Path(path).read_bytes()).hexdigest()

def function(path,name):
    nodes=[n for n in ast.parse(Path(path).read_text(encoding='utf-8-sig')).body if isinstance(n,ast.FunctionDef) and n.name==name]
    need(len(nodes)==1,'One actual helper function required: '+name)
    env=dict(Path=Path,hashlib=hashlib,need=need,sha=sha,stamp=lambda:'fixture')
    exec(compile(ast.Module(body=nodes,type_ignores=[]),str(path),'exec'),env)
    return env[name]

def rejected(action):
    try:action()
    except RuntimeError:return True
    return False

need(sha(OBSERVER)==EXPECTED,'Unchanged QA04 observer is required')
spec=importlib.util.spec_from_file_location('actual_unmodified_tree_observer',OBSERVER)
qa=importlib.util.module_from_spec(spec);spec.loader.exec_module(qa)
old=function(HERE/'OrderingBackup/build_current.py','tree')
current=function(ROOT/'Tools/WorldExpansionDelivery20261116/build_current.py','tree')
canonical=function(ROOT/'Tools/WorldExpansionDelivery20261116/prepare_windows_qa.py','canonical_file_rows')
folder=HERE/'Fixtures'/('TreeOrdering-'+datetime.datetime.now(datetime.timezone.utc).strftime('%Y%m%dT%H%M%S%f'))
folder.mkdir(parents=True,exist_ok=False)
files={'Managed/Upper.dat':b'MANAGED','level0':b'level','app.info':b'app',
       'Resources/Tree.dat':b'tree','Plugins/x86_64/Baselib.dat':b'BASE',
       'Plugins/x86_64/_burst.dat':b'BURST','A/city.dat':b'same','B/city.dat':b'same'}
for name,data in files.items():
    path=folder/name;path.parent.mkdir(parents=True,exist_ok=True);path.write_bytes(data)
prior=old(folder);now=current(folder);observed=qa.tree_identity(folder)
old_mismatch=prior['files']!=observed['files']
need(old_mismatch,'Mixed-case real Windows paths must demonstrate the former ordering mismatch')
need(now['files']==observed['files'],'New producer must use exact observer ordinal path order')
need(canonical(prior['files'])==canonical(observed['files']),'Existing complete rows must compare independently of enumeration order')
old_record=copy.deepcopy(now['files'])
(folder/'level0').write_bytes(b'LEVEL')
changed=qa.tree_identity(folder)
sha_rejected=canonical(old_record)!=canonical(changed['files'])
need(sha_rejected,'Same-length actual file content change must be rejected')
(folder/'level0').write_bytes(b'longer-level')
length_rejected=canonical(old_record)!=canonical(qa.tree_identity(folder)['files'])
need(length_rejected,'Actual byte-count change must be rejected')
need(rejected(lambda:canonical(old_record+[copy.deepcopy(old_record[0])])),'Duplicate complete path must be rejected')
a=next(r for r in old_record if r['path']=='A/city.dat');b=next(r for r in old_record if r['path']=='B/city.dat')
path_rejected=canonical([a])!=canonical([b])
need(path_rejected,'Equal basename/content in different full relative paths must remain distinct')
observer_unchanged=sha(OBSERVER)==EXPECTED
need(observer_unchanged,'Observer source changed during fixture')
report=dict(utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),passed=True,
    scope='Real small mixed-case filesystem; actual original/new producer tree functions and actual unchanged QA04 tree_identity. No Unity/player/build/FPS acceptance.',
    fixture=str(folder.relative_to(ROOT)),observerSha256=EXPECTED,observerUnchanged=observer_unchanged,
    formerActualRowOrderingMismatch=old_mismatch,newProducerExactOrdinalRows=True,
    completeRowsOrderIndependentComparison=True,sameLengthChangedShaRejected=sha_rejected,
    changedByteCountRejected=length_rejected,duplicateFullPathRejected=True,completePathRatherThanBasename=path_rejected,
    oldOrder=[r['path'] for r in prior['files']],newExactOrder=[r['path'] for r in now['files']],
    helperPins=[dict(path=p.relative_to(ROOT).as_posix(),sha256=sha(p)) for p in [ROOT/'Tools/WorldExpansionDelivery20261116/build_current.py',ROOT/'Tools/WorldExpansionDelivery20261116/prepare_windows_qa.py',Path(__file__)]])
output=HERE/'Tree-Ordering-Actual-Fixture.json'
need(not output.exists(),'Retain previous actual fixture evidence')
output.write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
print(json.dumps({k:v for k,v in report.items() if k not in ['helperPins','oldOrder','newExactOrder']}))
