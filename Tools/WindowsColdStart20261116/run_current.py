"""Cold automatic menu and real scene-transition proof for a new MAIN delivery.

This observer starts only the exact supplied, already built player. It never
starts Unity, changes source/assets, substitutes a DLL, or publishes FPS claims.
The native transition probe reloads the production scene; it does not exercise
the ordinary save/load button. Inspect the preserved actual PNGs separately.
"""
from pathlib import Path
import argparse
import base64
import ctypes
from ctypes import wintypes
import datetime
import hashlib
import importlib.util
import json
import math
import os
import re
import struct
import subprocess
import sys
import time
import uuid
import winreg

ROOT = Path(__file__).resolve().parents[2]
OBSERVER = ROOT / 'WorldRecovery20261115/WindowsQa04/launch_windows_qa.py'
OBSERVER_SHA = '3e2c30e3311aa2ba1ade1cc857cc5cf8e1f62a767955e85db9c4ef7104fa46d0'
KEY = r'Software\DefaultCompany\NeonDistrictUnity'
SAVE_ROOT = Path.home() / 'AppData/LocalLow/DefaultCompany/NeonDistrictUnity'
STATE_FILES = ('neon-district-save-v1.json', 'neon-district-save-v1.json.bak',
               'neon-menu-preparation-cache-v1.json')
PNG_NAMES = ('Hauptmenue-Vorladen.png', 'Hauptmenue-Bereit.png',
             'Ladebildschirm.png', 'Spiel-nach-Laden.png')


def need(value, message):
    if not value:
        raise RuntimeError(message)


def utc():
    return datetime.datetime.now(datetime.timezone.utc).isoformat()


def load(path):
    return json.loads(Path(path).read_text(encoding='utf-8-sig'))


def sha(path):
    result = hashlib.sha256()
    with Path(path).open('rb') as stream:
        for block in iter(lambda: stream.read(4 * 1024 * 1024), b''):
            result.update(block)
    return result.hexdigest()


def save(path, value):
    with Path(path).open('x', encoding='utf-8') as stream:
        json.dump(value, stream, indent=2, allow_nan=False)
        stream.write('\n')


def pin(path):
    p = Path(path).resolve(strict=True)
    return dict(path=str(p), bytes=p.stat().st_size, sha256=sha(p))


def canonical(rows):
    need(isinstance(rows, list) and rows, 'Complete nonempty build file inventory required')
    seen = set()
    result = []
    for row in rows:
        need(set(row) == {'path', 'bytes', 'sha256'}, 'Exact full-path/bytes/SHA file row required')
        name = row['path']
        need(isinstance(name, str) and name and ':' not in name and '\\' not in name and
             all(p not in ('', '.', '..') for p in name.split('/')) and name not in seen,
             'Unsafe/duplicate complete build path')
        need(type(row['bytes']) is int and row['bytes'] >= 0 and
             re.fullmatch('[0-9a-f]{64}', row['sha256']), 'Invalid complete build file identity')
        seen.add(name)
        result.append(dict(path=name, bytes=row['bytes'], sha256=row['sha256']))
    return sorted(result, key=lambda row: row['path'])


def qa_module():
    need(sha(OBSERVER) == OBSERVER_SHA, 'Unchanged reviewed QA04 observer required')
    spec = importlib.util.spec_from_file_location('unchanged_cold_tree_qa04', OBSERVER)
    qa = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(qa)
    return qa


def identity(delivery_dir, qa):
    files = {name: pin(delivery_dir / name) for name in
             ('Delivery.json', 'Built-Main-Tree.json', 'Actual-Build-Ergebnis.json',
              'Source-Before.json', 'Source-After.json')}
    delivery = load(delivery_dir / 'Delivery.json')
    receipt = load(delivery_dir / 'Actual-Build-Ergebnis.json')
    before, after = load(delivery_dir / 'Source-Before.json'), load(delivery_dir / 'Source-After.json')
    need(delivery['actualMainBuildSucceeded'] and delivery['mainDirectoryPromoted'] and
         delivery['observedSourceFilesUnchanged'] and not delivery['exactCompiledSourceIdentityProven'],
         'Actual preserved/stable-input current MAIN delivery required; no compiled-source certainty')
    need(before['files'] == after['files'] and before['csharpPaths'] == after['csharpPaths'],
         'Actual build source inventories changed')
    exe = Path(delivery['mainExe']).resolve(strict=True)
    need(exe == ROOT / 'Builds/OpenWorldWindows/NeonDistrictOpenWorld.exe', 'Only actual MAIN player allowed')
    need(receipt['result'] == 'Succeeded' and receipt['errors'] == 0 and receipt['mapWorld'] and
         Path(receipt['output']).resolve() == exe and receipt['exeSha256'] == sha(exe) and
         uuid.UUID(receipt['buildGuid']).hex == uuid.UUID(delivery['buildGuid']).hex,
         'Current MAIN EXE/receipt/build GUID differ')
    actual = qa.tree_identity(exe.parent)
    need(canonical(actual['files']) == canonical(load(delivery_dir / 'Built-Main-Tree.json')['files']),
         'Actual complete MAIN build tree differs from delivery')
    protocol_names = {'Assets/Scripts/OpenWorld/' + n for n in
                      ('NeonGaragePreloadCheck.cs', 'NeonMenuPreloader.cs', 'NeonMenuPreloadCache.cs',
                       'NeonStartMenu.cs', 'NeonPauseMenu.Garage.cs', 'NeonWorldLoading.cs',
                       'NeonSaveSystem.cs', 'NeonGameSettings.cs')}
    protocol_rows = [row for row in after['files'] if row['path'] in protocol_names]
    need({row['path'] for row in protocol_rows} == protocol_names, 'Current startup source binding incomplete')
    for row in protocol_rows:
        p = ROOT / row['path']
        need(p.stat().st_size == row['bytes'] and sha(p) == row['sha256'],
             'Current startup source differs from observed build: ' + row['path'])
    return dict(deliveryFiles=files, buildGuid=uuid.UUID(delivery['buildGuid']).hex,
                exe=pin(exe), buildTree=actual, startupSourceRows=protocol_rows,
                observer=pin(OBSERVER), sourceCompilationIdentityProven=False)


class Blob(ctypes.Structure):
    _fields_ = [('cbData', wintypes.DWORD), ('pbData', ctypes.POINTER(ctypes.c_ubyte))]


def crypt(data, decrypt=False):
    function = ctypes.windll.crypt32.CryptUnprotectData if decrypt else ctypes.windll.crypt32.CryptProtectData
    function.argtypes = [ctypes.POINTER(Blob), ctypes.c_void_p if decrypt else wintypes.LPCWSTR,
                         ctypes.POINTER(Blob), ctypes.c_void_p, ctypes.c_void_p,
                         wintypes.DWORD, ctypes.POINTER(Blob)]
    ctypes.windll.kernel32.LocalFree.argtypes = [ctypes.c_void_p]
    buffer = ctypes.create_string_buffer(data)
    source = Blob(len(data), ctypes.cast(buffer, ctypes.POINTER(ctypes.c_ubyte)))
    destination = Blob()
    need(function(ctypes.byref(source), None if decrypt else 'Neon MAIN cold-start player state',
                  None, None, None, 1, ctypes.byref(destination)), 'Windows DPAPI state protection failed')
    try:
        return ctypes.string_at(destination.pbData, destination.cbData)
    finally:
        ctypes.windll.kernel32.LocalFree(destination.pbData)


def preferences():
    values = {}
    try:
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER, KEY, 0, winreg.KEY_READ) as key:
            for index in range(winreg.QueryInfoKey(key)[1]):
                name, value, kind = winreg.EnumValue(key, index)
                binary = isinstance(value, bytes)
                values[name] = dict(kind=kind, binary=binary,
                                    value=base64.b64encode(value).decode() if binary else value)
    except FileNotFoundError:
        return dict(existed=False, values={})
    return dict(existed=True, values=values)


def snapshot():
    files = {}
    for name in STATE_FILES:
        p = SAVE_ROOT / name
        files[name] = dict(existed=p.exists(), data=base64.b64encode(p.read_bytes()).decode() if p.exists() else None)
    return dict(preferences=preferences(), files=files)


def restore(before, output):
    current = preferences()
    changed = 0
    if current['values'] != before['preferences']['values']:
        with winreg.CreateKeyEx(winreg.HKEY_CURRENT_USER, KEY, 0, winreg.KEY_SET_VALUE) as key:
            for name, row in before['preferences']['values'].items():
                if current['values'].get(name) != row:
                    value = base64.b64decode(row['value']) if row['binary'] else row['value']
                    winreg.SetValueEx(key, name, 0, row['kind'], value)
                    changed += 1
            for name in current['values'].keys() - before['preferences']['values'].keys():
                winreg.DeleteValue(key, name)
                changed += 1
    for name, row in before['files'].items():
        p = SAVE_ROOT / name
        if row['existed']:
            data = base64.b64decode(row['data'])
            if not p.exists() or p.read_bytes() != data:
                p.parent.mkdir(parents=True, exist_ok=True)
                p.write_bytes(data)
        elif p.exists():
            p.replace(output / ('Unexpected-' + name))
    after = snapshot()
    need(after['preferences']['values'] == before['preferences']['values'] and
         after['files'] == before['files'], 'Exact player-state restoration failed')
    return dict(registryValuesRestoredExactly=True, saveFilesAndNormalCacheRestoredExactly=True,
                changedRegistryValuesRestored=changed, wholeRegistryKeyDeleted=False,
                initiallyAbsentEmptyRegistryKeyMayRemain=not before['preferences']['existed'] and after['preferences']['existed'])


def report_fields(path):
    result = {}
    for line in Path(path).read_text(encoding='utf-8-sig').splitlines():
        if '=' in line:
            key, value = line.split('=', 1)
            need(key not in result, 'Duplicate native report field: ' + key)
            result[key] = value
    return result


def check_reports(output, exit_code):
    need(exit_code == 0, 'Actual current MAIN player exit was not zero')
    cold = report_fields(output / 'Windows-GPU-Vorladen.txt')
    need(not (output / 'Windows-GPU-Vorladen-Cache.txt').exists(), 'Cold run unexpectedly used a warm cache')
    transition = report_fields(output / 'Windows-Startuebergang.txt')
    for row in (cold, transition):
        need(row.get('result') == 'PASS' and row.get('worldShadersReady') == 'True' and
             row.get('vegetationShadersReady') == 'True' and row.get('error', '') == '',
             'Native cold/transition readiness failed')
    need(cold.get('usedCache') == 'False' and cold.get('automatic') == 'True' and
         cold.get('monotonic') == 'True' and cold.get('prematureComplete') == 'False' and
         0 < float(cold['observedIntermediate']) < 1 and float(cold['progress']) == 1,
         'Native automatic cold preparation progress was not proved')
    scale = float(transition['timeScale'])
    need(transition.get('missing') == '0' and transition.get('loading') == 'False' and
         math.isfinite(scale) and scale > 0 and int(transition['releases']) > 0,
         'Native scene transition did not visibly release a complete world')
    log = (output / 'Cold-Player.log').read_text(encoding='utf-8-sig', errors='replace')
    need(re.search(r'(?mi)^\s*Version:\s*Direct3D 11(?:\.\d+)?(?:\s|\[|$)', log), 'Actual D3D11 device witness missing')
    need('MENU PRELOAD CACHE: MISS' in log and 'MENU PRELOAD READY' in log and 'WORLD LOADING READY' in log,
         'Actual cold/preload/world release log witnesses missing')
    need(not re.search(r'(?mi)(?:\b\w*Exception:|Crash!!!|WORLD LOADING FAILED|^Error:|^Assertion failed)', log),
         'Actual player logged a runtime exception/error/crash')
    images = []
    for name in PNG_NAMES:
        p = output / name
        with p.open('rb') as stream:
            header = stream.read(24)
        need(header[:8] == b'\x89PNG\r\n\x1a\n' and struct.unpack('>II', header[16:24]) == (1920, 1080),
             'Actual native1080 screenshot missing/invalid: ' + name)
        images.append(pin(p))
    return dict(cold=cold, transition=transition, images=images,
                nativeReportsHaveBuildGuid=False,
                buildBinding='Exact observed launched executable and unchanged complete delivery tree; native TXT schema has no build GUID field')


def stop_owned(process):
    if process is not None and process.poll() is None:
        process.terminate()
        try:
            process.wait(timeout=8)
        except subprocess.TimeoutExpired:
            process.kill()
            process.wait(timeout=8)


def main():
    parser = argparse.ArgumentParser(__doc__)
    parser.add_argument('--delivery', required=True)
    parser.add_argument('--output', required=True)
    args = parser.parse_args()
    delivery = Path(args.delivery).resolve(strict=True)
    output_arg = Path(args.output)
    need(output_arg.is_absolute(), 'Explicit absolute new temporary output required')
    output = output_arg.resolve()
    need(not output.exists() and not output.is_relative_to(ROOT), 'New output must be outside repository and immutable MAIN tree')
    qa = qa_module()
    before_identity = identity(delivery, qa)
    host = qa.WindowsHost()
    process = None
    before_state = None
    record = dict(utc=utc(), scope=__doc__, fpsMeasured=False, wholeWorldComplete=False,
                  visualReviewAccepted=False, ordinarySaveButtonTested=False, passed=False,
                  launcher=pin(__file__), timeoutSeconds=660)
    windows, scans = [], []
    try:
        initial = host.workload_scan(Path(before_identity['exe']['path']).name, full_modules=True)
        scans.append(initial)
        need(not initial['blockers'], 'Unity/player/compiler/build workload is active')
        output.mkdir(parents=True, exist_ok=False)
        save(output / 'Identity-Before.json', before_identity)
        before_state = snapshot()
        (output / 'State-Before.dpapi').write_bytes(crypt(json.dumps(before_state).encode()))
        need(not (output / 'PreloadCache.json').exists(), 'Actual cold cache must be absent')
        exe = Path(before_identity['exe']['path'])
        command = [str(exe), '-force-d3d11', '-screen-width', '1920', '-screen-height', '1080',
                   '-screen-fullscreen', '0', '-logFile', str(output / 'Cold-Player.log'),
                   '-neon-mute-audio', '-neon-menu-preload-check', '-neon-loading-transition-check',
                   '-neon-menu-proof', str(output)]
        # Exact argv, no shell, no passthrough, no Editor launch or auto-retry.
        process = subprocess.Popen(command, cwd=exe.parent, shell=False, stdin=subprocess.DEVNULL,
                                   stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                                   creationflags=subprocess.CREATE_NO_WINDOW)
        record.update(startedUtc=utc(), pid=process.pid, command=command,
                      buildGuid=before_identity['buildGuid'], buildTreeSha256=before_identity['buildTree']['sha256'])
        save(output / 'Actual-Process.json', record)
        print(json.dumps(dict(phase='ActualCurrentMainColdStartup', pid=process.pid, output=str(output))), flush=True)
        deadline, next_scan, focus_started = time.monotonic() + 660, 0.0, False
        while process.poll() is None:
            need(time.monotonic() < deadline, 'Actual cold startup exceeded 660 seconds')
            window = host.window(process.pid)
            windows.append(window)
            if qa.native_window(window):
                focus_started = True
            elif focus_started and not ((output / 'Windows-Startuebergang.txt').is_file() and
                                        all((output / name).is_file() for name in PNG_NAMES)):
                record['focusLostAfterFirstNativeForeground'] = True
            if time.monotonic() >= next_scan:
                scan = host.workload_scan(exe.name, process.pid)
                scans.append(scan)
                need(not scan['blockers'], 'Foreign Unity/player/compiler/build workload appeared')
                next_scan = time.monotonic() + 2
            time.sleep(.5)
        record['exitCode'] = process.returncode
        record['native'] = check_reports(output, process.returncode)
        need(focus_started and not record.get('focusLostAfterFirstNativeForeground', False),
             'Independent real native1080 foreground/visibility was missing or subsequently lost')
        after_identity = identity(delivery, qa)
        save(output / 'Identity-After.json', after_identity)
        need(after_identity == before_identity, 'Current MAIN identity changed during cold startup')
        final = host.workload_scan(exe.name, full_modules=True)
        scans.append(final)
        need(not final['blockers'], 'Foreign workload present after startup test')
        record.update(passed=True, automaticColdPreparationPassed=True, sceneTransitionPassed=True,
                      actualNative1080ForegroundObserved=True,
                      focusScope='Independent 0.5s window samples after first valid foreground; native probe itself has no focus-event fail gate; no continuous OS-focus claim',
                      graphicsScope='Actual D3D11/native1080 startup; existing user quality/loadout read; no High/scale1/FPS claim')
    except BaseException as error:
        record.update(passed=False, error=repr(error))
    finally:
        stop_owned(process)
        record['finishedUtc'] = utc()
        if output.exists():
            if before_state is not None:
                try:
                    restoration = restore(before_state, output)
                    record['stateRestoration'] = restoration
                    save(output / 'State-Restoration.json', restoration)
                except BaseException as error:
                    record.update(passed=False, stateRestorationError=repr(error))
            if not (output / 'Identity-After.json').exists():
                try:
                    after_identity = identity(delivery, qa)
                    save(output / 'Identity-After.json', after_identity)
                    record['identityUnchangedOnFailure'] = after_identity == before_identity
                except BaseException as error:
                    record['identityAfterError'] = repr(error)
            save(output / 'Host-Window-Observations.json', windows)
            save(output / 'Process-Workload-Observations.json', scans)
            save(output / 'Result.json', record)
        host.close()
    print(json.dumps(dict(passed=record['passed'], output=str(output), error=record.get('error'),
                          fpsMeasured=False, visualReviewAccepted=False, wholeWorldComplete=False)), flush=True)
    return 0 if record['passed'] else 1


if __name__ == '__main__':
    sys.exit(main())
