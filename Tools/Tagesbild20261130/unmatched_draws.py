"""Run with qrenderdoc --python. For the pixel shaders of the Boulevard night frame that have
no counterpart in the reference pool: where are they drawn and with which textures?
NEON_RDC_QA: folder with Frames-Nachher and Nachtprogramme, NEON_RDC_RESULT: output folder."""
import json
import os
from pathlib import Path
import sys
import traceback

import renderdoc as rd
sys.path.insert(0, str(Path(sys._getframe().f_code.co_filename).resolve().parents[1] / "Umgebung"))
from dxbc_programs import program_key

root = Path(os.environ["NEON_RDC_QA"])
out = Path(os.environ["NEON_RDC_RESULT"])
out.mkdir(parents=True, exist_ok=True)
cache = root / "Nachtprogramme"


def walk(rows):
    for row in rows:
        yield row
        yield from walk(row.children)


try:
    path = next(Path(os.environ.get("NEON_RDC_FRAMES", str(root / "Frames-Nachher"))).glob("Boulevard-Nacht_frame*.rdc"))
    file = rd.OpenCaptureFile()
    file.OpenFile(str(path), "", None)
    status, c = file.OpenCapture(rd.ReplayOptions(), None)
    names = {r.resourceId: r.name for r in c.GetResources()}
    textures = {t.resourceId: t for t in c.GetTextures()}
    missing = {}
    for r in c.GetResources():
        if r.type != rd.ResourceType.Shader:
            continue
        entry = c.GetShaderEntryPoints(r.resourceId)[0]
        shader = c.GetShader(rd.ResourceId.Null(), r.resourceId, entry)
        if not (cache / (program_key(bytes(shader.rawBytes)) + ".dxbc")).exists():
            missing[r.resourceId] = dict(name=r.name, stage=str(entry.stage), draws=0, targets={}, textures={}, firstEvent=0)
    sd = c.GetStructuredFile()
    pixel = rd.ResourceId.Null()
    for action in walk(c.GetRootActions()):
        for event in action.events:
            chunk = sd.chunks[event.chunkIndex]
            if chunk.name.endswith("PSSetShader"):
                child = chunk.FindChild("pShader")
                pixel = child.AsResourceId() if child is not None else rd.ResourceId.Null()
        if not (action.flags & rd.ActionFlags.Drawcall) or pixel not in missing:
            continue
        row = missing[pixel]
        row["draws"] += 1
        target = " + ".join(names.get(o, "?") for o in action.outputs if o != rd.ResourceId.Null()) or ("depth " + names.get(action.depthOut, "?"))
        row["targets"][target] = row["targets"].get(target, 0) + 1
        if row["draws"] <= 3:
            if not row["firstEvent"]:
                row["firstEvent"] = action.eventId
            c.SetFrameEvent(action.eventId, False)
            state = c.GetPipelineState()
            for used in state.GetReadOnlyResources(rd.ShaderStage.Pixel):
                label = names.get(used.descriptor.resource, "")
                if label:
                    row["textures"][label] = 1
    result = [dict(v, textures=sorted(v["textures"])[:14]) for v in missing.values()]
    (out / "Boulevard-ohne-Partner.json").write_text(json.dumps(result, indent=1), encoding="utf-8")
    c.Shutdown(); file.Shutdown()
except BaseException:
    (out / "Boulevard-ohne-Partner-Fehler.txt").write_text(traceback.format_exc())
    os._exit(1)
os._exit(0)
