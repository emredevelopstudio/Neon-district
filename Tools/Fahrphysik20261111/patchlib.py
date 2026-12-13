import io, re

class Patch:
    """Exact-text patcher that tolerates and preserves mixed line endings.
    Newlines in the search text match any of \\n, \\r\\n, \\r\\r\\n; inserted
    newlines reuse the ending found at the match."""
    def __init__(self, path):
        self.path = path
        data = io.open(path, "rb").read()
        self.bom = data.startswith(b"\xef\xbb\xbf")
        self.s = data[3:].decode("utf-8") if self.bom else data.decode("utf-8")

    def rep(self, old, new, count=1):
        parts = old.split("\n")
        rx = re.compile(r"(\r*\n)".join(re.escape(p) for p in parts))
        matches = list(rx.finditer(self.s))
        assert len(matches) == count, (self.path, old[:70], len(matches))
        def sub(m):
            nl = m.group(1) if m.lastindex else None
            if nl is None:
                mm = re.match(r"\r*\n", self.s[m.end():m.end() + 4])
                nl = mm.group(0) if mm else "\r\n"
            return new.replace("\n", nl)
        self.s = rx.sub(sub, self.s)

    def save(self):
        data = self.s.encode("utf-8")
        if self.bom: data = b"\xef\xbb\xbf" + data
        io.open(self.path, "wb").write(data)
