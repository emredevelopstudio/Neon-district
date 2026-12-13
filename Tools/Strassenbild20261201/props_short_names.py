"""One-off fix 2026-12-01: shorten the texture file names of the NeonStreetProps models.

props_short_names.py <props folder>...

"outdoor_table_chair_set_01__outdoor_table_chair_set_01_chair_nor_gl_1k.jpg" pushed whole paths past
the 260-character Windows limit inside deep copies (probe runs under Buildkopien). Renames every
texture to "<short>_<rest>.jpg" (with its Unity .meta) and rewrites the names inside each .nsp header
(layout in gltf_props.py); geometry bytes stay untouched. gltf_props.py writes the short names itself now.
"""
import struct
import sys
from pathlib import Path

SHORT = {"industrial_wall_lamp": "walllamp", "outdoor_table_chair_set_01": "cafe", "rollershutter_door": "shutterdoor",
         "rollershutter_window_01": "shutterwin", "security_camera_01": "camera", "standing_chalkboard_01": "chalkboard",
         "utility_box_01": "utilbox"}


def short(model, name):
    if not name or not name.startswith(model + "__"):
        return name
    rest = name[len(model) + 2:]
    if rest.startswith(model + "_"):
        rest = rest[len(model) + 1:]
    stem = rest[:-4]
    for res in ("_1k", "_2k"):
        if stem.endswith(res):
            stem = stem[:-len(res)]
    return f"{SHORT[model]}_{stem}.jpg"


for folder in map(Path, sys.argv[1:]):
    for nsp in sorted(folder.glob("*.nsp")):
        model = nsp.stem
        data = nsp.read_bytes(); assert data[:4] == b"NSP1"
        pos = 4; count = struct.unpack_from("<i", data, pos)[0]; pos += 4
        out = bytearray(data[:8]); renames = {}
        def rstr():
            global pos
            n = struct.unpack_from("<i", data, pos)[0]; s = data[pos + 4:pos + 4 + n].decode("utf-8"); pos += 4 + n; return s
        def wstr(s):
            b = s.encode("utf-8"); out.extend(struct.pack("<i", len(b))); out.extend(b)
        for _ in range(count):
            name, diffuse, normal = rstr(), rstr(), rstr()
            wstr(name)
            for f in (diffuse, normal):
                new = short(model, f); wstr(new)
                if f and new != f: renames[f] = new
            out.extend(data[pos:pos + 12]); pos += 12
        out.extend(data[pos:])
        for old, new in renames.items():
            if (folder / old).exists():
                (folder / old).rename(folder / new)
            if (folder / (old + ".meta")).exists():
                (folder / (old + ".meta")).rename(folder / (new + ".meta"))
        nsp.write_bytes(bytes(out))
        print(folder.name, model, len(renames), "textures renamed")
