"""Local filesystem/DPAPI and rejection controls only. Never launch a player."""
from pathlib import Path
import hashlib
import importlib.util
import json
import tempfile

FOLDER = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location('new_main_cold_observer', FOLDER / 'run_current.py')
m = importlib.util.module_from_spec(spec)
spec.loader.exec_module(m)
qa = m.qa_module()
results = []


def control(name, action):
    try:
        action()
    except (RuntimeError, FileNotFoundError, ValueError):
        results.append(dict(name=name, rejected=True))
        return
    raise AssertionError('Negative control accepted: ' + name)


with tempfile.TemporaryDirectory(prefix='NeonColdObserverSyntheticControls-') as folder:
    temp = Path(folder)
    (temp / 'z.bin').write_bytes(b'unchanged')
    (temp / 'Alpha.bin').write_bytes(b'first')
    initial = qa.tree_identity(temp)
    canonical = m.canonical(initial['files'])
    assert canonical == initial['files']
    assert m.canonical(list(reversed(initial['files']))) == canonical
    results.append(dict(name='Actual mixed-case filesystem QA04 full rows retained exactly', passed=True))
    (temp / 'z.bin').write_bytes(b'changedxx')  # Same byte count, changed digest.
    assert m.canonical(qa.tree_identity(temp)['files']) != canonical
    results.append(dict(name='Actual same-length changed file SHA rejected by full-tree comparison', rejected=True))
    control('Duplicate complete file path', lambda: m.canonical(canonical + [canonical[0]]))
    control('Parent path escape', lambda: m.canonical([dict(path='../Alpha.bin', bytes=1, sha256='0' * 64)]))
    control('Nonzero actual player exit', lambda: m.check_reports(temp, 1))
    (temp / 'Windows-GPU-Vorladen.txt').write_text('result=FAIL\n')
    (temp / 'Windows-Startuebergang.txt').write_text('result=PASS\n')
    control('Native failed preload cannot be relabeled PASS', lambda: m.check_reports(temp, 0))
    (temp / 'Windows-GPU-Vorladen.txt').write_text('result=PASS\nresult=FAIL\n')
    control('Duplicate report field', lambda: m.check_reports(temp, 0))
    (temp / 'Windows-GPU-Vorladen.txt').write_text('result=PASS\n')
    (temp / 'Windows-GPU-Vorladen-Cache.txt').write_text('result=PASS\n')
    control('Warm result cannot certify cold startup', lambda: m.check_reports(temp, 0))

# Actual Windows DPAPI round-trip and read-only current-user snapshot. Never
# call restore in this verification: no user preference/save write is needed.
before = m.snapshot()
encoded = json.dumps(before, sort_keys=True).encode()
encrypted = m.crypt(encoded)
assert encrypted != encoded and m.crypt(encrypted, decrypt=True) == encoded
assert m.snapshot() == before
results.append(dict(name='Actual DPAPI round-trip; current user state only read and unchanged', passed=True))
report = dict(utc=m.utc(), passed=True, observerSha256=m.sha(FOLDER / 'run_current.py'),
              unchangedQa04Sha256=m.sha(m.OBSERVER), results=results,
              scope='Local actual temporary files, strict report rejection controls and Windows DPAPI/read-only user snapshot only. No Unity/player launch, startup acceptance, visual review, world or FPS result.',
              playerLaunched=False, userStateWritten=False, fpsMeasured=False)
(FOLDER / 'Local-Verification.json').write_text(json.dumps(report, indent=2) + '\n')
print(json.dumps(report, indent=2))
