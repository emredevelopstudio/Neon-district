"""Minimal reader for Unity player SerializedFiles (version 22/23, no type trees).
Lists objects and the StreamingInfo references into resources.assets.resS."""
import struct, mmap

TEX2D = 28
RESS = b'resources.assets.resS'


class SFile:
    def __init__(self, path):
        self.f = open(path, 'rb')
        self.m = mmap.mmap(self.f.fileno(), 0, access=mmap.ACCESS_READ)
        m = self.m
        self.version = struct.unpack('>I', m[8:12])[0]
        assert self.version >= 22, self.version
        self.big = m[16] == 1
        assert not self.big
        meta_size, file_size, self.data_offset = struct.unpack('>IQQ', m[20:40])
        p = 48
        end = m.find(b'\0', p); self.unity = m[p:end].decode(); p = end + 1
        self.platform, = struct.unpack('<i', m[p:p + 4]); p += 4
        self.typetree = m[p] != 0; p += 1
        assert not self.typetree
        n, = struct.unpack('<i', m[p:p + 4]); p += 4
        self.types = []
        for _ in range(n):
            cid, stripped, sidx = struct.unpack('<i?h', m[p:p + 7]); p += 7
            if cid == 114: p += 16
            p += 16
            self.types.append(cid)
        n, = struct.unpack('<i', m[p:p + 4]); p += 4
        self.objects = []
        for _ in range(n):
            p = (p + 3) & ~3
            pid, start, size, tid = struct.unpack('<qqIi', m[p:p + 24]); p += 24
            self.objects.append((pid, start + self.data_offset, size, self.types[tid]))
        last = max(o[1] + o[2] for o in self.objects)
        assert last <= len(m), (last, len(m))

    def streams(self, obj):
        """(abs position of offset field, offset, size) for every resS reference inside one object"""
        _, start, size, _ = obj
        blob = self.m[start:start + size]
        key = struct.pack('<i', len(RESS)) + RESS
        out = []; i = blob.find(key)
        while i >= 0:
            off, sz = struct.unpack('<QI', blob[i - 12:i])
            out.append((start + i - 12, off, sz))
            i = blob.find(key, i + 1)
        return out


def read_string(b, p):
    n, = struct.unpack('<i', b[p:p + 4]); s = b[p + 4:p + 4 + n]
    return s, (p + 4 + n + 3) & ~3


def tex2d(sf, obj):
    """Parse the fixed head of a Texture2D (Unity 6). Returns dict with field positions."""
    _, start, size, _ = obj
    b = sf.m[start:start + size]
    name, p = read_string(b, 0)
    p += 4  # m_ForcedFallbackFormat (Unity 6 player layout: width follows directly)
    w, h, complete, stripped, fmt, mips = struct.unpack('<iiiiii', b[p:p + 24])
    return dict(name=name.decode('utf-8', 'replace'), w=w, h=h, complete=complete, stripped=stripped,
                fmt=fmt, mips=mips, readable=b[p + 24], pos_complete=start + p + 8, pos_fmt=start + p + 16, tail=b[p + 24:])
