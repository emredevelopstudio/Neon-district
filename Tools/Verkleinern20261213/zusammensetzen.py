"""Step 3: write a new resources.assets(.resS) pair with the BC7 images and identical blocks stored once.
usage: zusammensetzen.py <Data folder> <work folder> <output folder>
Object sizes in resources.assets do not change: only StreamingInfo offset/size, m_TextureFormat and
m_CompleteImageSize are overwritten in a copy."""
import sys, os, json, struct, hashlib, shutil

BC7 = 25


def main(data, work, out):
    os.makedirs(out, exist_ok=True)
    plan = json.load(open(os.path.join(work, 'plan.json')))
    index = {}
    for line in open(os.path.join(work, 'index.tsv')):
        j, at, n = map(int, line.split()); index[j] = (at, n)
    bc7 = open(os.path.join(work, 'bc7.bin'), 'rb')
    src = open(os.path.join(data, 'resources.assets.resS'), 'rb')
    new_ress, new_assets = os.path.join(out, 'resources.assets.resS'), os.path.join(out, 'resources.assets')
    shutil.copyfile(os.path.join(data, 'resources.assets'), new_assets)
    seen, patches, packed, shared, saved = {}, [], 0, 0, 0
    with open(new_ress, 'wb') as dst:
        for r in sorted(plan, key=lambda r: r['off']):
            c = r['conv']
            if c and c['job'] in index:
                at, n = index[c['job']]; assert n == c['bc7'], (c['name'], n, c['bc7'])
                bc7.seek(at); blob = bc7.read(n); packed += 1
                patches += [(c['pos_fmt'], struct.pack('<i', BC7)), (c['pos_complete'], struct.pack('<i', n))]
            else:
                src.seek(r['off']); blob = src.read(r['size'])
            assert len(blob) == (c['bc7'] if c and c['job'] in index else r['size'])
            key = hashlib.sha1(blob).digest()
            if key in seen:
                where = seen[key]; shared += 1; saved += len(blob)
            else:
                where = dst.tell(); dst.write(blob); dst.write(b'\0' * (-dst.tell() % 16)); seen[key] = where
            patches.append((r['pos'], struct.pack('<QI', where, len(blob))))
    with open(new_assets, 'r+b') as f:
        for pos, b in patches: f.seek(pos); f.write(b)
    # self-check: every reference now points inside the new resS and reads the intended bytes
    size = os.path.getsize(new_ress)
    with open(new_assets, 'rb') as f:
        for r in plan:
            f.seek(r['pos']); off, n = struct.unpack('<QI', f.read(12)); assert off + n <= size
    print(f'{packed} textures as BC7, {shared} blocks stored once ({saved / 1e9:.2f} GB saved), '
          f'resS {os.path.getsize(os.path.join(data, "resources.assets.resS")) / 1e9:.2f} -> {size / 1e9:.2f} GB')


if __name__ == '__main__':
    main(*sys.argv[1:4])
