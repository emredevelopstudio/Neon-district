# Candidate02: modern architectural correction

Candidate01 was visually rejected. Its brown plaster, barred windows, wall-scan
roof and apartment-style office tower must not be published as an approved pack.

Candidate02 replaces those elements with clean photographed white stucco,
graphite concrete, dark bitumen roofs, modern framed glazing, projecting
balconies, glass balustrades, canopies, parapets, vertical fins, rooftop HVAC and
tilted solar modules. Offices have actual curtain-wall geometry; the showroom
uses transparent glazing with upward-facing interior floor/display geometry.
The logistics hall has genuine loading apertures and continuous clerestory
windows rather than old warehouse window assemblies.

These are **engineered architectural forms**, not ten downloaded complete
buildings. Genuine CC0 FBX wall apertures/loading-door meshes are used exactly
as recorded by each model's `sourceModuleUsageLOD0`. Custom massing, structural
glass, frames, decks and equipment are explicitly identified in the recipe.
Every entry's primary original FBX is actually used in that model.

New official CC0 photographic PBR assets, downloaded with API MD5 verification:

- https://polyhaven.com/a/white_stucco_02
- https://polyhaven.com/a/painted_concrete_02
- https://polyhaven.com/a/bitumen

Existing original CC0 sources also used:

- https://polyhaven.com/a/modular_urban_apartments_facade
- https://polyhaven.com/a/modular_factory_facade
- https://polyhaven.com/a/metal_plate
- https://polyhaven.com/a/corrugated_iron_02

All asset licenses: https://polyhaven.com/license

Raw preparation is reproducible with the parent directory's Python3.12 tool
dependencies:

```powershell
py -3.12 Tools/ModernCityExpansion20261116/fetch_candidate02_pbr.py
py -3.12 Tools/ModernCityExpansion20261116/build_candidate02.py
py -3.12 Tools/ModernCityExpansion20261116/stage_candidate02.py --stage
py -3.12 Tools/ModernCityExpansion20261116/validate_staged_meshes.py Tools/ModernCityExpansion20261116/Candidate02/Modern-Families.UNREVIEWED.json
```

Call `NeonModernCityAssetPrepare.Prepare()` only in an owned, coordinated Unity
run. It writes the isolated staged bank at:

`Assets/Art/NeonModernCity20261116/Candidate02/ModernCity.Staging.UNAPPROVED.asset`

The original Candidate01 prefabs/materials/bank and raw manifest remain
unchanged. Candidate02 raw checks pass for ten grounded, centered models with
four distinct LODs, correct geometric/normal winding and exact source hashes.
This is not native visual approval, world placement, collision/accessibility
acceptance or a Windows/FPS measurement. Root owns those subsequent checks.
