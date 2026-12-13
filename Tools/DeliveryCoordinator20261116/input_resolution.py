"""Resolve Unity logical package inputs from exact installed metadata only."""
from pathlib import Path
import hashlib
import json
import re


def need(value, message):
    if not value:
        raise RuntimeError(message)


def sha(path):
    h = hashlib.sha256()
    with Path(path).open('rb') as stream:
        for block in iter(lambda: stream.read(4 * 1024 * 1024), b''):
            h.update(block)
    return h.hexdigest()


def canonical(name):
    need(isinstance(name, str) and name and '\\' not in name and ':' not in name and
         all(p not in ('', '.', '..') for p in name.split('/')) and not Path(name).is_absolute(),
         'Canonical relative input path required: ' + str(name))
    return name


class InputResolver:
    def __init__(self, root):
        self.root = Path(root).resolve(strict=True)
        self.packages = {}
        self.bindings = {}
        self.metadata = []

    def _no_reparse(self, path, base):
        for part in [path, *path.parents]:
            need(not part.is_symlink() and not getattr(part.lstat(), 'st_file_attributes', 0) & 0x400,
                 'Input reparse point not allowed: ' + str(part))
            if part == base:
                break

    def _file(self, path, base):
        path = Path(path).absolute()
        self._no_reparse(path,base)
        resolved = path.resolve(strict=True)
        need(resolved.is_relative_to(base) and resolved.is_file(), 'Input outside declared root: ' + str(path))
        return resolved

    def _load(self):
        if self.metadata:
            return
        names = ['Library/PackageManager/projectResolution.json', 'Packages/packages-lock.json',
                 'Packages/manifest.json', 'ProjectSettings/ProjectVersion.txt']
        paths = [self._file(self.root / n, self.root) for n in names]
        self.resolution = json.loads(paths[0].read_text(encoding='utf-8-sig'))
        self.lock = json.loads(paths[1].read_text(encoding='utf-8-sig'))['dependencies']
        versions = re.findall(r'^m_EditorVersion:\s*(\S+)\s*$', paths[3].read_text(), re.M)
        need(len(versions) == 1, 'Exact current Unity project version required')
        context = self.resolution['context']
        need(Path(context['projectPath']).resolve() == self.root / 'Packages' and
             context['unityVersion'] == versions[0], 'Installed package resolution project/version context differs')
        inputs = {Path(p).resolve() for p in self.resolution['inputs']}
        need(paths[1] in inputs and paths[2] in inputs, 'Resolution does not declare actual manifest/lock inputs')
        self.metadata = paths

    def package(self, name):
        self._load()
        if name in self.packages:
            return self.packages[name]
        need(name in self.lock, 'Logical package absent from exact installed lock: ' + name)
        lock = self.lock[name]
        version = lock['version']
        key = name + '@' + version
        need(key in self.resolution['outputs'], 'Exact locked package absent from resolution: ' + key)
        info = self.resolution['outputs'][key]
        need(info['name'] == name and info['version'] == version and info['source'] == lock['source'],
             'Resolved package name/version/source differs from lock')
        cache = self.root / 'Library/PackageCache'
        raw_folder = Path(info['resolvedPath']).absolute()
        self._no_reparse(raw_folder,self.root)
        folder = raw_folder.resolve(strict=True)
        need(folder.is_relative_to(cache) and folder.parent == cache and folder.is_dir(),
             'Exact resolved package is outside current project PackageCache')
        package_json = self._file(folder / 'package.json', folder)
        doc = json.loads(package_json.read_text(encoding='utf-8-sig'))
        need(doc['name'] == name and doc['version'] == version, 'Actual package.json name/version differs')
        if info.get('fingerprint'):
            need(doc.get('_fingerprint') == info['fingerprint'], 'Actual package fingerprint differs')
        result = dict(name=name, version=version, folder=folder, packageJson=package_json, packageInfo=info)
        self.packages[name] = result
        return result

    def resolve(self, logical):
        canonical(logical)
        parts = logical.split('/')
        if len(parts) >= 3 and parts[0] == 'Packages':
            package = self.package(parts[1])
            physical = self._file(package['folder'].joinpath(*parts[2:]), package['folder'])
            self.bindings[logical] = dict(logicalPath=logical,
                physicalRelativePath=physical.relative_to(self.root).as_posix(),
                packageName=package['name'], packageVersion=package['version'])
            return physical
        return self._file(self.root / logical, self.root)

    def supplemental(self):
        files = {p.relative_to(self.root).as_posix(): p for p in self.metadata}
        for name in list(self.packages):
            logical = 'Packages/' + name + '/package.json'
            files[logical] = self.resolve(logical)
        return files

    def evidence(self):
        return dict(metadata=[dict(path=p.relative_to(self.root).as_posix(), bytes=p.stat().st_size,
                                   sha256=sha(p)) for p in self.metadata],
                    packages=[dict(packageInfo=p['packageInfo'], packageJson=dict(
                        path=p['packageJson'].relative_to(self.root).as_posix(),
                        bytes=p['packageJson'].stat().st_size, sha256=sha(p['packageJson'])))
                        for name, p in sorted(self.packages.items())],
                    logicalPackageBindings=[dict(row, sha256=sha(self.resolve(logical)),
                                                 bytes=self.resolve(logical).stat().st_size)
                        for logical, row in sorted(self.bindings.items())])


def verify_pins(resolver, rows):
    seen = set()
    for row in rows:
        logical = canonical(row['path'])
        need(logical not in seen, 'Duplicate declared original pin: ' + logical)
        seen.add(logical)
        path = resolver.resolve(logical)
        need(sha(path) == row['sha256'] and ('bytes' not in row or path.stat().st_size == row['bytes']),
             'Original expected input SHA/bytes differs: ' + logical)
    return seen
