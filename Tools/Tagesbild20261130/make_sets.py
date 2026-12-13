"""Write a sweep file: every line restates all daylight parameters, so the order of the
sets never matters. make_sets.py <out.txt> <name[:key=value,...]> ...
Keys are the short names below; values use '/' between components."""
import sys

OLD = dict(exposure="-.82", sky="1", grade=".83/1.15/.105/1", reflection="1", fill=".52/.625/.75", equator=".445/.515/.605",
           ground=".28/.275/.27", probes="0/0/0/1", soil="0/0/0", canopy=".40/.55/.35", bloom="1/1.32",
           clover=".19/.55/.28", dry=".40/.80/.61", humus=".43/.54/.42", moss=".17/.32/.24", litter=".60/.75/.55", gravel=".37/.36/.31")
NEW = dict(exposure="-1.20", sky=".76", grade=".60/.80/.34/1.16", reflection=".64", fill=".55/.675/.85", equator=".46/.545/.67",
           ground=".28/.28/.29", probes=".030/.042/.066/1.06", soil=".10/.135/.20", canopy=".86/.90/.82", bloom=".58/1.75",
           clover=".25/.60/.30", dry=".46/.84/.62", humus=".80/.84/.70", moss=".36/.62/.42", litter="1.40/1.50/1.70", gravel=".50/.49/.44")
FIELD = dict(exposure="NeonGraphicsPresentation.DayExposureOffset", sky="NeonCityLighting.DaySkyExposureScale", grade="NeonCityLighting.DaySkyGrade",
             reflection="NeonCityLighting.DayReflectionGain", fill="NeonCityLighting.DaySkyFill", equator="NeonCityLighting.DayEquator",
             ground="NeonCityLighting.DayGround", probes="NeonCityLighting.DayBounce", soil="NeonDayLandscape.GroundBounce",
             canopy="NeonDayLandscape.GroundCanopy", bloom="NeonGraphicsPresentation.DayBloom",
             clover="NeonDayLandscape.GroundTints[0]", dry="NeonDayLandscape.GroundTints[1]", humus="NeonDayLandscape.GroundTints[2]",
             moss="NeonDayLandscape.GroundTints[3]", litter="NeonDayLandscape.GroundTints[4]", gravel="NeonDayLandscape.GroundTints[5]")
lines = []
for spec in sys.argv[2:]:
    name, _, changes = spec.partition(":")
    if name.startswith("@"):          # raw line, e.g. @E-Abend; time=evening
        lines.append(spec[1:])
        continue
    values = dict(OLD if name.endswith("Alt") else NEW)
    for change in filter(None, changes.split(",")):
        key, value = change.split("=")
        values[key] = value
    lines.append(name + "; time=day; " + "; ".join(FIELD[k] + "=" + v.replace("/", ",") for k, v in values.items()))
open(sys.argv[1], "w", encoding="utf-8").write("\n".join(lines) + "\n")
