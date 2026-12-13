"""Find groups of vacant frontage positions in published parcels using read-only geometry."""
from shapely.geometry import Point
from shapely.ops import unary_union
from BuildExteriorParcels import Site, names, DEFAULT_OUTPUT, decorate, allroads
import numpy as np


def fill(index):
    site = Site(index)
    site.design()
    extensions = decorate(site, allroads)
    objects = [row for parcel in [site,*extensions.values()] for row in parcel.placements]
    # Clearance includes the original garden furniture, parked cars and container yard.
    def radius(key):
        if "container" in key: return 4.2
        if key.startswith("park-"): return 3.5
        if key in ("silver-birch","sugar-maple","norway-spruce"): return 3.7
        return 1.3
    occupied = unary_union([Point(x,z).buffer(radius(k)) for k,x,z,*_ in objects])
    site.placements.clear()
    site.ground.clear()
    site.cover.clear()
    for side in [-1,1]:
        placed = []
        for lateral in np.arange(15.,79.,5.):
            for depth in [0,-6,-13,-22,-31,-44]:
                x = side*lateral
                point = Point(site.point(x,depth))
                if occupied.distance(point)<3 or site.forbidden.distance(point)<3.5: continue
                if any(point.distance(other)<6.0 for other in placed): continue
                kind = ("silver-birch","sugar-maple","norway-spruce")[len(placed)%3]
                if site.prop(kind,x,depth,(lateral+depth)*7,.87+.06*(len(placed)%3),3):
                    placed.append(point)
            if len(placed)>=8: break
        assert len(placed)>=3, (names[index],side,len(placed))
    site.save(DEFAULT_OUTPUT,"DayEdge-"+names[index])


if __name__=="__main__":
    for index in range(3):
        fill(index)
