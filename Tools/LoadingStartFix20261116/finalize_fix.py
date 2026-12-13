from pathlib import Path
from concurrent.futures import ThreadPoolExecutor,as_completed
import datetime,hashlib,json
root=Path(__file__).resolve().parents[2];folder=root/'Tools/LoadingStartFix20261116'
load=lambda p:json.loads(p.read_text(encoding='utf-8-sig'))
def sha(p):
    with p.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
build=load(folder/'Build.json');package=load(folder/'Package.json');install=load(folder/'Installation.json')
assert install['installed'] and install['afterSha256']==build['afterSha256']
for path,digest in build['sourceHashes'].items():assert sha(root/path)==digest
cases=[]
for name in ['Fresh02','Continue03','Fallback01','Installed01']:
    row=load(folder/'Tests'/name/'Actual-Process.json')
    assert row['passed'] and row['exitCode']==0 and row['normalSaveApi'] and row['managedAssemblySha256']==build['afterSha256']
    assert row['stateRestoration']['saveFilesRestoredExactly'] and row['stateRestoration']['playerPrefsValuesRestoredExactly']
    cases.append(dict(case=name,passed=True,report=row['report'],stateRestored=True))
assert load(folder/'Tests/Installed01/Actual-Process.json')['installed']
def verify(row):
    path=Path(package['baseline'])/row['path'];expected=build['afterSha256'] if row['path']==package['onlyChangedPackagedFile'] else row['baselineSha256']
    assert sha(path)==expected,'Installed game changed: '+row['path']
with ThreadPoolExecutor(max_workers=4) as pool:
    for result in as_completed([pool.submit(verify,row) for row in package['files']]):result.result()
assert sha(folder/'Before/Assembly-CSharp.dll')==build['beforeSha256']
install.update(installedNormalMenuStartTested=True,installedNormalMenuCase='Installed01',verifiedUtc=datetime.datetime.now(datetime.timezone.utc).isoformat(),cases=cases,sourceHashes=build['sourceHashes'],preservationProof=build['preservationProof'],scope='Managed menu/restore fix in retained player. All world, shader and engine assets byte-identical. Full vegetation/world shader GPU readiness and final camera frames retained. No new native world export or general world/FPS approval.')
(folder/'Installation.json').write_text(json.dumps(install,indent=2)+'\n')
(folder/'Final-Verification.json').write_text(json.dumps(dict(passed=True,entryPoint=install['entryPoint'],assemblySha256=build['afterSha256'],cases=cases,unchangedPackagedFiles=len(package['files'])-1,originalBackupVerified=True),indent=2)+'\n')
for name in ['Installation.json','Change-Manifest.json','Final-Verification.json']:
    path=root/'Tools/LoadingOptimization20261116'/('Installed/'+name if name=='Installation.json' else name)
    old=load(path);old['supersededBySavedStartFix']=str(folder/'Installation.json');old['normalSaveMenuPathCoveredByLaterFix']=True
    path.write_text(json.dumps(old,indent=2)+'\n')
(folder/'Ergebnis.txt').write_text('Startkorrektur 16.11.2026\n\nDer echte Menüweg zum gespeicherten Standort wurde bisher nicht durch den Diagnose-Neustart geprüft. Bei Standort-Wiederherstellung fehlten Hintergrundfortschritt und verdecktes schnelles Streaming. Außerdem konnte der Start vor dem Szenenwechsel an einem Render-Ende-Wartepunkt bei minimiertem Fenster hängen.\n\nKorrektur: durchgehende temporäre Hintergrundfreigabe durch den Start-Cover, Update-Frame statt Render-Ende im Startknopf-Ablauf, verdeckte Stadtdarstellung während des Standortaufbaus, vorhandener schneller Streamingmodus und die gleiche Abfahrtsreichweite wie bei Schnellreise. Bei unsicherer Position erfolgt der normale Hausstart mit erhaltenem geladenen Fortschritt. Der originale SafeSurface-Test bleibt im ausführbaren Code unverändert. Shader-Warmups, GPU-Rückmeldungen und finale echte Kameraframes bleiben vollständig aktiv.\n\nTatsächliche normale Speicher-APIs getestet: neues Spiel unter DX12, vorhandener Spielstand unter DX11, gültiger Prüfsummen-Spielstand mit künstlich unsicherer Höhe und Haus-Rückfall, installierte bisherige EXE mit normalem Spielstand. Alle Fälle bestanden; alle Spielstände und PlayerPrefs nach den Tests exakt wiederhergestellt. Frühere fehlgeschlagene Fälle bleiben als solche dokumentiert.\n\n233 übrige Dateien einschließlich Engine, Welt und Shadern bytegenau unverändert. Kein neuer Welt-/Assetexport und keine allgemeine Welt-/FPS-Freigabe.\n\nSpiel: '+install['entryPoint']+'\nVorherige Lade-/Startdatei gesichert: '+install['originalBackup']+'\n',encoding='utf-8')
print(json.dumps(dict(passed=True,entryPoint=install['entryPoint'],normalStartCasesPassed=len(cases),unchangedEngineWorldShaderFiles=len(package['files'])-1)),flush=True)
