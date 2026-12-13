"""Grafik 2026-12-03: filters a verify-final.txt (Tools/Fahrphysik20261127/verify) down to real code differences.

Closure classes renamed by earlier method transplants (suffixes such as _tb3, $fs1, -cty) and the source path that the
compiler embeds for [CallerFilePath] (C:\\Users\\Student vs C:\\Users\\Emre) are treated as equal.
usage: python verify_echt.py <verify-final.txt>
"""
import collections
import re
import sys

PATTERN = re.compile(
    r"<>c__DisplayClass\d+_\d+(?:_[a-z]{2}\d+|\$[a-z]{2}\d+|-[a-z]{3})?"
    r"|<>c(?:_[a-z]{2}\d+|\$[a-z]{2}\d+|-[a-z]{3})?(?=::)"
    r"|g__(\w+)\|\d+_\d+(?:-[a-z]{3})?"
    r"|b__\d+(?:_\d+)?"
    r"|<>9__\d+_\d+"
    r"|C:\\Users\\\w+\\"
)

lines = open(sys.argv[1], encoding="utf-8", errors="replace").read().splitlines()
real = collections.Counter()
sample = {}
for line in lines:
    m = re.match(r"(\S+) #\d+: (.*)  =>  (.*)", line)
    if not m:
        continue
    method, a, b = m.groups()
    if PATTERN.sub("X", a) != PATTERN.sub("X", b):
        real[method] += 1
        sample.setdefault(method, (a[:170], b[:170]))
print("methods with real differences:", len(real))
for method, count in real.most_common(80):
    print(count, method)
    print("     ", sample[method][0])
    print("  => ", sample[method][1])
print("\nother lines:")
for line in lines:
    if not re.match(r"(\S+) #\d+: ", line) and not line.startswith("new method"):
        print(line)
