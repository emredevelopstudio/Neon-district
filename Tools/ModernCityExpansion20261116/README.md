# Modern city source expansion

This pack contains ten distinct modern building forms assembled from real
Poly Haven photographic modules. They are **ten derived forms from two original
module kits**, not ten independently downloaded model packs. The facade, window,
door and cornice meshes retain their original PBR UVs. No historic brick wall
facade is used. The factory kit supplies contemporary loading-door hardware
inside a modern metal logistics facade with actual door/window apertures.

Original asset pages (CC0-1.0):

- https://polyhaven.com/a/modular_urban_apartments_facade
- https://polyhaven.com/a/modular_factory_facade
- https://polyhaven.com/a/corrugated_iron_02
- https://polyhaven.com/a/concrete_wall_003
- License: https://polyhaven.com/license

## Reproduce

Use Python 3.12 and the pinned development dependencies from
`requirements-tools.txt`. Dependencies may be installed into `_deps312`.

```powershell
py -3.12 Tools/ModernCityExpansion20261116/build_modular_families.py
py -3.12 Tools/ModernCityExpansion20261116/finalize_distant_glass.py
py -3.12 Tools/ModernCityExpansion20261116/validate_staged_meshes.py
```

`--finalize-existing --refresh-industrial` is a narrowly scoped recovery for the
first generation's material-key failure: it parses every completed near mesh,
checks its counts/extents against `Generation.log`, retains those exact bytes,
and regenerates only the corrected logistics hall. A complete new generation
uses the first command without recovery flags.

The distant glass pass retains the first three LOD byte streams exactly. Only
LOD3 combines the untextured source glass pane gaps within their original 3m
bay; it keeps the PBR plaster/window apertures and removes subpixel column and
loading-door bevel faces. The source material is opaque exterior glazing; this
pack does not claim accessible interiors or transparent showroom glazing.

## Native preparation and review

Only after raw validation succeeds, call
`NeonModernCityAssetPrepare.Prepare()` in the Unity Editor. `Run()` is available
as an explicit batch execute method. It creates new meshes, shared URP PBR
materials, four-LOD prefabs and one exact enclosing solid root BoxCollider in:

`Assets/Art/NeonModernCity20261116/`

The only bank written is:

`Assets/Art/NeonModernCity20261116/ModernCity.Staging.UNAPPROVED.asset`

The source/derived dependency ledger is:

`Generated/Asset-Source-Ledger.UNAPPROVED.json`

Raw validation and source preparation do **not** approve visual quality, world
placement, collision accessibility, a Windows build or FPS. The world owner
must independently render the actual prepared prefabs, measure canonical native
mesh hashes and approve the combined palette before publication. No map,
road, race, POI, current bank, runtime policy or live world is changed here.
