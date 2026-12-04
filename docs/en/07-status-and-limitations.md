# 7. Status and limitations

[← Index](../../README.md) · [Español](../es/07-estado-y-limitaciones.md)

Status as of **25-11-2026** (version 1.0.0).

## 7.1 Verified

| Check | Result | Where |
|---|---|---|
| Build of RevitAutomation + CAD-REV for Revit 2023, 2024, 2025, 2026 and 2027 against each version's API | 0 errors, 0 warnings | Outside Revit |
| Engine tests (`CadMepRevit.Tests`) | 646 passed, 0 failed (2026-12-04) | Outside Revit |
| ISO-REV with a coordinate grid: real drainage, water-supply and electrical isometrics of 3 typical dwellings, compared with their plan drawings | All 9 grids read (±0.5 mm). Drainage: stacks and fixtures 0–4 cm from those in the plan drawing. Water supply: cold and hot water separated (100 mm), outlets of both, 1 clash listed. Electrical: 48–54 points per dwelling with circuit and height; fitted by points onto the electrical plan (58–90° rotations, 25–32 devices within 10 cm). Inside Revit, pending | Outside Revit (2026-12-03) |
| ISO-REV › Tuberías with a real drainage isometric of 3 typical dwellings | All 3 dwellings read in 3D: 21–23 runs, 6 fixtures at their «h=» height, arrival at the stack at −0.45, 2 % slopes, Ø40–Ø110, two stacks in one of them; 10–13 elbows and 3–5 tees per dwelling. Inside Revit, pending | Outside Revit (2026-12-02) |
| Real refrigerant-pipe drawing pasted as a block (roof with 16 outdoor units) with the Tuberías button | Before «no hay nada que modele»; now 55 runs and 39 elbows sized from their «3/8:5/8» labels, plus the 16 outdoor units. Inside Revit, pending | Outside Revit (2026-11-30) |
| Drawing pasted as a block («A$C…», what AutoCAD's «Paste as Block» creates): 7 test drawings put whole inside a block, as is and moved | Read and planned the same as the loose drawing; in the plan comparison only the pasted ones change. Inside Revit, pending | Outside Revit (2026-11-30) |
| CAD-REV › Luminarias with `ejemplos/luminarias/luminarias_dificiles.dxf`: rotated and scaled panels, mirrored linear fixture, wall light with inverted normal, emergency light, switch, stretched dynamic block («*U23») and typical rooms (one rotated) | 14 placed where they belong (6 families and 8 markers), including the dynamic block and the 5 luminaires of the rooms | Inside Revit 2027.4 (2026-11-29) |
| CAD-REV › Bandejas with `ejemplos/bandejas/bandejas_dificiles.dxf`: double-line cable trays (mitred and arc bends, tee, cross, concentric, eccentric and height-only reducers, 45°, 135°) and conduits (elbow, tee, cross, Ø32 → Ø25) | 8 elbows, 2 tees, 2 crosses and 4 reducers created, 0 failed | Inside Revit 2027.4 (2026-11-29) |
| CAD-REV › Conductos with `ejemplos/conductos/conductos_dificiles.dxf` (double line): concentric, ECCENTRIC and height-only reducers, rectangular → round, tee with reducer, elbows, round ducts | 7 elbows, 1 tee and 7 reducers created, 0 failed | Inside Revit 2027.4 (2026-11-29) |
| CAD-REV › Tuberías with synthetic drawings (`samples`, `ejemplos/codos/codos_dificiles.dxf`): elbows, tees, reducer, 2 % slope, 135° corner as two elbows, 3° kink without elbow, report diagnostics | 13 of 13 elbows created, 0 failed | Inside Revit 2027.4 (2026-11-28) |
| Riser in the middle of a pipe: now forms its tee (it used to be left «not allowed») | Plan comparison: only that junction changes, 0 geometric changes | Outside Revit (2026-11-28) |
| Tool harnesses (tagging, insulation, sheets, region, PDF, plant rooms, shaft, valves) | All passed (≈ 830 logic checks in total with the engine) | Outside Revit |
| Installer in a scratch folder (`/destino:`) | Installs the versions, removes old add-ins, keeps unrelated ones | Outside Revit |
| Earlier CAD MEP versions | Add-in loads; ducts created from a real HVAC drawing | Inside Revit 2025 (older version) |

## 7.2 Pending verification inside Revit

The 19-11-2026, 25-11-2026 and 27-11-2026 updates still need to be checked inside Revit 2023–2027:

- 2026-12-04: **ISO-REV · water supply with valves**: shut-off valves cutting the pipe with their label, the main valve's box, an angle stop at each outlet (outlet into the room), heat pump, hot water above cold; Autodesk families from a local cache filled by loading them once. Outside Revit, the valves fall where those of the water-supply plan are; **not yet tested inside Revit**.
- 2026-12-03: **ISO-REV with coordinates and Electricidad**: «X=/Y=» grid read and automatic placement (on top of the linked plan drawing or at project coordinates); water supply with cold and hot water separated and a clash check; new **Electricidad** button (sockets, switches and wall lights on the face of the nearest wall, lights at their height, circuit in Comments). Builds for 2023–2027, 641 tests and an unchanged plan comparison; **not yet tested inside Revit**. Details in `codigo/docs/ESPEC_ISOREV_COORDENADAS_ELECTRICIDAD_2026-12-03.md`.
- 2026-12-02: new **ISO-REV** panel (Tuberías and Conductos; ducts tested only with a synthetic isometric): preview and rotation, clicks on the stacks, fittings, slopes, drops to the fixtures, repetition on several levels and a continuous stack between floors. Builds for 2023–2027 and passes the tests (609) and the plan comparison; **not yet tested inside Revit**. Details in `codigo/docs/ESPEC_DESDE_ISOMETRICO_2026-12-02.md`.

- The tab, pulldowns and copied tools appear and work in every version.
- Actual creation of elbows, tees, crosses and reducers; pipe slopes unchanged after trimming; four-way pipe junctions reported; gap closure.
- In 3D: valves and dampers cut the runs; grilles at duct elevation, oriented and connected at the end or side.
- Cable-tray fittings.
- 2026-11-27: electrical conduit elbows, tees, crosses and reductions; pipes that cross in the drawing stay straight and unjoined; risers with the diameter of their pipe and «REVISAR» lines for small circles without SUBE/BAJA. Details in `codigo/docs/ESPEC_UNIONES_TUBERIAS_Y_TUBOS_2026-11-27.md`.
- 2026-12-02: verified inside Revit 2027 with a real 3-dwelling drawing: hot water sits 100 mm above cold and 20 of 21 drops are created. Then: Z jogs up to 75 mm straightened, impossible linking stubs up to 75 mm removed (two pipes 5 cm apart next to the heat pump) and the drop tee retried; on that drawing, outside Revit, no elbow at risk (11 before); **not yet re-tested in Revit**.
- 2026-12-02: **cold and hot water**: hot water 100 mm above cold; **drops** to fixture inlets (also inside architecture exported from Revit) with elbow or tee and an assumed standard height; filled **shut-off valves** placed as in-line valves when a family exists. Tested outside Revit with a real 3-dwelling drawing (12 fixtures, 21 drops, 15 valves) and with `ejemplos/agua_fria_caliente/agua_fria_caliente.dxf`; 582 checks pass; **not yet tested inside Revit**. Also, a DWG the reader cannot interpret (e.g. AutoCAD 2000) is no longer reported as «file locked»: the message asks to save it as DWG 2018 or DXF.
- 2026-12-01: **no slab above**, Tuberías, Conductos and Bandejas ask for the level and height (at the CAD's elevation in Revit or at a height above the level); networks without elevations and their risers move to that height. Also, planning large drawings no longer takes minutes (slope arrows: from 390 s to 26 s on a real 7-floor drawing, same result). Builds for 2023–2027 and tests pass; the height part is **not yet tested inside Revit**.
- 2026-12-01: **drawing with several floors**: floors are detected (by the empty space between them), named from their title, the one matching the level is proposed, and it is placed where drawn or aligned by the grid axes or frame on top of the reference floor; schematics and legends drawn apart are not modelled. Tested outside Revit with a real drawing of 7 stacked floors and 20 schematics (all 7 named and aligned correctly) and with `ejemplos/varias_plantas/varias_plantas.dxf`; 574 checks pass; **not yet tested inside Revit**.
- 2026-12-01: **choose the drawing from a list** of the project's CAD files and **model only one zone** (rectangle in the plan). Builds for 2023–2027, offline tests (566) and plan comparison pass; **not yet tested inside Revit**: that the list shows every CAD, that the rectangle crops correctly over a moved and rotated CAD and that whatever is left out appears in the report. Details in `codigo/docs/ESPEC_PROYECTOS_INICIADOS_2026-12-01.md`, section 5.
- 2026-12-02: **Preparar proyecto** now finds the Sistemas template by itself (Revit settings, any drive, older versions; otherwise it asks once and remembers). Before, it only looked in `C:\ProgramData\…` and failed on a PC with Revit on D:. Tested outside Revit (6 cases with test folders, and on this PC for 2023–2027); **not yet tested inside Revit on that PC**.
- 2026-12-01: **Preparar proyecto** (Prepare project) button (Proyecto panel) and its offer when Tuberías, Conductos and Bandejas start. Builds for 2023–2027 and **works inside Revit** (tested on 2026-12-01: it copies every missing family from the Sistemas template). Still to test in the other Revit versions and in a workshared model. Details in `codigo/docs/ESPEC_PROYECTOS_INICIADOS_2026-12-01.md`.
- 2026-11-28: elbow diagnostics in the report (angle, actual runs, risk and the type's families for every fitting not created; fittings Revit deletes on commit, already subtracted; reason summary under «UNIONES»). Details in `codigo/docs/ESPEC_DIAGNOSTICO_CODOS_2026-11-28.md`.
- Alignment over a moved and rotated linked CAD: **verified in Revit 2027.4 on 2026-11-28** (link placed centre to centre and rotated 21°: 41 of 42 points fit and everything lands on it). Still to check in 2023–2026.
- Placement of generic families.
- The ceiling-following rule: risers with two elbows, rectangular riser alignment, suspended ceilings, slabs in linked models.

Check `Posición`, `UNIONES`, «Pendiente antes y después», «Huecos cerrados», «ALTURA SEGÚN EL TECHO» and «ACCESORIOS, TERMINALES Y EQUIPOS DE RED» in `ultimo_informe.txt`.

## 7.3 Known limitations

- Only **model space** is read. Arcs and curved polylines are approximated by chords. Unloaded XREFs are reported, not read. Content pasted as a block («A$C…») is read inside; other named blocks holding the whole drawing are not (except their luminaires): explode them in AutoCAD.
- Fittings depend on the type's Routing Preferences; Revit can reject runs shorter than the fitting.
- An eccentric reducer (parallel axes offset by at most half the width difference) is joined; any other off-centre transition (axes neither intersect nor parallel) is left unjoined.
- Four-way pipe junctions are left for the technician (electrical conduits get crosses since 2026-11-27).
- Fittings need families in the project: the **Sistemas** (Systems) Revit template already has them. In a project with no fittings (architectural, construction or no template), if there is no library and no fallback families, none are created and the report says how to fix it (Sistemas template or Manage › Transfer Project Standards). See [Installation § 2.4](02-installation.md#24-fittings-systems-template-and-optional-families).
- Sanitary reductions are concentric (eccentric needs a family that is not available).
- Equipment areas drawn in great detail (filters, valves and flanges as loose lines) may yield odd-width pieces: review them.
- 3D markers (`DirectShape`) have no connectors: they do not connect or form systems.
- Refrigerant pipes: one pipe per line with the diameter of the largest (gas); the liquid pipe is not modelled.
- Mirrored blocks are placed rotated, not mirrored: check them if their family is not symmetric. Dynamic blocks are recognised by their original name only when the file keeps AutoCAD's link to it (`AcDbBlockRepBTag`); otherwise they stay «*U…».
- Face-based or hosted families are not placed directly (ceiling families are hosted on a horizontal reference plane «CAD-REV · techo …»); otherwise a marker is created and reported.
- Doors, windows, floors and electrical circuits are not created.
- Heights not shown in plan are `SUPUESTO` and must be reviewed.
- Only model-space DWF 6 is supported (not DWFx).
- Very dense areas (bathrooms, next to fixtures) can leave some 5- or 6-pipe junctions unjoined; the report lists them.
- ISO-REV: only 30°, single-line isometrics (double-line ducts not yet) (not oblique/cavalier); sanitary fixtures and the floor trap are not placed; points where 3 or more pipes meet (floor trap, two collectors at the same point of the stack) are left unjoined; without a coordinate grid, a stack not joined to the main one stays where the drawing estimates it. Electrical: no conduits or trunking are modelled (they are not in the isometric); the wall face is searched within 700 mm.

## 7.4 Possible next steps

Taken from the project's hand-over notes (`codigo/TRASPASO_PROYECTO.txt`, Spanish):

1. Run the full verification inside Revit listed in 7.2 and fix what the reports show.
2. Import several drawings at once (architecture + services) or resolve XREFs.
3. Connect runs to equipment when the connector is offset (short run or elbow instead of rejecting).
4. Electrical circuits from sockets to a chosen panel.
5. Doors and windows in wall openings.
6. Optionally publish the installer as a GitHub Release once it no longer embeds Autodesk families.
