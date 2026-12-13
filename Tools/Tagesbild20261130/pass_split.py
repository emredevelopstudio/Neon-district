"""Run with qrenderdoc --python. Per-event GPU durations of frozen frames, summed
by render target and pixel shader. NEON_RDC_FRAMES: folder with .rdc files,
NEON_RDC_RESULT: output folder. Durations are replayed on the same GPU, three
passes per frame, median per event.
"""
import json
import os
from pathlib import Path
import statistics
import traceback

import renderdoc as rd

frames = Path(os.environ["NEON_RDC_FRAMES"])
out = Path(os.environ["NEON_RDC_RESULT"])
out.mkdir(parents=True, exist_ok=True)


def walk(rows, trail=()):
    for row in rows:
        yield row, trail
        yield from walk(row.children, trail + (row.customName,) if row.customName else trail)


def split(path):
    file = rd.OpenCaptureFile()
    if file.OpenFile(str(path), "", None) != rd.ResultCode.Succeeded:
        raise IOError(str(path))
    status, c = file.OpenCapture(rd.ReplayOptions(), None)
    if status != rd.ResultCode.Succeeded:
        raise RuntimeError(str(status))
    try:
        names = {r.resourceId: r.name for r in c.GetResources()}
        textures = {t.resourceId: t for t in c.GetTextures()}
        sd = c.GetStructuredFile()
        runs = []
        for _ in range(3):
            runs.append({r.eventId: r.value.d for r in c.FetchCounters([rd.GPUCounter.EventGPUDuration])})
        duration = {e: statistics.median(run.get(e, 0.0) for run in runs) for e in runs[0]}

        def target(resource):
            if resource == rd.ResourceId.Null():
                return None
            t = textures.get(resource)
            label = names.get(resource, "?")
            return "%s %dx%d %s" % (label, t.width, t.height, t.format.Name()) if t else label

        pixel = rd.ResourceId.Null()
        vertex = rd.ResourceId.Null()
        rows = {}
        markers = set()
        total = 0.0
        order = []
        for action, trail in walk(c.GetRootActions()):
            for event in action.events:
                chunk = sd.chunks[event.chunkIndex]
                if chunk.name.endswith("PSSetShader") or chunk.name.endswith("VSSetShader"):
                    child = chunk.FindChild("pShader") or chunk.FindChild("pPixelShader") or chunk.FindChild("pVertexShader")
                    if child is None:
                        child = next((chunk.GetChild(k) for k in range(chunk.NumChildren()) if chunk.GetChild(k).type.basetype == rd.SDBasic.Resource), None)
                    bound = child.AsResourceId() if child is not None else rd.ResourceId.Null()
                    if chunk.name.endswith("PSSetShader"):
                        pixel = bound
                    else:
                        vertex = bound
            if trail:
                markers.add(" / ".join(trail))
            seconds = duration.get(action.eventId, 0.0)
            if seconds <= 0:
                continue
            colour = [target(o) for o in action.outputs if o != rd.ResourceId.Null()]
            depth = target(action.depthOut)
            kind = "draw" if action.flags & rd.ActionFlags.Drawcall else "clear" if action.flags & rd.ActionFlags.Clear else "other"
            if kind == "other":
                continue  # readbacks and copies wait for the GPU queue; not a cost of their own
            key = (" + ".join(colour) if colour else "-", depth or "-", names.get(pixel, "-") if kind == "draw" else kind, " / ".join(trail))
            if key not in rows:
                rows[key] = [0.0, 0, 0, action.eventId]
                order.append(key)
            row = rows[key]
            row[0] += seconds
            row[1] += 1
            row[2] += action.numIndices * max(1, action.numInstances) // 3 if kind == "draw" else 0
            total += seconds
        result = dict(file=path.name, totalMs=total * 1000, markers=sorted(markers)[:60],
                      rows=[dict(colour=k[0], depth=k[1], shader=k[2], marker=k[3], ms=rows[k][0] * 1000, draws=rows[k][1],
                                 triangles=rows[k][2], firstEvent=rows[k][3]) for k in order])
        return result
    finally:
        c.Shutdown()
        file.Shutdown()


try:
    for path in sorted(frames.glob("*.rdc")):
        result = split(path)
        stem = path.stem.split("_frame")[0]
        (out / (stem + "-Passzeiten.json")).write_text(json.dumps(result, indent=1), encoding="utf-8")
    (out / "Passzeiten-fertig.txt").write_text("ok")
except BaseException:
    (out / "Passzeiten-Fehler.txt").write_text(traceback.format_exc())
    os._exit(1)
os._exit(0)
