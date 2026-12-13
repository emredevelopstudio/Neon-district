"""Install prepared relayout authoring changes only when no Unity is running.

This is source editing, not a native validation or an acceptance receipt.
"""
from pathlib import Path
import datetime, shutil, subprocess, sys

ROOT=Path(__file__).resolve().parents[2]
need=lambda b,m:None if b else (_ for _ in ()).throw(RuntimeError(m))
folder=ROOT/'Tools/WorldExpansionDelivery20261116'
backup=folder/'SourceBackup'
planned=[]
def change(path,replacements):
    target=ROOT/path;original=target.read_text(encoding='utf-8-sig')
    text=original
    for old,new in replacements:
        need(text.count(old)==1,'Expected exact one source anchor: '+path+' '+old[:60]);text=text.replace(old,new,1)
    planned.append((target,original,text))

dest=ROOT/'Assets/Editor/WorldExpansionDelivery20261116'

change('Assets/Editor/OpenWorld/NeonMapParcelFrontageBuilder.cs',[
('''    public static Report PrepareCandidate()
    {
        bool force=NeonExactRoadWorld.AuditForce;
        try{NeonExactRoadWorld.AuditForce=true;return PrepareCandidateCore();}
        finally{NeonExactRoadWorld.AuditForce=force;}
    }
    static Report PrepareCandidateCore()
    {
        sourceMeshBounds.Clear();
        string path=Argument("-neon-parcel-decor-plan")??DefaultPlan;''',
 '''    public static Report PrepareCandidate()=>PrepareCandidateFrom(Argument("-neon-parcel-decor-plan")??DefaultPlan);
    public static Report PrepareCandidateFrom(string path)
    {
        if(string.IsNullOrEmpty(path))throw new InvalidDataException("Explicit frontage plan path required");
        bool force=NeonExactRoadWorld.AuditForce;
        try{NeonExactRoadWorld.AuditForce=true;return PrepareCandidateCore(path);}
        finally{NeonExactRoadWorld.AuditForce=force;}
    }
    static Report PrepareCandidateCore(string path)
    {
        sourceMeshBounds.Clear();''')])

change('Assets/Editor/OpenWorld/NeonMapParcelPropsBake.cs',[
('public bool originalPlacementIdsPosesPreserved,authorizedFullMapRebuild;public string previousMapSha256;',
 'public bool originalPlacementIdsPosesPreserved,authorizedFullMapRebuild,authorizedUrbanRelayout;public string previousMapSha256,previousBuildingSha256,relayoutArchiveFolder,relayoutProofSha256;'),
('NeonMapParcelPropsBank bank=null;', 'NeonMapParcelPropsBank bank=null;NeonReferenceRelayoutMigration.Receipt relayout=null;'),
('report.authorizedFullMapRebuild=NeonReferenceWorldRevision.Enabled&&priorBank.mapSha256!=layout.MapSha256;\n            if(!report.authorizedFullMapRebuild)',
 '''report.authorizedFullMapRebuild=NeonReferenceWorldRevision.Enabled&&priorBank.mapSha256!=layout.MapSha256;
            report.previousBuildingSha256=priorBank.buildingSha256;
            bool changedCity=NeonReferenceWorldRevision.Enabled&&priorBank.mapSha256==layout.MapSha256&&(priorBank.buildingSha256!=layout.BuildingSha256||priorBank.externalBankSha256!=layout.ExternalBankSha256);
            if(changedCity&&!string.IsNullOrEmpty(NeonReferenceRelayoutMigration.Arg("-neon-city-relayout-proof")))
            {
                relayout=NeonReferenceRelayoutMigration.Begin("props",priorBank,priorBank.mapSha256,priorBank.buildingSha256,true);
                report.authorizedUrbanRelayout=true;report.relayoutArchiveFolder=relayout.archiveFolder;report.relayoutProofSha256=relayout.proofSha256;
                Protect(NeonReferenceRelayoutMigration.SourcePath);Protect(relayout.proofPath);
                foreach(var pin in relayout.archivedFiles)Protect(pin.path);
            }
            if(!report.authorizedFullMapRebuild&&!report.authorizedUrbanRelayout)'''),
('WriteIndex(bank);SaveReport();return bank;', 'WriteIndex(bank);NeonReferenceRelayoutMigration.Complete(relayout,true);SaveReport();return bank;'),
('catch(Exception e){report.failures.Add(e.ToString());report.completed=true;report.passed=false;',
 'catch(Exception e){if(relayout!=null)NeonReferenceRelayoutMigration.Complete(relayout,false);report.failures.Add(e.ToString());report.completed=true;report.passed=false;')])

change('Assets/Editor/OpenWorld/NeonMapNaturalAssetBake.cs',[
('public bool authorizedFullMapRebuild;public string previousMapSha256;public int previousPlacementCount;',
 'public bool authorizedFullMapRebuild,authorizedUrbanRelayout;public string previousMapSha256,previousBuildingSha256,relayoutArchiveFolder,relayoutProofSha256;public int previousPlacementCount;'),
('NeonMapNaturalAssetBank published=null;bool publicationStarted=false;',
 'NeonMapNaturalAssetBank published=null;bool publicationStarted=false;NeonReferenceRelayoutMigration.Receipt relayout=null;'),
('report.authorizedFullMapRebuild=NeonReferenceWorldRevision.Enabled&&prior!=null&&prior.mapSha256!=before;',
 '''report.authorizedFullMapRebuild=NeonReferenceWorldRevision.Enabled&&prior!=null&&prior.mapSha256!=before;
            report.previousBuildingSha256=prior==null?null:prior.buildingSha256;
            bool changedCity=NeonReferenceWorldRevision.Enabled&&prior!=null&&prior.mapSha256==before&&prior.buildingSha256!=layout.BuildingSha256;
            if(changedCity&&!string.IsNullOrEmpty(NeonReferenceRelayoutMigration.Arg("-neon-city-relayout-proof")))
            {
                relayout=NeonReferenceRelayoutMigration.Begin("nature",prior,prior.mapSha256,prior.buildingSha256,true);
                report.authorizedUrbanRelayout=true;report.relayoutArchiveFolder=relayout.archiveFolder;report.relayoutProofSha256=relayout.proofSha256;
            }'''),
('if(!report.authorizedFullMapRebuild&&priorPlacements!=null', 'if(!report.authorizedFullMapRebuild&&!report.authorizedUrbanRelayout&&priorPlacements!=null'),
('report.passed=true;report.placements=report.accepted.Count;', 'NeonReferenceRelayoutMigration.Complete(relayout,true);report.passed=true;report.placements=report.accepted.Count;'),
('catch(Exception e)\n        {\n            report.error=e.ToString();',
 'catch(Exception e)\n        {\n            if(relayout!=null)NeonReferenceRelayoutMigration.Complete(relayout,false);\n            report.error=e.ToString();')])

if '--check-only' in sys.argv:
    print('All existing-source anchors and draft files checked; no Assets source files changed.')
else:
    need(subprocess.check_output(['powershell','-NoProfile','-Command','@(Get-Process Unity -ErrorAction SilentlyContinue).Count'],text=True).strip()=='0','Unity active; no source files changed')
    backup.mkdir(exist_ok=True);dest.mkdir(parents=True,exist_ok=True)
    for name in ['NeonReferenceRelayoutMigration.cs','NeonReferenceFreshFrontages.cs','NeonReferenceFreshCityDetails.cs']:
        target=dest/name;need(not target.exists(),'Refusing to overwrite installed helper: '+name)
        shutil.copy2(folder/'SourceDrafts'/(name+'.pending.txt'),target)
    for target,original,text in planned:
        need(target.read_text(encoding='utf-8-sig')==original,'Existing source changed during preparation')
        saved=backup/target.name
        if not saved.exists():shutil.copy2(target,saved)
        target.write_text(text,encoding='utf-8',newline='\n')
    print('Installed relayout authoring helpers and explicit Props/Nature migration branches. No native bake was run.')
