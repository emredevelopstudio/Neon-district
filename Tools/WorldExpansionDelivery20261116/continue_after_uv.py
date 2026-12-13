"""Resume the actual failed nature stage, retaining completed native city work.

The original failed details receipt stays untouched. New native validation
and nature generation produce a separate completion receipt, then actual
mature-tree and current road/navigation exports. No build/player is launched.
"""
from pathlib import Path
import argparse, ast, datetime, hashlib, json, shutil, subprocess, sys, time

ROOT=Path(__file__).resolve().parents[2]
parser=argparse.ArgumentParser(__doc__)
parser.add_argument('--run',required=True)
parser.add_argument('--previous-run',default='CityExpansion01')
parser.add_argument('--wait-for-idle',action='store_true')
args=parser.parse_args()
for value in (args.run,args.previous_run):
    assert value.replace('-','').replace('_','').isalnum()
OUT=ROOT/'Tools/WorldExpansionDelivery20261116/Runs'/args.run
PREVIOUS=ROOT/'Tools/WorldExpansionDelivery20261116/Runs'/args.previous_run
OUT.mkdir(parents=True,exist_ok=False)
stamp=lambda:datetime.datetime.now(datetime.timezone.utc).isoformat()
load=lambda p:json.loads(Path(p).read_text(encoding='utf-8-sig'))

# Reuse exactly the established native-process/source/exit observer functions;
# no argument parsing, output mutation or original pipeline launch is imported.
producer=ROOT/'Tools/WorldExpansionDelivery20261116/run_world.py'
tree=ast.parse(producer.read_text(encoding='utf-8'))
names={'need','sha','save','state','sources','processes','idle_for_static','native'}
definitions=[node for node in tree.body if isinstance(node,ast.FunctionDef) and node.name in names]
assert {node.name for node in definitions}==names
exec(compile(ast.Module(body=definitions,type_ignores=[]),str(producer),'exec'))

try:
    urban=load(PREVIOUS/'Fresh-Urban.json')
    old=load(PREVIOUS/'Fresh-City-Details.json')
    usage=load(PREVIOUS/'Actual-New-Model-World-Usage.json')
    need(urban['completed'] and urban['passed'] and urban['freshUrbanPlanner'],'Actual completed fresh urban required')
    need(old['completed'] and not old['passed'] and 'GrassWind.shader' in old['error'],'Actual previous UV-shader nature failure required')
    expected=['CurrentActualUrbanGeometryCache','FreshActualEnvelopeFrontagePlan','CurrentNativeFrontageGeometry','CurrentActualRoadFacesAndPlants','PublishCurrentMeasuredFrontages','CurrentActualParcelProps','CurrentNativeNatureAndStreetTrees']
    need(len(old['stages'])==7 and all(row['name']==expected[i] and row['passed']==(i<6) for i,row in enumerate(old['stages'])),'Six actual completed stages followed by nature-only failure required')
    need(usage['allNewModelsActuallyPlaced'] and usage['placedBuildings']==urban['placedBuildings'],'Exact genuinely placed model usage required')
    input_rows=[]
    for name in ['Fresh-Urban.json','Fresh-City-Details.json','Actual-New-Model-World-Usage.json']:
        source=PREVIOUS/name
        target=OUT/('Original-Failed-Details.json' if name=='Fresh-City-Details.json' else name)
        shutil.copy2(source,target)
        need(sha(source)==sha(target),'Original native proof copy differs')
        input_rows.append(dict(path=str(source),sha256=sha(source),copy=str(target)))
    save('Continuation-Input.json',dict(utc=stamp(),originalRun=str(PREVIOUS),files=input_rows,
        nativeObserverSource=str(producer),nativeObserverSha256=sha(producer),
        scope='Separate current-source nature completion after genuine UV reinspection. Earlier failure retained; no old pass relabelled.'))
    fresh=OUT/'Fresh-Urban.json'
    details=OUT/'Fresh-City-Details.json'
    native('NatureCompletion','NeonReferenceNatureCompletion.Run',[
        '-neon-city-relayout-proof',str(fresh),'-neon-city-relayout-proof-sha256',sha(fresh),
        '-neon-city-prior-details',str(PREVIOUS/'Fresh-City-Details.json'),
        '-neon-city-prior-details-sha256',sha(PREVIOUS/'Fresh-City-Details.json'),
        '-neon-city-details-proof',str(details)],details)
    mature=ROOT/'Tools/CityCompletion20261113/Green/MatureNativeFixture/Cases.json'
    trees=native('MatureTrees','NeonMatureTreeNativeFixture.RunBakeValidateApprove',[],mature)
    need(trees.get('runtimeAttachment',{}).get('passed') and not trees.get('runtimeAttachment',{}).get('diagnosticOnly',True),'Actual current mature-tree attachment required')
    roads=OUT/'Roads-Navigation.json'
    result=native('RoadsNavigation','NeonReferenceWorldBake.RunRoadsNavigation',[
        '-neon-reference-map-sha256',urban['mapSha256'],'-neon-reference-proof-output',str(roads)],roads,allow_directed=True)
    directed=all(s['passed'] for s in result['stages'])
    state('CurrentNativeWorldAndNavigationPassed' if directed else 'CurrentNativeWorldExportedWithActualDirectedFailure',
        nativeWorldProof=str(roads),nativeWorldProofSha256=sha(roads),navigationPassed=directed,
        originalFailurePreserved=True,windowsTested=False,fpsMeasured=False,wholeWorldComplete=False)
except Exception as error:
    state('StoppedAtActualFailureNoGuardWaived',error=repr(error))
    raise
