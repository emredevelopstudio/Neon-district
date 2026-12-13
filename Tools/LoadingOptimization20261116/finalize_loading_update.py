"""Verify the installed result and record current, scoped acceptance evidence."""
from pathlib import Path
from concurrent.futures import ThreadPoolExecutor,as_completed
import datetime,difflib,hashlib,json,re,time
root=Path(__file__).resolve().parents[2];folder=root/'Tools/LoadingOptimization20261116'
load=lambda p:json.loads(Path(p).read_text(encoding='utf-8-sig'))
def sha(p):
    with Path(p).open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
stamp=lambda:datetime.datetime.now(datetime.timezone.utc).isoformat()
build=load(folder/'ManagedBuild.json');package=load(folder/'Player-Package.json');receipt=load(folder/'Installed/Installation.json')
assert receipt['installed'] and receipt['afterSha256']==build['newAssemblySha256']
assert sha(receipt['changedFile'])==build['newAssemblySha256']
assert sha(receipt['oldLoadingFileBackup'])==build['originalAssemblySha256']
for path,digest in build['sourceHashes'].items():assert sha(root/path)==digest,'Source changed: '+path
assert load(folder/'Verification.json')['passed']
cases=[]
for name in ['coldV2','warmV2','dx12V2','installedV2']:
    case=folder/'WindowsTests'/name;row=load(case/'Actual-Process.json')
    assert row['startupGpuPassed'] and row['exitCode']==0 and not row.get('failed')
    assert row['managedAssemblySha256']==build['newAssemblySha256']
    assert row['transition'] and 'result=PASS' in (case/'Windows-Startuebergang.txt').read_text()
    assert row['stateRestoration']['playerPrefsValuesRestoredExactly'] and row['stateRestoration']['saveFilesRestoredExactly']
    gpu_report=list(case.glob('Windows-GPU-Vorladen*.txt'));assert len(gpu_report)==1
    gpu=gpu_report[0].read_text(encoding='utf-8-sig')
    assert ('usedCache=True' if name=='warmV2' else 'usedCache=False') in gpu
    log=(case/'Player.log').read_text(encoding='utf-8-sig',errors='replace')
    assert ('Direct3D 12' if name=='dx12V2' else 'Direct3D 11') in log
    assert 'MENU PRELOAD SCHEDULING: overlap' in log
    assert log.count('WORLD SHADER WARMUP PASS')>=2 and log.count('WORLD LOADING READY')>=2
    cases.append(dict(name=name,entryPoint=row['exe'],managedSha256=row['managedAssemblySha256'],gpuAndTransitionPassed=True,stateRestored=True))
assert load(folder/'WindowsTests/installedV2/Actual-Process.json')['installedMainPlayer']
base=Path(package['baseline']);last=time.monotonic()
def verify(row):
    path=base/row['path'];assert path.resolve().is_relative_to(base.resolve())
    expected=build['newAssemblySha256'] if row['path']==package['onlyChangedPackagedFile'] else row['baselineSha256']
    assert sha(path)==expected,'Installed file changed: '+row['path']
with ThreadPoolExecutor(max_workers=4) as pool:
    for count,result in enumerate(as_completed([pool.submit(verify,row) for row in package['files']]),1):
        result.result()
        if time.monotonic()-last>10:print(json.dumps(dict(phase='final-installed-file-check',count=count,total=len(package['files']))),flush=True);last=time.monotonic()
receipt.update(installedMainStartupTested=True,installedMainGpuAndTransitionPassed=True,installedMainTestCase='installedV2',finalVerificationUtc=stamp(),otherInstalledFilesVerifiedUnchanged=len(package['files'])-1)
(folder/'Installed/Installation.json').write_text(json.dumps(receipt,indent=2)+'\n')
package.update(startupGpuTestPassed=True,privateCases=['coldV2','warmV2','dx12V2'],installedMainAlsoPassed=True)
(folder/'Player-Package.json').write_text(json.dumps(package,indent=2)+'\n')
for name in ['NeonMenuPreloader.cs','NeonWorldLoading.cs']:
    before=folder/'Before'/name;after=root/'Assets/Scripts/OpenWorld'/name
    delta=''.join(difflib.unified_diff(before.read_text(encoding='utf-8-sig').splitlines(True),after.read_text(encoding='utf-8-sig').splitlines(True),fromfile='before/'+name,tofile='after/'+name))
    (folder/(name+'.diff')).write_text(delta,encoding='utf-8')
manifest={
    'utc':stamp(),'status':'IntegratedAndTestedInExistingWindowsPlayer',
    'scope':'Loading-code update only: overlap normal cold preparation, retain full readiness gates, temporarily allow background progress during world loading. Existing engine, world and shader assets retained. No new asset export or whole-world/FPS approval.',
    'sourceHashes':build['sourceHashes'],'changedTypes':build['changedTypes'],'assemblySha256':build['newAssemblySha256'],
    'entryPoint':receipt['entryPoint'],'oldLoadingFileBackup':receipt['oldLoadingFileBackup'],
    'unchangedPackagedFiles':len(package['files'])-1,'otherGameTypesPreserved':receipt['otherGameTypesVerifiedUnchanged'],
    'worldLoadingPreservation':'Exact temporary background-state additions only; original normalized type graph compared after removing additions in-memory.',
    'contractCasesPassed':22,'realGpuCases':cases,
    'timingClaim':None,'timingLimit':'Concurrent editor imports and window focus changes prevent a controlled wall-clock speedup estimate.',
    'priorFailedCase':'installed01 remains recorded FAIL; diagnosed background pause during world transition; fresh installedV2 must pass.',
    'worldAndShaderAssetBytesUnchanged':True,'saveFilesAndPlayerPreferencesRestoredAfterEveryTest':True,
    'otherChat':'No messages sent. Existing grass/world source edits and running Unity jobs left untouched.',
    'futureFullUnityExport':'Existing source-pin, asset dependency and world acceptance checks still apply to a future native export. This update does not grant or alter those checks.',
    'currentExecutableRemoved':False,
}
(folder/'Change-Manifest.json').write_text(json.dumps(manifest,indent=2)+'\n')
(folder/'Build01/State.json').write_text(json.dumps(dict(utc=stamp(),phase='LoadingCodeIntegratedAndRealPlayerTested',nativeJobsStartedByThisTask=False,currentPlayerRemoved=False,entryPoint=receipt['entryPoint'],isolatedCopy='_LoadTest',isolatedCopyNeverBuilt=True,scope=manifest['scope']),indent=2)+'\n')
(folder/'Final-Verification.json').write_text(json.dumps(dict(passed=True,utc=stamp(),entryPoint=receipt['entryPoint'],assemblySha256=build['newAssemblySha256'],cases=cases,installedFilesVerified=len(package['files']),originalBackupVerified=True),indent=2)+'\n')
(folder/'Ergebnis.txt').write_text('Ladeoptimierung 16.11.2026 – integriert und getestet\n\nTextur-/Fahrzeuganfragen und vollständige Weltvorbereitung laufen überlappend. Bereit und Cache-Veröffentlichung erfolgen erst nach beiden erfolgreichen Wegen. Shader-Warmups, GPU-Rückmeldungen und vollständige Weltfreigabe bleiben erhalten. Während des Weltladens wird runInBackground vorübergehend aktiviert und anschließend der vorherige Wert wiederhergestellt.\n\nIn die vorhandene Mono-Windows-Spielversion eingebaut: '+receipt['entryPoint']+'\nNur Assembly-CSharp.dll ersetzt; alle 233 übrigen Dateien einschließlich Shader-, Welt- und Engine-Daten stimmen bytegenau mit dem bisherigen Build überein. 2190 übrige Typen vollständig strukturell unverändert. Im bestehenden WorldLoading nur exakt geprüfte Hintergrundzustands-Ergänzungen; gesamte bisherige Lade-/Bereitschaftslogik erhalten. Kein neuer Welt-/Assetexport und keine allgemeine Welt- oder FPS-Freigabe.\n\n22 Ablauf-/Fehler-/Abbruchfälle am Produktionspreloader bestanden. Tatsächliche Spielstarts bestanden: kalt DX11, Cache DX11, kalt DX12, bisheriger Hauptspielpfad DX11; jeweils automatisches Vorladen, beide Shader-Prüfungen und anschließender Wechsel in die Spielwelt mit missing=0, loading=False, timeScale=1. Spielstände und Einstellungen nach jedem Test exakt wiederhergestellt. Der frühere fehlgeschlagene Test installed01 bleibt als solcher dokumentiert; die Korrektur wurde frisch als installedV2 geprüft.\n\nKein garantierter Zeitgewinn beziffert: paralleler Unity-Import und Fokuswechsel erlauben keinen kontrollierten Vergleich. Die Verbesserung liegt im überlappenden Ladeablauf und im Weiterladen beim Fensterwechsel.\n\nDie EXE wird wie gewohnt verwendet. Originale Lade-Datei gesichert außerhalb des Spielordners: '+receipt['oldLoadingFileBackup']+'\n',encoding='utf-8')
print(json.dumps(dict(passed=True,entryPoint=receipt['entryPoint'],installedCasesPassed=len(cases),unchangedAssetsAndEngineFiles=len(package['files'])-1)),flush=True)
