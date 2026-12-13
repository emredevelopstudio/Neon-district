"""Step 1: find the uncompressed streamed textures in resources.assets and write the Unity job list.
usage: vorbereiten.py <Data folder> <work folder>
Writes <work>/jobs.tsv (one line per unique source image: id offset size w h mips fmt linear)
and <work>/plan.json (every resS reference with its job id or null)."""
import sys, struct, json, hashlib, os
sys.path.insert(0, os.path.dirname(__file__))
from sfile import SFile, TEX2D, tex2d, read_string

UNCOMPRESSED = {3: 3, 4: 4, 5: 4, 14: 4}  # RGB24, RGBA32, ARGB32, BGRA32 -> bytes per pixel


def mip_bytes(w, h, mips, bpp, block=False):
    t = 0
    for _ in range(mips):
        t += ((w + 3) // 4) * ((h + 3) // 4) * 16 if block else w * h * bpp
        w, h = max(1, w // 2), max(1, h // 2)
    return t


def colour_space(t):
    """forward parse of the Texture2D tail; returns (linear, image data length) and checks the layout"""
    b = t['tail']; p = 4                          # readable, preprocessed, ignoreMipmapLimit (+pad)
    _, p = read_string(b, p)                      # m_MipmapLimitGroupName
    p += 4 + 4                                    # m_StreamingMipmaps (+pad), priority
    count, dim = struct.unpack('<ii', b[p:p + 8]); p += 8
    p += 6 * 4 + 4                                # texture settings, lightmap format
    cs, = struct.unpack('<i', b[p:p + 4]); p += 4
    blob, p = read_string(b, p)
    inline, = struct.unpack('<i', b[p:p + 4])
    assert count == 1 and dim == 2 and cs in (0, 1) and inline == 0, (t['name'], count, dim, cs, inline)
    return cs == 0


def main(data, work):
    os.makedirs(work, exist_ok=True)
    sf = SFile(os.path.join(data, 'resources.assets'))
    ress = open(os.path.join(data, 'resources.assets.resS'), 'rb')
    refs, jobs, seen = [], [], {}
    for o in sf.objects:
        streams = sf.streams(o)
        conv = None
        if o[3] == TEX2D and len(streams) == 1:
            t = tex2d(sf, o); _, off, size = streams[0]
            bpp = UNCOMPRESSED.get(t['fmt'])
            if bpp and not t['readable'] and t['w'] % 4 == 0 and t['h'] % 4 == 0 and min(t['w'], t['h']) >= 16:
                assert size == t['complete'] == mip_bytes(t['w'], t['h'], t['mips'], bpp), t['name']
                linear = colour_space(t)
                ress.seek(off); key = hashlib.sha1(ress.read(size)).hexdigest() + str(linear)
                if key not in seen:
                    seen[key] = len(jobs)
                    jobs.append((len(jobs), off, size, t['w'], t['h'], t['mips'], t['fmt'], int(linear)))
                conv = dict(job=seen[key], pos_fmt=t['pos_fmt'], pos_complete=t['pos_complete'],
                            bc7=mip_bytes(t['w'], t['h'], t['mips'], 0, True), name=t['name'])
        for pos, off, size in streams:
            refs.append(dict(pos=pos, off=off, size=size, conv=conv))
    with open(os.path.join(work, 'jobs.tsv'), 'w') as f:
        for j in jobs: f.write('\t'.join(map(str, j)) + '\n')
    json.dump(refs, open(os.path.join(work, 'plan.json'), 'w'))
    n = sum(1 for r in refs if r['conv'])
    print(f'{len(refs)} refs, {n} textures to pack, {len(jobs)} unique images, '
          f'{sum(j[2] for j in jobs) / 1e9:.2f} GB unique source')


if __name__ == '__main__':
    main(sys.argv[1], sys.argv[2])
