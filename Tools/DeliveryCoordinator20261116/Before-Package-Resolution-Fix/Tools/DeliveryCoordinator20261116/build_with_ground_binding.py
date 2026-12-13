"""Observe actual current ground GUID dependencies across the unchanged MAIN builder.

This supplementary receipt closes over the exact fresh Ground Source-After
file inventory and current mature-tree source ledger. It never changes source,
acceptance criteria, the builder, the QA observer or its manifest. A successful
build remains pending Windows runtime and FPS acceptance.
"""
from pathlib import Path
import argparse
import datetime
import hashlib
import json
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]


def need(value, message):
    if not value:
        raise RuntimeError(message)


def load(path):
    return json.loads(Path(path).read_text(encoding='utf-8-sig'))


def sha(path):
    h = hashlib.sha256()
    with Path(path).open('rb') as stream:
        for block in iter(lambda: stream.read(4 * 1024 * 1024), b''):
            h.update(block)
    return h.hexdigest()


def utc():
    return datetime.datetime.now(datetime.timezone.utc).isoformat()


def contained_file(relative, root=ROOT):
    need(isinstance(relative, str) and relative and '\\' not in relative and ':' not in relative and
         all(p not in ('', '.', '..') for p in relative.split('/')), 'Canonical relative input path required')
    path = (root / relative).resolve()
    need(path.is_relative_to(root) and path.is_file(), 'Input missing or outside intended workspace: ' + relative)
    need(not path.is_symlink() and not getattr(path.lstat(), 'st_file_attributes', 0) & 0x400,
         'Input reparse point not allowed: ' + relative)
    return path


def observe(expected, root=ROOT):
    rows = []
    seen = set()
    for row in expected:
        relative = row['path']
        need(relative not in seen, 'Duplicate declared dependency: ' + relative)
        seen.add(relative)
        path = contained_file(relative, root)
        actual = dict(path=relative, bytes=path.stat().st_size, sha256=sha(path))
        need(actual['sha256'] == row['sha256'] and
             ('bytes' not in row or actual['bytes'] == row['bytes']),
             'Actual current dependency differs: ' + relative)
        rows.append(actual)
    rows.sort(key=lambda row: row['path'])
    digest = hashlib.sha256(''.join(r['path'] + '|' + str(r['bytes']) + '|' + r['sha256'] + '\n'
                                  for r in rows).encode()).hexdigest()
    return dict(utc=utc(), files=rows, sha256=digest, fileCount=len(rows))


def main():
    parser = argparse.ArgumentParser(__doc__)
    parser.add_argument('--run', required=True)
    parser.add_argument('--ground', required=True)
    parser.add_argument('--world-proof', required=True)
    parser.add_argument('--world-proof-sha256', required=True)
    args = parser.parse_args()
    need(args.run.replace('-', '').replace('_', '').isalnum(), 'Safe new run name required')
    out = ROOT / 'Tools/DeliveryCoordinator20261116/Builds' / args.run
    out.mkdir(parents=True, exist_ok=False)
    save = lambda name, data: (out / name).write_text(json.dumps(data, indent=2) + '\n', encoding='utf-8')
    result = dict(utc=utc(), passed=False, windowsRuntimeTested=False, fpsMeasured=False,
                  wholeWorldComplete=False, exactCompiledSourceIdentityProven=False)
    try:
        ground = Path(args.ground).resolve()
        need(ground.is_relative_to(ROOT / 'Tools/WorldPipelineReview20261116/GroundNative'),
             'Actual contained ground run required')
        proof = Path(args.world_proof).resolve()
        need(proof.is_relative_to(ROOT / 'Tools/WorldExpansionDelivery20261116/Runs') and
             sha(proof) == args.world_proof_sha256, 'Explicit actual world proof differs')
        ground_result = load(ground / 'Result.json')
        ground_before = load(ground / 'Source-Before.json')
        ground_after = load(ground / 'Source-After.json')
        binding = load(ground / 'Actual-New-World-Binding.json')
        ground_process = load(ground / 'Process.json')
        actual_ground = ROOT / 'Projektmaterial/Strassenausbau/CityCompletion20261113/Green/Actual-Native-Ground-Cover-Proof.json'
        need(ground_result['passed'] and ground_result['observedSourceDependenciesUnchanged'] and
             ground_result['actualNativeExit'] == 0 and ground_process['exitCode'] == 0 and
             ground_before['files'] == ground_after['files'] and
             ground_before['unresolvedBuiltinOrPackageGuids'] == ground_after['unresolvedBuiltinOrPackageGuids'],
             'Actual stable native ground proof required')
        need(ground_result['newWorldBindingSha256'] == sha(ground / 'Actual-New-World-Binding.json') and
             ground_result['actualGroundProofSha256'] == sha(actual_ground) and
             load(actual_ground) == load(ground / 'Actual-Ground-Cover-Proof.json') and
             binding['worldReportSha256'] == args.world_proof_sha256 and
             Path(binding['actualWorldRun']).resolve() == proof.parent,
             'Actual fresh ground/world identity differs')
        expected = {r['path']: r for r in ground_after['files']}
        need(len(expected) == len(ground_after['files']), 'Duplicate ground dependency rows')
        ledger_rel = 'Assets/Resources/NeonMatureTrees/SourceInputs.json'
        need(ledger_rel in expected, 'Actual current mature-tree ledger missing from ground inputs')
        # Observe the ledger before trusting any of the external source pins.
        observe([expected[ledger_rel]])
        ledger = load(ROOT / ledger_rel)
        need(isinstance(ledger['files'], list) and ledger['files'], 'Current mature-tree source ledger required')
        for row in ledger['files']:
            if row['path'] in expected:
                need(expected[row['path']]['sha256'] == row['sha256'], 'Ground/mature source pin conflict')
            else:
                expected[row['path']] = row
        required_shader = 'Assets/Art/NeonMatureTrees20261113/MatureTreeFar.shader'
        need(required_shader in expected, 'Actual mature-tree far shader is not explicitly bound')
        dependencies = list(expected.values())
        before = observe(dependencies)
        save('Actual-Dependency-Before.json', before)
        builder = ROOT / 'Tools/WorldExpansionDelivery20261116/build_current.py'
        pins = [dict(path=str(p), sha256=sha(p)) for p in
                [Path(__file__).resolve(), builder, proof, ground / 'Result.json',
                 ground / 'Source-Before.json', ground / 'Source-After.json',
                 ground / 'Process.json', ground / 'Actual-New-World-Binding.json',
                 actual_ground, ground / 'Actual-Ground-Cover-Proof.json']]
        save('Input-Pins.json', dict(utc=utc(), files=pins, ground=str(ground), worldProof=str(proof),
             unresolvedBuiltinOrPackageGuids=ground_after['unresolvedBuiltinOrPackageGuids'],
             scope='Fresh native ground Resources/Assets-GUID closure plus every current mature-tree declared source pin. Package/built-in GUIDs stay explicitly unresolved here; the unchanged QA package identity checks them separately.'))
        command = [sys.executable, str(builder), '--run', args.run, '--world-proof', str(proof),
                   '--world-proof-sha256', args.world_proof_sha256]
        save('Actual-Builder-Process.json', dict(startedUtc=utc(), command=command, staged=False))
        process = subprocess.Popen(command, cwd=ROOT, creationflags=subprocess.CREATE_NO_WINDOW)
        save('Actual-Builder-Process.json', dict(startedUtc=utc(), pid=process.pid, command=command, staged=False))
        code = process.wait()
        save('Actual-Builder-Process.json', dict(finishedUtc=utc(), pid=process.pid, command=command,
                                               exitCode=code, staged=False))
        after = observe(dependencies)
        save('Actual-Dependency-After.json', after)
        need(before['files'] == after['files'], 'Actual ground/source dependencies changed during build')
        for pin in pins:
            need(sha(pin['path']) == pin['sha256'], 'Pinned helper/evidence changed during actual build')
        need(code == 0, 'Unchanged native MAIN builder failed')
        delivery_path = ROOT / 'Tools/WorldExpansionDelivery20261116/Builds' / args.run / 'Delivery.json'
        delivery = load(delivery_path)
        need(delivery['actualMainBuildSucceeded'] and delivery['mainDirectoryPromoted'] and
             delivery['observedSourceFilesUnchanged'], 'Actual stable source MAIN delivery required')
        result.update(passed=True, actualBuilderExit=code, actualMainPromoted=True,
                      allObservedGroundAndMatureDependenciesUnchanged=True,
                      dependencyCount=len(dependencies), dependencySnapshotSha256=after['sha256'],
                      delivery=str(delivery_path), deliverySha256=sha(delivery_path), buildGuid=delivery['buildGuid'],
                      scope='Actual unchanged MAIN builder succeeded; its full build tree and all current C# inputs are in its delivery. This separate receipt observes every exact native ground GUID input and mature-tree declared input before/after the build. No Windows visual/driving/FPS pass asserted.')
    except Exception as error:
        result['error'] = repr(error)
        raise
    finally:
        result['finishedUtc'] = utc()
        save('Result.json', result)
        print(json.dumps(result), flush=True)


if __name__ == '__main__':
    main()
