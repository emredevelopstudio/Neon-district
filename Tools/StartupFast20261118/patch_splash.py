"""Change only the fixed-size splash fields of this Windows player's PlayerSettings."""
from pathlib import Path
import struct
import sys

sys.path.insert(0, str(Path(__file__).with_name("python")))
import UnityPy

source, destination = map(Path, sys.argv[1:])
raw = source.read_bytes()
environment = UnityPy.load(str(source))
settings, = (obj for obj in environment.objects if obj.type.name == "PlayerSettings")
assert settings.reader.endian == "<" and str(settings.version) == "6000.6f1"
fields = settings._get_typetree_node().m_Children
names = [
    "m_SplashScreenBackgroundColor", "m_ShowUnitySplashScreen",
    "m_ShowUnitySplashLogo", "m_SplashScreenOverlayOpacity", "m_SplashScreenAnimation",
]
index = next(i for i, field in enumerate(fields) if field.m_Name == names[0])
assert [field.m_Name for field in fields[index:index + len(names)]] == names
assert [field.m_ByteSize for field in fields[index:index + len(names)]] == [16, 1, 1, 4, 4]
assert fields[index + 2].m_MetaFlag & 16384

layout = "<4fBB2xfi"
before = struct.pack(layout, .12156863, .12156863, .1254902, 1, 0, 0, 1, 1)
after = struct.pack(layout, .025, .045, .052, 1, 1, 0, 0, 0)
body = settings.get_raw_data()
assert body.count(before) == 1
offset = settings.byte_start + body.index(before)
assert raw[offset:offset + len(before)] == before
result = raw[:offset] + after + raw[offset + len(before):]
assert len(raw) == len(result)
destination.write_bytes(result)
print(f"Changed only native splash fields in PlayerSettings at byte {offset}")
