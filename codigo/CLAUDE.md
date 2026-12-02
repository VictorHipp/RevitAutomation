# CLAUDE.md

## What this is

RevitAutomation is a C# add-in for Revit 2023, 2024, 2025, 2026 and 2027 with a **single ribbon tab, «RevitAutomation»**. The first panel, **Proyecto**, has the **Preparar proyecto** button (`Commands/Proyecto/PrepararProyectoCommand.cs` → `CadMepRevit/Revit/ProjectPreparer.cs`: copies whatever the project is missing from Revit's Sistemas template, never overwriting; CAD-REV pipe/duct/tray buttons offer it via `ProjectPreparer.OfferBefore`; see `docs/ESPEC_PROYECTOS_INICIADOS_2026-12-01.md`; phase 1 done and confirmed working inside Revit by the user on 2026-12-01 (copies every missing family), not yet tested in other Revit versions or a workshared model; phase 2 — CAD list `Ui/CadPickerForm.cs` + `CadPlacement.ProjectCads`, optional zone crop `Core/DrawingZone.cs` with `ModelInventory.ReasonOutsideZone` — built and tested offline, not yet tested inside Revit; also several floors in one CAD — `Core/DrawingFloors.cs` (detect floors by empty space, name them from titles, order, match the Revit level, align by grid labels or frame, drop schematics/legends) + `Ui/FloorPickerForm.cs`, checked offline against a real 7-floor drawing and `ejemplos/varias_plantas/varias_plantas.dxf`, not yet inside Revit; phases 3–5 pending). Every other section is a panel with a pulldown: **CAD-REV** (the CAD→Revit engine, formerly «CAD MEP»: Tuberías, Conductos, Bandejas, Luminarias, Equipos y PCI, and Desde isométrico), **Instalaciones** (Salas técnicas; Fontanería: Patinillo, Aislamiento RITE, Llaves de local húmedo), **Etiquetado**, **Documentación** (Planos; Exportar PDF/CAD) and **Región** (sectorización).
- `src/RevitAutomation` (`RevitAutomation.dll`) builds the tab (`RevitAutomationApplication.cs`) and holds the tools copied from the user's earlier RevitAutomation project (namespaces `RevitAutomation.Addin.Commands.*`, settings under `Documents\RevitAutomation\<tool>`). The CAD-REV buttons are thin subclasses in `Commands/CadRevCommands.cs`, so every button lives in `RevitAutomation.dll` (needed for the isolated load context in 2026/2027).
- `src/CadMepRevit` (`CadMepRevit.dll`) is the CAD-REV engine. `CadRevRibbon` (App.cs) supplies its five buttons. `ModelFromCadCommand.BuildWithoutUi` is used by Salas técnicas and runs with `BuildPlan.FollowCeiling = false`.
- The user's earlier RevitAutomation project (another folder) is the source of the copied tools. It must not be modified, and its old tools must not be brought in. See `docs/ESPEC_REVITAUTOMATION_PESTANA_UNICA_2026-11-25.md`.

## Build

From the project root in PowerShell, use the .NET 10 SDK with the .NET 8 SDK in the same .NET folder (2025/2026 and the engine tests use .NET 8). If it is not on `PATH`, point `DOTNET_ROOT` at its folder. `PREPARAR_PC.cmd` (`preparar_pc.ps1`) installs whatever is missing of the .NET 10 and 8 SDKs, the .NET Framework 4.8 runtime (registry `Release` ≥ 528040; normally part of Windows, so only installed if absent, from Microsoft's offline 4.8 installer because winget only has 4.8.1) and the .NET Framework 4.8 Developer Pack (`Reference Assemblies\…\v4.8`, winget `Microsoft.DotNet.Framework.DeveloperPack_4` version 4.8), and Git (GitHub CLI only if the user answers that they will develop), through winget or the official direct links with a signature check. `-SoloDotnet` checks only the two SDKs. The Developer Pack does not change the build: without it the SDK downloads the same v4.8 reference assemblies from NuGet (`Microsoft.NETFramework.ReferenceAssemblies.net48`). Tested on 2026-11-27 with isolated .NET folders: the .NET 10 SDK alone builds all five years and runs the engine tests; the .NET 8 SDK alone cannot build 2023/2024 (C# 14 extension members in `NetFrameworkCompat.cs`) or 2027.

```powershell
$env:DOTNET_ROOT = "$env:USERPROFILE\.dotnet"
& "$env:DOTNET_ROOT\dotnet.exe" build src/RevitAutomation/RevitAutomation.csproj -c Release -f net48 -p:RevitYear=2023
& "$env:DOTNET_ROOT\dotnet.exe" build src/RevitAutomation/RevitAutomation.csproj -c Release -f net48 -p:RevitYear=2024
& "$env:DOTNET_ROOT\dotnet.exe" build src/RevitAutomation/RevitAutomation.csproj -c Release -f net8.0-windows -p:RevitYear=2025
& "$env:DOTNET_ROOT\dotnet.exe" build src/RevitAutomation/RevitAutomation.csproj -c Release -f net8.0-windows -p:RevitYear=2026
& "$env:DOTNET_ROOT\dotnet.exe" build src/RevitAutomation/RevitAutomation.csproj -c Release -f net10.0-windows -p:RevitYear=2027
```

- `src/Revit.props` (imported by both add-in projects) maps the Revit year to the framework and API. 2023 and 2024 use .NET Framework 4.8 (`net48`); 2025 and 2026 use .NET 8; 2027 uses .NET 10. It references the installed Revit API, or else NuGet `Nice3point.Revit.Api.*` (`2023.4.0`, `2024.3.0`, `2025.4.60`, `2026.4.10`, `2027.4.0`), and checks the API major version. When building several years one after another, give each its own `IntermediateOutputPath`.
- On 2026-11-25 all three years built with **0 errors and 0 warnings**. In an offline shell, set process-local `NuGetAudit=false`.
- `Directory.Build.props` sets the C# language version, nullable reference types, implicit usings and shared assembly metadata. It disables SourceLink and source-control queries, which fail on the network drive.
- Keep ACadSharp at 3.8.35.
- **Revit 2023/2024 (net48):** write code against .NET 8 and the 64-bit ElementId API as before. `src/CadMepRevit.Core/Compat/NetFrameworkCompat.cs` (compiled only for net48, imported by a global using from `Directory.Build.props`) supplies missing BCL members with C# 14 extension members (`Math.Clamp`, `double.IsFinite`, `MinBy`, `GetValueOrDefault`, `Path.GetRelativePath`, `ProcessStartInfo.ArgumentList`…); PolySharp supplies language attributes; System.Text.Json comes from NuGet. Revit 2023 has no `ElementId.Value` or `new ElementId(long)`: use `RevitIds.FromValue(long)` (`src/CadMepRevit/Compat/RevitApiCompat.cs`). `RevitAutomationApplication` resolves the bundled dependency DLLs from its folder under net48. If a net48 build fails on a new BCL member, add it to the compat file rather than changing shared code.
- `instalar.cmd`/`desinstalar.cmd` generate the installer and run it (or its saved copy) silently. **Agents must never run either script or its PowerShell counterpart.** The same applies to `PREPARAR_PC.cmd`/`preparar_pc.ps1`, which install software for all users. `crear_instalador.ps1` only offers to run it when a SDK is missing and the console is interactive.
- The 12 fallback fitting families (Autodesk content, never in Git) are listed and searched in `buscar_familias.ps1` (UTF-8 with BOM: the names have accents and a double space), used by both `crear_instalador.ps1` and `preparar_pc.ps1` (`-Familias <folder>`, `REVITAUTOMATION_FAMILIAS`, installed Revit libraries). Missing ones are a warning, never an error.
- The installer is `CAD-REVIT\Instalar_RevitAutomation.exe`, generated by `CREAR_INSTALADOR.cmd` (`crear_instalador.ps1`). Running that script is allowed: it runs all tests, builds the three years and packages them, but installs nothing. Test the exe only with `/destino:<scratch folder>`.
- Before installing, the installer removes the user's old RevitAutomation, its «CAD → Revit» module and the old CAD MEP, recognised by manifest id or class.

## Tests

`tests/CadMepRevit.Tests` is a console executable. All automated tests and plan comparisons run outside Revit.
Real drawings are optional and confidential. Copy them to a temporary folder outside the project, point `CADMEP_PLANOS` at it, and delete it afterwards. Pass a scratch directory under `obj` for generated DWG/DXF and slope reports, and keep the test's temporary files there as well.

```powershell
$env:CADMEP_PLANOS = '<temporary folder with DWG>'   # optional
$env:CADMEP_PRUEBAS = $env:CADMEP_PLANOS
$testScratch = Join-Path $PWD 'tests\CadMepRevit.Tests\obj\claude-test'
New-Item -ItemType Directory -Force -Path $testScratch | Out-Null
$env:TEMP = $testScratch
$env:TMP = $testScratch
& "$env:DOTNET_ROOT\dotnet.exe" run --project tests/CadMepRevit.Tests -c Release --no-build -- $testScratch
```

- **602 checks pass and 0 fail** (2026-12-02; `ZoneTests`, `FloorsTests`, `WaterInletTests` and `IsometricTests` added). `tests/RevitAutomation.Pruebas/<Tool>Harness` are console harnesses for the copied tools. They compile the pure-logic files only and print PASS/FAIL. `crear_instalador.ps1` runs them all. Tests tied to specific client drawings were removed for confidentiality. With `CADMEP_PLANOS` set, `SlopeTests.RunReal` and `PlacementTests.RunReal` also run on any DWG in that folder, whatever its name.
- `Program.cs` covers CAD reading, topology, dimensions and labels, DWF, inventory, performance, and error messages. Named groups cover `Slope`, `PipeFeature`, `Luminaire`, `Placement`, `Tray`, `NetworkFitting`, and `PipeOutline` (double-line pipes exported from Revit: crossings, end-cap remnants, kept pairs, drawn fitting bodies, riser circles). `ElbowCase`, `DuctCase`, `TrayCase` and `LuminaireCase` write the «difficult cases» drawings in `ejemplos/`; `PastedBlock` wraps seven of the generated drawings in an «A$C…» block (as is and moved) and checks they read the same as the loose drawing; `RefrigerantCase` writes a refrigerant-pipe drawing like the real one (metres with an mm header, pasted as a block, «3/8:5/8» labels with leader lines on an `…_INDEX` layer, outdoor units).
- `samples/*.dxf` supplies synthetic cases for tray fittings and pipe/duct fittings, gaps, and accessories. The suite also generates its own CAD fixtures.
- Before accepting a code change, compare the backup and the candidate across **all plans and all five buttons** with `tests/CadMepRevit.PlanComparison/Compare-Plans.ps1`.
- `tests/CadMepRevit.PlanComparison/Analizar-Codos.ps1 -Plano <dwg or folder>` prints the Tuberías elbows of a drawing outside Revit (angle bands, at-risk elbows from `Core/ElbowRisks.cs`, open corners, rejected encounters). `-Boton Conductos|Bandejas` does the same for those buttons; `-Boton Luminarias|EquiposPci` lists the blocks instead (real name of dynamic blocks, placement point, rotation, mirroring, footprint, floor or zone containers, placed and skipped). Its `codos` mode is compiled only with `-p:ElbowAnalysis=true`, so the «before» copy in `Compare-Plans.ps1` still builds; `Compare-Plans.ps1` reaches the floor/zone classification by reflection for the same reason. `CADMEP_DEPURAR=1` adds per-end detail of rejected encounters.
- From the candidate, use `powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/CadMepRevit.PlanComparison/Compare-Plans.ps1 -Antes <backup> -Planos <temporary folder> -AntesConUnionesActuales`. `-Calibrar` also prints gap and accessory calibration data.
- The comparison runs the actual core and `AutoPlanner` against the same simulated catalog. Review changes to classification, geometry, sizes, systems, slopes, fittings, and blocks. The script writes `Pruebas/FIRMAS_*_CODOS_TES_ACCESORIOS_20261119.json` in the candidate. These files contain drawing names, so delete them afterwards, along with the backup and the temporary drawings.

## Architecture

`CadReader` → optional DWF text and `LooseFixtures` → `AutoPlanner` → `CadPlacement` / `CadRegistration` → `MepBuilder` (`.Fittings`, `.Accessories`) → `ModelReport` → `%LOCALAPPDATA%\CadMepRevit\ultimo_informe.txt`.

### CAD-REV buttons (pulldown «CAD-REV»)

| Button | Current scope |
| --- | --- |
| Tuberías | Pipes, risers, sanitary fixtures and chambers, water equipment, and pipe accessories. Creates elbows, tees, and reductions (concentric). Reports four-way pipe encounters for manual resolution. Rolls back an individual fitting if it changes pipe slope. A pipe cut in the drawing where another passes (Revit's way of drawing a crossing) is modelled straight and not joined; the report lists these crossings. |
| Conductos | Ducts, elbows, tees, crosses, and reductions. Places grilles, diffusers, dampers, and air equipment at the associated run's elevation and orientation. |
| Bandejas | Cable trays and their accessories, and electrical conduits (since 2026-11-27), both with elbows, tees, crosses, and reductions. Conduit fittings come from the project type or the Revit library (`FittingSetup.CompleteTrayOrConduit`). |
| Luminarias | Lighting fixtures and controls. Recognizes fixtures drawn as lines and groups drawings by floor when applicable. Ceiling-mounted families use the ceiling or slab underside when found. |
| Equipos y PCI | Fire-protection, electrical, and miscellaneous device blocks, including electrical panel blocks. Panel layers used to identify equipment are excluded from run tracing. |

- Tuberías, Conductos, and Bandejas accept an optional DWF from the same plan. Apply CAD dimensions and size labels during planning. Pipe grades use `%` or `‰` labels, geometric arrows, and elevation references. Missing or conflicting slope evidence leaves affected runs horizontal. Without reference elevations, the highest axis uses a reported assumption of +2500 mm for suspended networks or −600 mm for buried networks.
- Small same-layer corner, tee, and inline gaps can be closed by extending axes within the size-based limits. Crossings and incompatible runs stay open. Inline accessories can split a run and connect both ends. A failed insertion or connection is rolled back, leaving the placed family and a report entry.
- Every button places runs, families, and markers over the linked or imported CAD using straight-line endpoints, circle centers, and top-level block insertion points. `CadPlacement` accounts for translation, rotation, and units and can link the drawing when needed. Review `Posición` in the report.

### Core (`src/CadMepRevit.Core`)

- `BlockInfo.cs` fits oriented CAD block footprints, resolves exported family/type names, and classifies block roles and chamber sizes.
- `CadModel.cs` defines geometry, drawing units, CAD records, and the entity inventory collected during reading.
- `CadReader.cs` reads model-space DWG/DXF through ACadSharp and extracts runs, blocks, circles, texts, dimensions, and leader geometry.
- `CadRegistration.cs` collects registration points and matches XY samples to estimate and check offsets.
- `DwfReader.cs` reads W2D text from DWF and aligns and merges it with CAD annotations.
- `LayerMapping.cs` classifies CAD layers into MEP kinds and supplies default sizes and heights.
- `LooseFixtures.cs` recognizes line-drawn luminaires and converts them into equivalent blocks for placement.
- `ModelInventory.cs` accounts for CAD entities and cross-checks created runs against input geometry.
- `ModelScope.cs` defines the five scopes, their allowed layers, blocks, and fittings, and default block elevations.
- `NetworkBlocks.cs` classifies scoped network blocks and finds a compatible run, attachment site, elevation, and direction.
- `NetworkBuilder.cs` cleans and joins axes, splits runs at branches and size changes, and classifies junctions.
- `NetworkComponents.cs` groups connected runs and samples points along a segment.
- `NetworkGaps.cs` proposes and validates short same-layer axis extensions and records rejected gaps.
- `Ocs.cs` converts DXF object coordinates to world coordinates, including mirrored geometry.
- `OutlineDetector.cs` derives axes and widths from parallel outlines, resolves ambiguous outlines, and handles fitting gaps and tray arcs. For pipes only (`Settings.ForPipes`): drops lines under 5 mm (`MinLineMm`), keeps edge pairs while both continue (`KeepPairs`), joins a pipe cut where another passes as one straight axis instead of a junction, never drags an end past its own nearer corner, and does not extend axes shorter than 3/4 of their width (`PipeCrossings`). See `docs/ESPEC_UNIONES_TUBERIAS_Y_TUBOS_2026-11-27.md`.
- `PipeNetworks.cs` infers pipe service and material by connected network and ranks system and type choices.
- `PipeRisers.cs` plans vertical runs from concentric pipe circles, chooses levels and directions, and splits axes at in-line risers. The riser diameter is the group circle closest to the drawn width of its pipe. A circle smaller than 80 % of its pipe without a SUBE/BAJA label nearby is not modelled and is listed for review (`RiserPlan.SmallUnlabeled`).
- `PlanDefaults.cs` holds shared automatic and wizard defaults and prepares layer geometry, units, and network inputs.
- `SizeAnnotations.cs` parses and associates dimensions and labels, propagates sizes along runs, and tracks conflicts.
- `SlopeAnnotations.cs` links slope labels, arrow geometry, and elevation references to pipe runs.
- `SlopeSolver.cs` votes on flow direction, computes shared node elevations, and reports conflicts and assumptions.
- `IsometricReader.cs` reads 30° isometric drawings (axes at 30°/150°, verticals at 90°, a horizontal on paper = 45° in plan) into 3D runs at full scale: T-joins only at real/free ends, stacks («BF-1», stack layers), parts not joined to the main one, fixtures from «h=» labels with leaders, Ø/%/material per run, elevations where the texts rule («z=», «h=», slopes rising from the stack).
- `UserRules.cs` detects unknown items and stores office overrides for layers, blocks, and line-drawn fixtures in `%APPDATA%\CadMepRevit\reglas_reconocimiento.json`.

### Revit add-in (`src/CadMepRevit`)

- `App.cs` (`CadRevRibbon`) builds the five CAD-REV buttons and their generated icons for the RevitAutomation tab; it no longer creates a tab.
- `Commands/ModelFromCadCommand.cs` runs each scoped workflow, prepares the project, registers CAD, groups model edits, and produces the report.
- `Commands/ImportCadCommand.cs` retains the off-ribbon wizard workflow and writes the latest and dated reports.
- `Commands/HelpCommand.cs` exposes help and command availability classes. Help is off the current ribbon.
- `Config/PlacementConfig.cs` holds the active fixed-height setting and the inactive `bajo_forjado` rule.
- `Headless.cs` exposes a windowless build entry point for callers with a Revit `Document`.
- `Revit/AutoPlanner.cs` creates a `BuildPlan` from CAD, scope, defaults, and catalog, with geometry, sizes, systems, slopes, and block associations.
- `Revit/BlockFamilies.cs` loads matching or placeable generic families and records substitutions for CAD blocks.
- `Revit/CadPlacement.cs` finds or links CAD and derives the CAD-to-project transform using instance geometry and core registration.
- `Revit/CeilingFinder.cs` finds ceiling or slab undersides in the project and loaded links for ceiling-mounted families.
- `Revit/FamilyLibrary.cs` locates and loads `.rfa` files. `%APPDATA%\CadMepRevit\bibliotecas.txt` lists the local Revit library and any office libraries the user adds. Treat network libraries as read-only. The index is cached in `%LOCALAPPDATA%\CadMepRevit\indice_familias.txt`.
- `Revit/FittingSetup.cs` fills missing fitting assignments from existing or library families and maps drawn outer diameters to available nominal sizes.
- `Revit/MepBuilder.cs` creates and sizes runs, places families or `DirectShape` markers, transforms geometry, and collects build diagnostics.
- `Revit/MepBuilder.Fittings.cs` creates fittings in subtransactions, tries connector arrangements, and checks that pipe slopes survive fitting insertion.
- `Revit/MepBuilder.Accessories.cs` orients network families, splits runs for inline parts, and connects terminals and equipment with rollback on failure.
- `Revit/ModelReport.cs` reconciles the inventory and build result and formats model diagnostics, with a utility for saving reports.
- `Revit/RevitCatalog.cs` reads levels, types, systems, placeable symbols, and routing capabilities from the open document.
- `Revit/UnderSlabPlacer.cs` computes slab undersides and outer section heights for the retained placement rule.
- `Ui/ChoiceForm.cs` lists choices such as the CAD floor group.
- `Ui/CadPickerForm.cs` lists the project's linked and imported CAD files (level or view, visible in the active view, file found) and offers «Modelar solo una zona»; `ModelFromCadCommand.AskForFile` is the file dialog fallback.
- `Ui/LevelPickerForm.cs` selects the Revit level and also defines the progress window.
- `Ui/ImportForm.cs` maps layers and blocks and prepares a wizard build plan.
- `Ui/PreviewForm.cs` previews the wizard plan before model creation.
- `Ui/UnknownItemsForm.cs` asks the technician to classify unknown layers and blocks and supplies answers to `UserRules`.
- `Ui/Messages.cs` provides consistent dialogs with corrective steps.
- `Ui/HelpText.cs` provides the Spanish user help.
- `Commands/IsometricCommand.cs` + `Ui/IsometricForm.cs`: «Desde isométrico» (choose drawing, isometric and levels; click the stack, plan preview with «Girar 90°», clicks on loose stacks; repeat; one TransactionGroup). `ModelFromCadCommand.BuildFromIsometric` feeds the 3D runs to the normal engine through `AutoPlanner.Create(..., fromIsometric: true)` (keeps Z; no double-line, gap or jog rules; default false leaves the five buttons unchanged).

## Conventions

- Make recognition and geometry rules work for drawings from any office. Never tailor them to test filenames, exact layers, coordinates, or a single drawing.
- Use Revit API types, methods, and parameters that compile against both supported API versions. If an API call does not compile against the referenced version, treat it as unavailable.
- Take dimensions from the drawing or another identifiable source. Mark fallback values `SUPUESTO` in the report so the technician can review them.
- Keep all model edits for one ribbon invocation inside one assimilated `TransactionGroup` so one Ctrl+Z undoes the operation.
- Write ribbon labels, dialogs, reports, user guidance, and source comments in Spanish. Error messages must explain what failed and how to correct it.
- Report build results, offline tests or simulated plan results, and verification inside Revit as distinct evidence.
- Before editing code, make and verify a complete `robocopy` backup. The project contains paths longer than 260 characters.
- Work on a local copy. Write to the network project folder only to deliver finished work, when the user asks. Keep specifications in `docs/ESPEC_*.md`. Verification reports must not name client drawings.
- Ask the user whenever requirements or expected behavior are in doubt. Use the latest specifications and reports for current behavior. Section 4 of `TRASPASO_PROYECTO.txt` describes the 2026-11-12 version.

## Confidentiality

The user's test drawings and reports come from confidential projects. Do not keep copies of them, write their names, project codes, client names or the names of people from those projects into code, tests, docs or reports (the consenting authors and contributors listed in the README are the only exception), or save them to memory. Delete local copies, generated signatures and temporary outputs when done. Any example uses generic names.

## Ceiling rule and fallback fittings (2026-11-25)

- `PlacementConfig.PLACEMENT_RULE` is `sigue_techo`. Ducts, trays, conduits and horizontal pipes with an assumed elevation keep their top 100 mm below the slab above, including slabs in linked models. They step up or down with two elbows where the slab changes. Plan XY never changes, and CAD slopes and elevations are kept. See `docs/ESPEC_ALTURA_TECHO_Y_UNIONES_2026-11-25.md`, `Core/CeilingProfile.cs` and `Revit/MepBuilder.Ceiling.cs`.
- Fitting families are also found by name meaning (`Core/FittingNames.cs`), and `familias_uniones/*.rfa` is installed as the last-resort `Familias` library.
- 2026-12-01 (checked in the Revit 2027 Project Browser): Autodesk's Spanish **Sistemas** template ships with pipe, duct, cable tray and conduit fittings (pipe ones are named e.g. `M_Codo - Soldado - Genérico`, not the 12 names in `buscar_familias.ps1`); Mecánica has pipe and duct; Fontanería only pipe; no template / Construcción has none. Revit 2023–2027 does not install the 12 fallback families as files, and the downloaded «Spain» content pack does not include them. The documentation therefore recommends the Sistemas template and treats the 12 as optional; `FittingSetup.ComoConseguirUniones` gives the same advice in the report.
- 2026-12-01: when the level has no slab above (`CeilingFinder.FloorCount == 0`), the pipe/duct/tray buttons show `Ui/HeightPickerForm.cs` (level + height: the chosen CAD instance's Z above the level, or a number) and `ModelFromCadCommand.ApplyHeight` moves networks with assumed height and their risers (shared with `BuildWithoutUi`); `BuildPlan.HeightChosen` rewords the report. `SlopeAnnotations` skips arrow search without slope labels and deduplicates arrows with a grid (a real 7-floor drawing went from 390 s to 26 s offline, identical plans).
- 2026-12-02 (offline only): cold/hot water in dwellings — `Core/WaterInlets.cs` finds bow-tie glyphs (two triangles meeting at the apex) in sanitary fixture blocks read by `CadReader.CaptureSanitary` (also nested in Revit-exported architecture) and in filled SOLID pairs on pipe layers (shut-off valves → synthetic `VALVULA DE CORTE` blocks, added in the command before `PrepareProject` so a library valve family can be found); `WaterInlets.Plan` gives `BuildPlan.Drops` (end with elbow or tee, standard inlet heights marked SUPUESTO), built in Revit by `MepBuilder.Drops.cs` after network blocks; `SeparateHotWater` lifts assumed hot/recirculation networks 100 mm and the ceiling rule lowers cold by the same. Verified in Revit 2027 by the user (separation, 20/21 drops); then, for pipes only, `NetworkBuilder.StraightenJogs` (Z jogs ≤ `PlanDefaults.MaxPipeJogMm` = 75) and `RemoveShortLinks` (stubs ≤ 75 mm joined at both ends) plus drop-tee retries — offline only. See `docs/ESPEC_AGUA_FRIA_CALIENTE_BAJADAS_2026-12-02.md`.
- When the backup already has `BuildPlan.AllowsFitting`, run `Compare-Plans.ps1` with `-AntesConUnionesActuales`.
- Not yet verified inside Revit.

## Current state

The 2026-11-19 and 2026-11-25 updates still need verification inside Revit 2023, 2024, 2025, 2026 and 2027 (tab and pulldowns, copied tools, ceiling rule). Check actual fitting creation, unchanged pipe slopes after trimming, reported four-way pipe encounters, and gap closure.
In 3D, check that valves and dampers cut the runs, and that grilles are at duct elevation, oriented, and connected at the end or side. Check tray fittings, visual alignment over a moved and rotated CAD link, and actual placement of generic families.
Inspect `Posición`, `UNIONES`, slope before and after, `Huecos cerrados`, and `ACCESORIOS, TERMINALES Y EQUIPOS DE RED` in `ultimo_informe.txt`.
See [the ceiling and fittings spec](docs/ESPEC_ALTURA_TECHO_Y_UNIONES_2026-11-25.md) and [the combined-version notes](LEEME_VERSION_COMBINADA.txt).
2026-11-27 (not yet verified inside Revit): a real test in Revit 2025 created 0 of 69 pipe fittings because no fitting family was available (project type without routing rules, no MEP library, installer built without the 12 families). The pipe double-line fixes, riser diameters, conduit fittings and family detection are in [the pipe and conduit fittings spec](docs/ESPEC_UNIONES_TUBERIAS_Y_TUBOS_2026-11-27.md). Check that crossing pipes stay straight and unjoined, that elbows/tees/reductions are created for pipes and conduits, and the «REVISAR» riser lines.
2026-11-28 (verified inside Revit 2027.4 with synthetic drawings only; not in 2023–2026, not with real drawings): elbow diagnostics in the report — angle on every elbow line; for each fitting not created, actual runs, `ElbowRisks` and the type's routing rules with size ranges; after the commit, fittings Revit deleted while resolving errors are subtracted and reported (`MepBuilder.VerifyFittingsAfterCommit`); reason summary under «UNIONES». `PipeRisers.AddJunction` now forms the tee of a riser in the middle of a pipe (list aliasing bug). Revit rejects elbows over 90° and under ~5° with the generic families, so `NetworkBuilder.SplitSharpTurns` builds corners over 90.5° (up to 170°) as two equal elbows with ≥ 300 mm / 3 × width between them, and `Classify` joins same-width kinks under 5° directly (`EnLinea`, `NearlyStraightNote`). The report lists at-risk elbows and runs Revit removes, collapses or reverses between fittings that do not fit. `ElbowCaseTests` writes `ejemplos/codos/codos_dificiles.dxf` (11 hard cases): 13 of 13 elbows created in Revit 2027.4. See [the elbow diagnostics spec](docs/ESPEC_DIAGNOSTICO_CODOS_2026-11-28.md).
2026-11-29 (verified inside Revit 2027.4 with `ejemplos/conductos/conductos_dificiles.dxf`, double-line ducts): eccentric reducers keep both axes straight (`OutlineDetector` no longer drags the shorter axis onto the longer one) and `NetworkBuilder.LinkEccentricEnds` joins the two offset ends as a transition; a duct whose two labels differ along one run (height-only change) is split between them (`AutoPlanner.SplitAtLabelChanges`, `NetworkBuilder.SplitSegment`); `LooksRoundDuct` also counts size labels of any layer within 600 mm of the layer's lines. `Analizar-Codos.ps1 -Boton Conductos`. 7 elbows, 1 tee, 7 reducers, 0 failed. See [the duct reducers spec](docs/ESPEC_CONDUCTOS_REDUCCIONES_2026-11-29.md).
2026-11-29, Bandejas (verified inside Revit 2027.4 with `ejemplos/bandejas/bandejas_dificiles.dxf`, generated by `TrayCaseTests` with the shared `DoubleLineDrawing`): `SplitAtLabelChanges` also runs for the Bandejas button (tray height 300x60 → 300x100, conduit Ø32 → Ø25 drawn as one run), and `BuildFittings` rechecks actual Revit sizes at in-line cable-tray junctions (reducer instead of «los conectores reales no coinciden»). 8 elbows, 2 tees, 2 crosses, 4 reducers, 0 failed. See [the trays and conduits spec](docs/ESPEC_BANDEJAS_TUBOS_2026-11-29.md).
2026-11-29, Luminarias (verified inside Revit 2027.4 with `ejemplos/luminarias/luminarias_dificiles.dxf`, generated by `LuminaireCaseTests`): `CadReader.BlockName`/`EffectiveName` resolve modified dynamic blocks («*U…») to their original block through the `AcDbBlockRepBTag` XData (`CadBlockRef.SourceBlockName` keeps the anonymous name); `CadReader.Placement` converts the insertion point from OCS (inverted normal) and flags mirrored inserts (`CadBlockRef.Mirrored`, rotation keeps the block's Y axis); ACadSharp explodes circles as ellipses, so `MeasureFootprint` measures ellipses and `Footprint.Fit` takes exact circles; `LooseFixtures.ClassifyGroups` tells whole floors (choose one per level) from typical rooms/zones (all placed), used by `ModelFromCadCommand` (`FloorForLevel`, `NeedsFloorChoice`, `Keep`, «Todas» option) and by `Compare-Plans` through reflection; containers are no longer asked about in «¿Qué es esto?» (`LooseFixtures.Containers`). 14 placed, all in place. See [the luminaires spec](docs/ESPEC_LUMINARIAS_BLOQUES_2026-11-29.md).
2026-11-30 (verified outside Revit only; found with a real client drawing at the office): a drawing pasted with AutoCAD's «Paste as Block» is one anonymous «A$C…» block, so CAD-REV saw no lines. `CadReader.Walk` now reads an «A$C…» block that is a piece of drawing (≥ `PastedDrawingMinEntities` = 20 entities or ≥ 6 m) as if its content were loose in model space (`CadDrawing.PastedBlocks`, `ModelInventory.ReasonPasted`); small pasted symbols stay blocks. Never call ACadSharp's `Insert.Explode()` directly: use `CadReader.ExplodeBlock`, which recomputes nested inserts (ACadSharp corrupts their scales when rotated and moves inverted-normal ones the wrong way) and MLEADER text/points (not transformed by ACadSharp); exploded circles arrive as round ellipses and are read as circles; dynamic block names are resolved once per document (`DynamicBlockNames`) because exploded copies lose their document. The same real drawing (refrigerant piping from a VRF design program, drawn in metres with an mm header) also brought: layers with the word `INDEX`/`IDX`/`LABEL(S)` are label layers, not runs (`MepKinds`); `SizeAnnotations.RefrigerantSizesMm` reads «3/8:5/8» / «1/2:3/4:7/8» (inch outside diameters of the copper pair) and the line is modelled as ONE pipe with the largest (gas), reported under «Tuberías frigoríficas»; `BlockNames.IsOutdoorUnit` (ODU, unidad exterior, condensadora) makes them equipment placed by Tuberías, at 0 mm when not linked. See [the pasted-as-block spec](docs/ESPEC_PLANO_PEGADO_COMO_BLOQUE_2026-11-30.md).
2026-12-02 (offline only; first real drainage isometric of 3 typical dwellings): new CAD-REV button **Desde isométrico** (`Core/IsometricReader.cs`, `Commands/IsometricCommand.cs`, `Ui/IsometricForm.cs`, `BuildFromIsometric`). User decisions: pipes matter most (no fixtures placed), the chosen dwelling or all identical ones, independent of any plan drawing, click on the stack + 0/90/180/270° preview, horizontal-on-paper = 45° in plan, texts rule, stack modelled per floor (from 300 mm below the lowest arrival, storey height). All 3 dwellings read correctly offline; points where 3+ pipes meet (floor trap, two collectors at one stack point) stay unjoined and are reported. The water-supply DWG of the same project cannot be opened by ACadSharp (its DXF can) and is a plan, not an isometric. Plan comparison unchanged. Not yet tested inside Revit. See [the isometric spec](docs/ESPEC_DESDE_ISOMETRICO_2026-12-02.md).
