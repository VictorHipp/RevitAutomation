using System.Windows.Forms;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using CadMepRevit.Core;
using CadMepRevit.Revit;
using CadMepRevit.Ui;

namespace CadMepRevit.Commands;

/// <summary>
/// Botón «Modelar desde CAD». Sin campos ni medidas: lee el plano, hace el inventario, pregunta SOLO la planta
/// (si el proyecto tiene varios niveles), modela con el motor de CadMepRevit2 (MepBuilder.Build: una sola
/// transacción, eje a la altura sobre el nivel) y termina con un informe que cuadra el inventario.
/// </summary>
[Transaction(TransactionMode.Manual)]
[Regeneration(RegenerationOption.Manual)]
public class ModelFromCadCommand : IExternalCommand
{
    private static string? _lastFolder;
    /// <summary>Por plano (ruta), cómo se colocó la planta la última vez en esta sesión de Revit: alineada y sobre cuál.</summary>
    private static readonly Dictionary<string, (bool Aligned, string? Reference)> _floorMemory = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Lo último elegido en «No hay forjado encima» en esta sesión: a la cota del CAD o a una altura sobre el nivel.</summary>
    private static (bool AtCad, double HeightMm) _heightMemory = (true, PlanDefaults.HeightAboveLevelMm);

    /// <summary>Qué modela este botón (null = todo, como el antiguo «Modelar desde CAD»).</summary>
    protected virtual ModelScope? Scope => null;

    private string Title => Scope is ModelScope s ? "Modelar " + ModelScopes.Label(s).ToLowerInvariant() : "Modelar desde CAD";

    /// <summary>¿Necesita este botón tipos de tramo (tubería, conducto, bandeja, tubo)?</summary>
    private bool NeedsCurveTypes => Scope is null or ModelScope.Tuberias or ModelScope.Conductos or ModelScope.Bandejas;

    /// <summary>
    /// Cuadro de abrir archivo: sin CAD en el proyecto, con «Otro archivo…» o si el elegido no está en disco (un CAD
    /// importado no guarda su ruta). Se abre en el CAD vinculado seleccionado o en la carpeta de los vinculados.
    /// </summary>
    private string? AskForFile(System.Windows.Forms.IWin32Window owner, Document doc, UIDocument uidoc, string? wantedName)
    {
        var linkedCad = CadPlacement.LinkedCadFiles(doc, uidoc.Selection.GetElementIds());
        string? suggested = linkedCad.Where(f => f.Selected).Select(f => f.Path).FirstOrDefault() ??
                            (linkedCad.Count == 1 && wantedName is null ? linkedCad[0].Path : null);
        // Sin ruta no se llama a GetDirectoryName: en .NET Framework 4.8 (Revit 2023/2024) falla con una cadena vacía.
        string? linkedFolder = (suggested ?? linkedCad.Select(f => f.Path).FirstOrDefault()) is { Length: > 0 } any
            ? Path.GetDirectoryName(any) : null;
        using var dlg = new OpenFileDialog
        {
            Title = $"CAD-REV · {Title}: " +
                    (wantedName != null ? $"busque el archivo de '{wantedName}' (no se encuentra su ruta en el proyecto)" :
                     suggested != null ? $"elija el plano (DWG o DXF) — vinculado: {Path.GetFileName(suggested)}" :
                     "elija el plano (DWG o DXF)"),
            Filter = "Planos CAD (*.dwg;*.dxf)|*.dwg;*.dxf|AutoCAD DWG (*.dwg)|*.dwg|DXF (*.dxf)|*.dxf",
            CheckFileExists = true,
            InitialDirectory = linkedFolder ?? _lastFolder ?? "",
            FileName = wantedName ?? (suggested != null ? Path.GetFileName(suggested) : "")
        };
        if (dlg.ShowDialog(owner) != DialogResult.OK) return null;
        _lastFolder = Path.GetDirectoryName(dlg.FileName);
        return dlg.FileName;
    }

    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        var uiapp = commandData.Application;
        var uidoc = uiapp.ActiveUIDocument;

        // ---- Requisitos previos (solo lectura; los mismos que el asistente)
        if (uidoc?.Document is not { } doc)
        {
            Messages.Error("No hay ningún proyecto abierto.", "Abra o cree un proyecto de Revit y vuelva a pulsar el botón.");
            return Result.Cancelled;
        }
        if (doc.IsFamilyDocument)
        {
            Messages.Error("Está abierto un archivo de familia.", "Este botón trabaja en proyectos. Cambie a un proyecto (.rvt) y vuelva a intentarlo.");
            return Result.Cancelled;
        }
        if (doc.IsReadOnly)
        {
            Messages.Error("El proyecto está abierto en solo lectura.", "Guarde una copia editable o ábralo con permisos de escritura.");
            return Result.Cancelled;
        }
        RevitCatalog catalog;
        try { catalog = RevitCatalog.Load(doc); }
        catch (Exception ex)
        {
            Messages.Error("No se pudieron leer los tipos del proyecto.", "Vuelva a intentarlo. Si persiste, guarde, cierre y abra de nuevo el proyecto.", ex.ToString());
            return Result.Failed;
        }
        if (catalog.Levels.Count == 0)
        {
            Messages.Error("El proyecto no tiene niveles.", "Abra una vista de alzado y cree un nivel (Arquitectura > Nivel). Después repita el comando.");
            return Result.Cancelled;
        }
        // ---- Proyecto iniciado con otra plantilla: si falta lo que necesita este botón (tipos o uniones), se ofrece
        //      «Preparar proyecto» (copia de la plantilla Sistemas sin sobrescribir nada). Ver ESPEC_PROYECTOS_INICIADOS.
        string? prepareNote = null;
        if (Scope is not null && NeedsCurveTypes)
        {
            if (!ProjectPreparer.OfferBefore(doc, Scope, out prepareNote)) return Result.Cancelled;
            if (prepareNote?.StartsWith("Proyecto preparado", StringComparison.Ordinal) == true)
            {
                try { catalog = RevitCatalog.Load(doc); }
                catch (Exception ex)
                {
                    Messages.Error("No se pudieron leer los tipos del proyecto después de prepararlo.", "Vuelva a pulsar el botón.", ex.ToString());
                    return Result.Failed;
                }
            }
        }
        var neededKinds = Scope is ModelScope sk ? MepKinds.All.Where(k => ModelScopes.Includes(sk, k)).ToList() : MepKinds.All.ToList();
        if (Scope is ModelScope && NeedsCurveTypes && neededKinds.All(k => catalog.Types.GetValueOrDefault(k)?.Count is null or 0))
        {
            Messages.Error($"El proyecto no tiene tipos de {string.Join(" ni de ", neededKinds.Select(k => MepKinds.Label(k).ToLowerInvariant()))}.",
                RevitCatalog.HowToGetTypes(neededKinds[0]));
            return Result.Cancelled;
        }
        if (Scope is null && catalog.Types.Values.All(t => t.Count == 0))
        {
            Messages.Error("El proyecto no tiene tipos de tubería, conducto, bandeja ni tubo eléctrico.",
                "Cree el proyecto con una plantilla MEP de Revit ('Sistemas', 'Mecánica', 'Fontanería' o 'Eléctrica') " +
                "o copie los tipos desde otro proyecto con Gestionar > Transferir normas de proyecto.");
            return Result.Cancelled;
        }
        var extraDecisions = new List<string>();
        if (prepareNote != null) extraDecisions.Add(prepareNote);
        if (Scope is null && catalog.Types[MepKind.Tuberia].Count == 0 && catalog.Types[MepKind.Conducto].Count == 0)
            extraDecisions.Add("El proyecto no tiene tipos de tubería ni de conducto (¿plantilla de Arquitectura?): se continúa sin preguntar " +
                               "y solo se crean muros y bloques. Para tuberías y conductos use la plantilla 'Sistemas' o transfiera los tipos.");

        var owner = new RevitWindow(uiapp.MainWindowHandle);

        // ---- Plano. Si el proyecto tiene CAD vinculados o importados, se elige de la lista (con su nivel o vista y si se
        //      ve en la vista activa) y, si se quiere, solo una zona. El cuadro de abrir archivo solo sale si no hay
        //      ninguno, si el usuario pide otro archivo o si el elegido no se encuentra en disco (p. ej. importado).
        string? path = null;
        ElementId? chosenCad = null;
        string? chosenName = null;
        bool zoneWanted = false;
        var projectCads = CadPlacement.ProjectCads(doc, uidoc.ActiveView, uidoc.Selection.GetElementIds());
        if (projectCads.Count > 0)
        {
            using var pickCad = new CadPickerForm(Title, projectCads);
            if (pickCad.ShowDialog(owner) != DialogResult.OK) return Result.Cancelled;
            zoneWanted = pickCad.Zone;
            if (pickCad.Selected is { } chosen)
            {
                chosenCad = chosen.Id;
                chosenName = chosen.Name;
                if (chosen.FileExists) path = chosen.Path;
            }
        }

        // ---- Zona (opcional): rectángulo en la vista activa, que tiene que ser una planta.
        (XYZ Min, XYZ Max)? zone = null;
        if (zoneWanted)
        {
            if (uidoc.ActiveView is not ViewPlan)
            {
                Messages.Error("Para modelar solo una zona, la vista activa tiene que ser una planta.",
                    "Abra la planta donde se ve el CAD y vuelva a pulsar el botón; o desmarque «Modelar solo una zona».");
                return Result.Cancelled;
            }
            try
            {
                var box = uidoc.Selection.PickBox(Autodesk.Revit.UI.Selection.PickBoxStyle.Crossing,
                    "CAD-REV: dibuje el rectángulo de la zona que quiere modelar (clic en una esquina y clic en la opuesta). Esc cancela.");
                zone = (box.Min, box.Max);
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
        }

        if (path is null) path = AskForFile(owner, doc, uidoc, chosenName);
        if (path is null) return Result.Cancelled;

        // ---- Inventario del plano (capas, bloques, textos, cotas)
        CadDrawing drawing;
        // Reglas de la oficina antes de leer: dicen también qué capas tienen luminarias dibujadas con líneas.
        UserRules.Current = UserRules.Load();
        Cursor.Current = Cursors.WaitCursor;
        var readClock = System.Diagnostics.Stopwatch.StartNew();
        try { drawing = CadReader.Read(path, new CadReader.Options { ReadLinesInsideBlocks = PlanDefaults.ReadLinesInsideBlocks }); readClock.Stop(); }
        catch (CadReadException ex) { Messages.Error(ex.Message, ex.HowToFix); return Result.Cancelled; }
        catch (Exception ex)
        {
            Messages.Error("Error inesperado al leer el CAD.", "Pruebe a guardar el plano como DXF o DWG 2018 y vuelva a intentarlo.", ex.ToString());
            return Result.Cancelled;
        }
        finally { Cursor.Current = Cursors.Default; }
        if (drawing.Segments.Count == 0 && drawing.Blocks.Count == 0 && drawing.FixtureShapes.Count == 0 &&
            !(Scope == ModelScope.Tuberias && drawing.Circles.Count > 0))
        {
            Messages.Error("El plano no contiene líneas ni bloques en el espacio modelo.",
                "Compruebe que los tramos están dibujados con LÍNEA o POLILÍNEA y las bajantes con CÍRCULO en el espacio modelo (no en una presentación) y que no son una referencia externa (XREF) sin unir.",
                string.Join("\n", drawing.Warnings));
            return Result.Cancelled;
        }

        // ---- Unidades absurdas en la cabecera (p. ej. dice mm y está dibujado en metros): se corrigen antes de nada.
        LayerPlanning.FixImplausibleUnits(drawing);

        // ---- Lo que el programa no reconoce por su nombre: se pregunta UNA vez y se recuerda para los siguientes planos.
        {
            double uk = DrawingUnits.ToMillimeters(drawing.HeaderUnit ?? DrawingUnit.Milimetros);
            var unknownLayers = Unrecognized.Layers(drawing);
            if (Scope == ModelScope.Tuberias) unknownLayers.RemoveAll(l => PipeNetworks.LayerKind(l.Layer) == MepKind.Tuberia);
            // Las capas (líneas) solo importan a los botones de tramos: «Luminarias» y «Equipos y PCI» colocan bloques y
            // reconocen solas las capas de luminarias; preguntar por capas ahí solo confunde.
            if (Scope is ModelScope.Luminarias or ModelScope.EquiposPci) unknownLayers.Clear();
            var unknownBlocks = Unrecognized.Blocks(drawing, uk);
            if (unknownLayers.Count + unknownBlocks.Count > 0)
            {
                using var ask = new UnknownItemsForm(Path.GetFileName(path), unknownLayers, unknownBlocks);
                var answer = ask.ShowDialog(owner);
                if (answer == DialogResult.Cancel) return Result.Cancelled;
                if (answer == DialogResult.OK && ask.LayerAnswers.Count + ask.BlockAnswers.Count > 0)
                {
                    foreach (var (l, kind) in ask.LayerAnswers) UserRules.Current.Layers[l] = kind;
                    foreach (var (b, role) in ask.BlockAnswers) UserRules.Current.Blocks[b] = role;
                    foreach (var l in ask.FixtureLayerAnswers)
                        if (!UserRules.Current.FixtureLayers.Contains(l, StringComparer.OrdinalIgnoreCase)) UserRules.Current.FixtureLayers.Add(l);
                    string err = UserRules.Current.Save();
                    extraDecisions.Add($"Reconocimiento: el usuario ha dicho qué son {ask.LayerAnswers.Count} capas y {ask.BlockAnswers.Count} bloques " +
                                       (err.Length == 0 ? $"(guardado en {UserRules.DefaultPath} para los siguientes planos)." : $"(no se pudo guardar: {err})."));
                    // Capas que el usuario dice que son luminarias dibujadas con líneas: se vuelve a leer el plano para recogerlas.
                    if (ask.FixtureLayerAnswers.Count > 0)
                    {
                        try
                        {
                            drawing = CadReader.Read(path, new CadReader.Options { ReadLinesInsideBlocks = PlanDefaults.ReadLinesInsideBlocks });
                            LayerPlanning.FixImplausibleUnits(drawing);
                        }
                        catch (Exception ex) { extraDecisions.Add("No se pudo volver a leer el plano para las capas de luminarias: " + ex.Message); }
                    }
                }
                int pending = unknownLayers.Count(x => UserRules.Current.LayerRule(x.Layer) is null) +
                              unknownBlocks.Count(x => UserRules.Current.BlockRule(x.Block) is null);
                if (pending > 0)
                    extraDecisions.Add($"Sin reconocer (no se modelan; se preguntará la próxima vez): " +
                        string.Join(", ", unknownLayers.Where(x => UserRules.Current.LayerRule(x.Layer) is null).Select(x => $"capa '{x.Layer}'")
                            .Concat(unknownBlocks.Where(x => UserRules.Current.BlockRule(x.Block) is null).Select(x => $"bloque '{x.Block}'")).Take(30)));
            }
        }

        // ---- Zona: se deja en el dibujo solo lo que cae dentro del rectángulo. Para saber qué cae dentro hace falta la
        //      posición del plano sobre el CAD del proyecto (la misma que se usa después para modelar encima de él).
        if (zone is { } z)
        {
            double kz = DrawingUnits.ToMillimeters(drawing.HeaderUnit ?? DrawingUnit.Milimetros);
            var (zt, _, _) = CadPlacement.Find(doc, path, drawing, kz, chosenCad);
            if (zt is null)
            {
                Messages.Error("No se ha podido situar el plano sobre el CAD del proyecto, así que no se sabe qué parte cae dentro de la zona.",
                    "Elija en la lista el CAD vinculado o importado de este mismo archivo (no otra versión del plano) y repita; " +
                    "o desmarque «Modelar solo una zona» para modelar el plano entero.");
                return Result.Cancelled;
            }
            double ftPerUnit = UnitUtils.ConvertToInternalUnits(kz, UnitTypeId.Millimeters);
            var crop = DrawingZone.Crop(drawing, (x, y) =>
            {
                var p = zt.OfPoint(new XYZ(x * ftPerUnit, y * ftPerUnit, 0));
                return (p.X, p.Y);
            }, z.Min.X, z.Min.Y, z.Max.X, z.Max.Y);
            if (crop.Empty)
            {
                Messages.Error("Dentro de la zona dibujada no hay nada del plano que modelar.",
                    "Dibuje el rectángulo encima de la parte del CAD que quiere modelar, en la planta donde se ve, y repita.");
                return Result.Cancelled;
            }
            extraDecisions.Add(crop.Summary);
        }

        // ---- DWF del mismo plano (OPCIONAL, solo donde se usan los rótulos de medida): sus textos se suman a los del
        //      DWG sin duplicar, situados con la matriz que trae el propio DWF. Cancelar = seguir solo con el DWG.
        string? dwfPath = null;
        if (NeedsCurveTypes)
        {
            string guess = Path.ChangeExtension(path, ".dwf");
            using var dlgDwf = new OpenFileDialog
            {
                Title = "CAD-REV · (opcional) DWF del mismo plano para leer sus textos de medida — pulse Cancelar si no lo tiene",
                Filter = "DWF (*.dwf)|*.dwf",
                CheckFileExists = true,
                InitialDirectory = Path.GetDirectoryName(path) ?? "",
                FileName = File.Exists(guess) ? Path.GetFileName(guess) : ""
            };
            if (dlgDwf.ShowDialog(owner) == DialogResult.OK) dwfPath = dlgDwf.FileName;
        }
        extraDecisions.AddRange(MergeDwf(drawing, dwfPath));
        (string Name, ElementId Id, double ElevationFt) level;
        string levelChoice;
        if (catalog.Levels.Count == 1)
        {
            level = catalog.Levels[0];
            levelChoice = $"Planta: el proyecto tiene un único nivel ('{level.Name}'); no se pregunta.";
        }
        else
        {
            using var picker = new LevelPickerForm(catalog.Levels, Path.GetFileName(path));
            if (picker.ShowDialog(owner) != DialogResult.OK || picker.Selected is null) return Result.Cancelled;
            level = picker.Selected.Value;
            levelChoice = $"Planta: lista = niveles de Revit ({catalog.Levels.Count}); elegida por el usuario: '{level.Name}'.";
        }

        // ---- Varias plantas dibujadas en el mismo CAD (apiladas, en fila…) y dibujos aparte (esquemas, leyendas,
        //      cuadros): se elige la planta del nivel y lo demás no se modela. Ver DrawingFloors.
        Transform? floorShift = null;
        string? floorShiftNote = null;
        {
            double fk = DrawingUnits.ToMillimeters(drawing.HeaderUnit ?? DrawingUnit.Milimetros);
            var groups = DrawingFloors.Detect(drawing, fk);
            var floors = groups.Where(g => g.IsFloor).ToList();
            int otherDrawings = groups.Count(g => !g.IsFloor && g.Segments > 0);
            const string apart = "Dibujo aparte del plano (esquema, leyenda, cuadro…): no se modela";
            if (floors.Count >= 2)
            {
                _floorMemory.TryGetValue(path, out var mem);
                var proposed = DrawingFloors.ForLevel(floors, level.Name);
                var refBefore = mem.Reference is string rn ? floors.FirstOrDefault(f => f.Name == rn) : null;
                using var pf = new FloorPickerForm(Path.GetFileName(path), level.Name, floors, otherDrawings, proposed, mem.Aligned, refBefore);
                if (pf.ShowDialog(owner) != DialogResult.OK) return Result.Cancelled;
                _floorMemory[path] = (pf.Aligned, pf.Reference?.Name);
                extraDecisions.Add(DrawingFloors.Describe(groups, fk));
                if (pf.Selected is { } chosenFloor)
                {
                    DrawingFloors.Keep(drawing, new[] { chosenFloor }, "En otra planta del plano o en un dibujo aparte (esquema, leyenda…): no se modela");
                    extraDecisions.Add($"Planta del plano: '{chosenFloor.Name}' en el nivel '{level.Name}' " +
                                       (ReferenceEquals(proposed, chosenFloor) ? "(propuesta por su nombre)." : "(elegida por el usuario)."));
                    if (pf.Aligned && pf.Reference is { } reference && !ReferenceEquals(reference, chosenFloor))
                    {
                        var off = DrawingFloors.Offset(drawing, chosenFloor, reference, fk);
                        if (off is null)
                        {
                            Messages.Error($"No se puede llevar la planta '{chosenFloor.Name}' encima de '{reference.Name}'.",
                                "Las dos plantas no tienen ejes de rejilla con las mismas etiquetas ni un marco del mismo tamaño con los que alinearlas. " +
                                "Elija «Donde está dibujada en el CAD» y mueva el vínculo de este nivel para que esa planta caiga encima del edificio.");
                            return Result.Cancelled;
                        }
                        double ftPerUnit = UnitUtils.ConvertToInternalUnits(fk, UnitTypeId.Millimeters);
                        floorShift = Transform.CreateTranslation(new XYZ(off.Value.Dx * ftPerUnit, off.Value.Dy * ftPerUnit, 0));
                        floorShiftNote = $"Colocación: '{chosenFloor.Name}' se lleva encima de '{reference.Name}' (la que está sobre el edificio), " +
                                         $"alineada {off.Value.How}: desplazamiento {off.Value.Dx * fk / 1000:0.###} m, {off.Value.Dy * fk / 1000:0.###} m.";
                    }
                    else extraDecisions.Add("Colocación: donde está dibujada en el CAD (el vínculo ya está movido para esta planta).");
                }
                else
                {
                    DrawingFloors.Keep(drawing, floors, apart);
                    extraDecisions.Add("Planta del plano: todas (el usuario ha dicho que son partes de la misma planta).");
                }
            }
            else if (floors.Count == 1 && groups.Count > 1 &&
                     Math.Min(floors[0].Width, floors[0].Height) * fk >= DrawingFloors.MinPlanSideToDropApartMm)
            {
                DrawingFloors.Keep(drawing, floors, apart);
                extraDecisions.Add(DrawingFloors.Describe(groups, fk));
            }
        }

        // ---- Sin forjado encima del nivel no se puede seguir el techo: se preguntan el nivel y la altura (la cota a la que
        //      está el CAD en Revit, o una altura sobre el nivel). Lo elegido se recuerda en la sesión.
        double? chosenHeightMm = null;
        string? heightNote = null;
        if (NeedsCurveTypes && Scope is not null && Config.PlacementConfig.FollowsCeiling &&
            doc.GetElement(level.Id) is Level levelElement && CeilingFinder.Create(doc, levelElement).FloorCount == 0)
        {
            var cadInstance = (chosenCad != null ? doc.GetElement(chosenCad) : null) as ImportInstance
                ?? new FilteredElementCollector(doc).OfClass(typeof(ImportInstance)).Cast<ImportInstance>()
                    .FirstOrDefault(ii => string.Equals(doc.GetElement(ii.GetTypeId())?.Name, Path.GetFileName(path), StringComparison.OrdinalIgnoreCase));
            double? cadZ = null;
            try { cadZ = cadInstance?.GetTotalTransform().Origin.Z; } catch { cadZ = null; }
            var levels = catalog.Levels;
            double? CadAbove(int i) => cadZ is double z && i >= 0 && i < levels.Count
                ? Math.Round(UnitUtils.ConvertFromInternalUnits(z - levels[i].ElevationFt, UnitTypeId.Millimeters)) : null;
            int current = Math.Max(0, levels.ToList().FindIndex(l => l.Id == level.Id));
            using var hp = new HeightPickerForm(level.Name, levels, current, CadAbove, _heightMemory.AtCad, _heightMemory.HeightMm);
            if (hp.ShowDialog(owner) != DialogResult.OK) return Result.Cancelled;
            if (hp.ChosenLevel.Id != level.Id)
            {
                level = hp.ChosenLevel;
                levelChoice = $"Planta: elegida por el usuario en «No hay forjado encima»: '{level.Name}'.";
            }
            chosenHeightMm = hp.HeightMm;
            _heightMemory = (hp.AtCad, hp.AtCad ? _heightMemory.HeightMm : hp.HeightMm);
            heightNote = $"Sin forjado encima del nivel '{level.Name}': las redes sin cota en el plano van con el eje a {chosenHeightMm:0} mm sobre el nivel " +
                         (hp.AtCad ? "(a la cota a la que está el CAD en Revit, elegido por el usuario)." : "(altura elegida por el usuario).");
            extraDecisions.Add(heightNote);
        }

        // ---- Llaves de corte dibujadas sobre la tubería (dos triángulos rellenos): bloques «VÁLVULA DE CORTE» antes de
        //      preparar el proyecto, para que se busque una familia de válvula en la biblioteca (ver WaterInlets).
        if (Scope is ModelScope.Tuberias)
            WaterInlets.AddValveBlocks(drawing, DrawingUnits.ToMillimeters(drawing.HeaderUnit ?? DrawingUnit.Milimetros),
                l => PipeNetworks.LayerKind(l) == MepKind.Tuberia);

        // ---- Luminarias dibujadas con líneas (sin bloque), como las exportan DIALux, Litestar y similares: se reconocen
        //      y se añaden como bloques equivalentes. Si el archivo trae varias plantas en bloques, solo la del nivel.
        if (Scope is ModelScope.Luminarias)
        {
            double fk = DrawingUnits.ToMillimeters(drawing.HeaderUnit ?? DrawingUnit.Milimetros);
            var fixtures = LooseFixtures.Find(drawing, fk);
            // Bloques con luminarias dentro: plantas enteras (va solo la del nivel) o habitaciones / zonas tipo de esta
            // misma planta (van todas, en cada inserción).
            var groups = LooseFixtures.ClassifyGroups(drawing, fixtures, fk);
            var zones = groups.Where(g => !g.IsFloor).ToList();
            if (zones.Count > 0)
                extraDecisions.Add("Bloques con luminarias dentro que son habitaciones o zonas de esta planta (se colocan todas, en cada inserción): " +
                                   string.Join("; ", zones.Select(g => $"'{g.Name}' ×{g.Inserts}, {g.Fixtures} luminarias ({g.Reason})")) + ".");
            if (LooseFixtures.NeedsFloorChoice(groups))
            {
                var floors = groups.Where(g => g.IsFloor).ToList();
                string? chosen = LooseFixtures.FloorForLevel(groups, level.Name);
                string how = $"es la que se llama como el nivel '{level.Name}'";
                if (chosen is null)
                {
                    using var pick = new ChoiceForm("CAD-REV · ¿Qué planta del plano va en este nivel?",
                        $"El plano '{Path.GetFileName(path)}' tiene {floors.Count} bloques que parecen plantas enteras, cada uno con sus luminarias. " +
                        $"Elija la que corresponde al nivel '{level.Name}' de Revit o, si son zonas de esta misma planta, «Todas».",
                        floors.Select(g => $"{g.Name}  ({g.Fixtures} luminarias; {g.Reason})")
                            .Append("Todas: son zonas de esta misma planta").ToList());
                    if (pick.ShowDialog(owner) != DialogResult.OK || pick.SelectedIndex < 0) return Result.Cancelled;
                    chosen = pick.SelectedIndex < floors.Count ? floors[pick.SelectedIndex].Name : null;
                    how = "elegida por el usuario";
                }
                fixtures = LooseFixtures.Keep(fixtures, groups, chosen);
                extraDecisions.Add($"Plantas en bloques: el plano trae {floors.Count} ({string.Join(", ", floors.Select(g => $"'{g.Name}' ({g.Reason})"))}); " +
                                   (chosen is null ? "se colocan todas (el usuario ha dicho que son zonas de esta planta)."
                                                   : $"se colocan solo las luminarias de '{chosen}' ({how})."));
            }
            if (fixtures.Count > 0)
            {
                LooseFixtures.AddAsBlocks(drawing, fixtures, fk);
                extraDecisions.Add(LooseFixtures.Summary(fixtures));
            }
        }

        // Todo (preparar familias y uniones + modelar) en un grupo: un solo Ctrl+Z lo deshace.
        using var group = new TransactionGroup(doc, "CAD-REV: " + Title.ToLowerInvariant());
        group.Start();
        UnderSlabPlacer? placer = null;
        BuildReport report;
        AutoPlanResult auto;
        BuildPlan plan;
        var preparation = new List<string>();
        if (Scope is ModelScope sc0)
            preparation.Add($"Botón «{ModelScopes.Label(sc0)}»: solo se modela lo suyo; el resto del plano lo modelan los otros botones (el informe dice cuál).");
        using (var progress = new ProgressWindow(Title))
        {
            progress.Show(owner);
            Cursor.Current = Cursors.WaitCursor;
            try
            {
                // ---- Preparar el proyecto: piezas de unión de los tipos y familias de los bloques (de la biblioteca).
                progress.Report("Buscando en la biblioteca las piezas de unión y las familias de los bloques…");
                var stepClock = System.Diagnostics.Stopwatch.StartNew();
                var library = PrepareProject(commandData.Application.Application.VersionNumber, doc, drawing, catalog, preparation);
                catalog = RevitCatalog.Load(doc);
                double prepareS = stepClock.Elapsed.TotalSeconds; stepClock.Restart();
                foreach (var (block, family) in _fallback) catalog.FamilyFallback[block] = family;

                // ---- Plan con la configuración existente (lo que el asistente proponía), sin ventanas
                auto = AutoPlanner.Create(drawing, catalog, level, Scope);
                if (auto.Error != null || auto.Plan is null)
                {
                    group.RollBack();
                    progress.Close();
                    Messages.Error(auto.Error ?? "No hay nada que modelar.",
                        Scope is ModelScope sc1
                            ? $"Compruebe que eligió el plano de {ModelScopes.Label(sc1).ToLowerInvariant()} y que sus capas o bloques tienen nombres reconocibles. " +
                              "Lo que hay en el plano y qué botón lo modela está en el detalle."
                            : "Compruebe que las capas del plano tienen nombres de instalaciones (por ejemplo 'FONTANERIA', 'CLIMA', 'SANEAMIENTO') " +
                              "y que el proyecto tiene tipos de tubería y conducto.",
                        string.Join("\n", auto.SkippedLayers.Select(k => $"Capa '{k.Key}': {k.Value}")
                            .Concat(auto.SkippedBlocks.Take(40).Select(k => $"Bloque '{BlockNames.Clean(k.Key.Block)}': {k.Value}"))));
                    return Result.Cancelled;
                }
                plan = auto.Plan;
                if (chosenHeightMm is double chosenH)
                {
                    ApplyHeight(plan, chosenH);
                    plan.HeightChosen = true;
                }
                SeparateHotWater(plan);
                if (Scope is ModelScope.Tuberias or ModelScope.Conductos && plan.Network.Segments.Count > 0)
                {
                    var typeIds = plan.Network.Segments.Select(s => plan.SegmentPipeTypes.GetValueOrDefault(s.Index)
                        ?? plan.SegmentDuctTypes.GetValueOrDefault(s.Index) ?? plan.Layers[s.Layer].TypeId)
                        .OfType<ElementId>();
                    using var fittings = new Transaction(doc, "CAD-REV: preparar las uniones de los tipos seleccionados");
                    var handling = fittings.GetFailureHandlingOptions();
                    handling.SetFailuresPreprocessor(new WarningDismisser(new BuildReport()));
                    fittings.SetFailureHandlingOptions(handling);
                    fittings.Start();
                    preparation.AddRange(FittingSetup.Complete(doc, typeIds, library, Scope));
                    if (fittings.Commit() != TransactionStatus.Committed)
                        preparation.Add("Revit anuló la preparación de preferencias de enrutamiento de los tipos seleccionados.");
                }
                double planS = stepClock.Elapsed.TotalSeconds; stepClock.Restart();
                // Encima del CAD vinculado de este mismo archivo, si está en el proyecto y encaja con el dibujo.
                progress.Report("Situando el plano sobre el CAD del proyecto…");
                var (cadT, cadNote, cadPresent) = CadPlacement.Find(doc, path, drawing, auto.UnitToMm, chosenCad);
                plan.CadToProject = cadT;
                // Sin el plano en el proyecto: se vincula (en su sitio; o encima del CAD con el que coincide; o centro a
                // centro si está a más de 10 km del origen) y se vuelve a situar encima de él: lo modelado y el CAD coinciden.
                if (!cadPresent)
                {
                    progress.Report("Vinculando el plano…");
                    bool far = plan.TranslationMm.Length > 0 && cadT is null;
                    var (linkNote, linked) = CadPlacement.LinkInPlace(doc, path, auto.Unit, level.Id, centered: far, place: cadT);
                    preparation.Add(linkNote);
                    if (linked && cadT is null)
                    {
                        var (t2, note2, _) = CadPlacement.Find(doc, path, drawing, auto.UnitToMm, chosenCad);
                        cadNote = note2;
                        if (t2 != null) plan.CadToProject = t2;
                        else if (far)
                            preparation.Add("AVISO: el plano vinculado centro a centro no se ha podido situar; lo modelado está acercado al origen " +
                                            $"({plan.TranslationMm.X / 1000:0.###} m, {plan.TranslationMm.Y / 1000:0.###} m) y puede no coincidir con él.");
                    }
                }
                preparation.Add(cadNote);
                if (floorShift != null)
                {
                    if (plan.CadToProject != null)
                    {
                        plan.CadToProject = plan.CadToProject.Multiply(floorShift);
                        preparation.Add(floorShiftNote!);
                    }
                    else preparation.Add("AVISO: la planta no se ha podido llevar encima de la de referencia porque el plano no se ha podido situar " +
                                         "sobre el CAD del proyecto; se coloca donde está dibujada.");
                }
                preparation.Add($"Tiempos antes de modelar: leer el plano {readClock.Elapsed.TotalSeconds:0.0} s; preparar el proyecto (biblioteca de familias y piezas de unión) " +
                                $"{prepareS:0.0} s; calcular tramos y uniones {planS:0.0} s; situar sobre el CAD vinculado {stepClock.Elapsed.TotalSeconds:0.0} s.");

                // ---- Modelado con el motor de CadMepRevit2 (el que modela bien): eje a altura fija, tramos → uniones → bloques.
                // La regla «bajo_forjado» y el modelado por sistemas de la versión anterior NO se usan (ver Config/PlacementConfig).
                progress.Report($"Plano leído: {drawing.Entities.Count} entidades. Modelando {plan.Network.Segments.Count} tramos…");
                report = MepBuilder.Build(doc, plan);
            }
            catch (Exception ex)
            {
                if (group.HasStarted() && !group.HasEnded()) group.RollBack();
                progress.Close();
                Messages.Error("El modelado se detuvo y no se ha guardado ningún cambio.",
                    "Revise el mensaje técnico. Causas habituales: el tipo de tubería no tiene segmento o tamaños en sus preferencias de enrutamiento, o el nivel fue borrado.",
                    ex.ToString());
                return Result.Failed;
            }
            finally { Cursor.Current = Cursors.Default; }
        }
        if (report.Status != TransactionStatus.Committed)
        {
            group.RollBack();
            string cancelFile = ImportCadCommand.SaveReport(doc, plan, report,
                "REVIT CANCELÓ EL MODELADO (no se guardó ningún cambio). Estado: " + report.Status + "\n" + string.Join("\n", preparation));
            Messages.Error("Revit canceló el modelado y no se ha guardado ningún cambio.",
                "Puede deberse a errores graves de Revit (no avisos). Revise el detalle, corrija el CAD o los tipos y repita." +
                (cancelFile.Length > 0 ? "\nInforme guardado en: " + cancelFile : ""),
                string.Join("\n", report.Problems.Take(100)));
            return Result.Cancelled;
        }
        group.Assimilate();
        extraDecisions.AddRange(preparation);

        var existing = report.CreatedIds.Where(id => doc.GetElement(id) != null).ToList();
        try { uidoc.Selection.SetElementIds(existing); } catch { /* la selección es solo una ayuda */ }

        // ---- Inventario cruzado con lo modelado e informe.
        // El modelo ya está creado: un fallo aquí no lo deshace, pero se explica.
        InventoryResult inventory;
        string text, reportFile;
        try
        {
            extraDecisions.Add("Alto de los muros: la distancia del nivel ELEGIDO al nivel superior (el asistente anterior proponía la del nivel " +
                               "más bajo aunque se eligiera otro; con el nivel más bajo coinciden).");
            inventory = ModelInventory.Classify(ModelReport.InventoryInput(drawing, auto, plan, report));
            text = ModelReport.ForModel(doc, drawing, auto, plan, report, inventory, placer, levelChoice, extraDecisions);
            reportFile = ImportCadCommand.SaveReport(doc, plan, report, null, text);
        }
        catch (Exception ex)
        {
            string file = ImportCadCommand.SaveReport(doc, plan, report,
                "EL MODELO SE CREÓ, PERO FALLÓ EL INFORME:\n" + ex + "\n" + string.Join("\n", preparation));
            Messages.Error("El modelo se ha creado, pero no se pudo completar el informe.",
                "Los elementos están en el modelo (Ctrl+Z los deshace)." +
                (file.Length > 0 ? "\nDetalle técnico guardado en: " + file : ""), ex.ToString());
            return Result.Succeeded;
        }

        Messages.Info(Title + ": terminado",
            report.Summary() +
            $"\nInventario del plano: {inventory.Total} entidades = {inventory.Modeled} modeladas + {inventory.NotModeled} no modeladas " +
            (inventory.Balanced ? "(cuadra)." : "(NO cuadra: revise el informe).") +
            (report.SlabWarnings.Count > 0 ? $"\n⚠ {report.SlabWarnings.Count} redes sin forjado encima (quedan a la altura anterior)." : "") +
            (report.HoleWarnings.Count > 0 ? $"\n⚠ {report.HoleWarnings.Count} tramos con huecos del forjado encima." : "") +
            (report.CeilingElbowFailures > 0 ? $"\n⚠ {report.CeilingElbowFailures} subidas o bajadas bajo el techo sin codos (vea el informe)." : "") +
            (NeedsCurveTypes
                ? (Scope == ModelScope.Tuberias
                    ? "\n\nRevise PENDIENTES, UNIONES y las cotas SUPUESTAS en el informe. Los encuentros de cuatro tubos quedan para el técnico. Ctrl+Z deshace todo."
                    : "\n\nLas cotas y los rótulos de tamaño asociados se aplican al modelar. Ctrl+Z deshace todo el modelado.")
                : "\n\nDónde están: quedan SELECCIONADOS. Las luminarias y detectores de techo están a la cota del falso techo o del forjado " +
                  "de encima, por encima del plano de corte de la planta: véalos en una vista 3D o en el plano de techo. El resto de alturas " +
                  "son valores habituales SUPUESTOS (vea el informe). Ctrl+Z deshace todo.") +
            (reportFile.Length > 0 ? "\nInforme completo: " + reportFile : ""),
            text.Length > 12000 ? text[..12000] + "\n… (continúa en el archivo de informe)" : text);
        return Result.Succeeded;
    }

    /// <summary>
    /// Suma al plano los textos del DWF que el DWG no tiene. Devuelve lo que hay que contar en el informe.
    /// </summary>
    private static List<string> MergeDwf(CadDrawing drawing, string? dwfPath)
    {
        var notes = new List<string>();
        if (string.IsNullOrEmpty(dwfPath)) { notes.Add("DWF: no se ha dado; se usan los textos del DWG."); return notes; }
        if (!File.Exists(dwfPath)) { notes.Add($"DWF: no se encuentra '{dwfPath}'; se usan solo los textos del DWG."); return notes; }
        var dwf = DwfReader.Read(dwfPath);
        double k = DrawingUnits.ToMillimeters(drawing.HeaderUnit ?? DrawingUnit.Milimetros);
        var (added, _, _, check) = DwfReader.Merge(drawing, dwf, k);
        notes.Add($"DWF '{Path.GetFileName(dwfPath)}': {dwf.Texts.Count} textos leídos; {check}; {added} no estaban en el DWG y se han añadido " +
                  "(los demás ya estaban: no se duplican).");
        notes.AddRange(dwf.Notes);
        return notes;
    }

    /// <summary>Bloques que usan una familia de sustitución (rejilla o difusor genérico), por nombre limpio.</summary>
    private Dictionary<string, string> _fallback = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Antes de modelar: a los tipos de tubería y conducto que se van a usar se les asignan codos, tes, cruces y
    /// transiciones si no tienen (las plantillas «Construcción» o «Arquitectura» no traen ninguna) y se cargan las
    /// familias de los bloques del plano. Todo de la biblioteca de familias (FamilyLibrary). Lo hecho va al informe.
    /// </summary>
    private FamilyLibrary? PrepareProject(string revitYear, Document doc, CadDrawing drawing, RevitCatalog catalog, List<string> log)
    {
        FamilyLibrary? library = null;
        try
        {
            library = FamilyLibrary.Open(revitYear, Array.Empty<string>());
            log.Add($"Biblioteca de familias: {library.FileCount} archivos .rfa en {string.Join("; ", library.Roots)} " +
                    "(lista en %APPDATA%\\CadMepRevit\\bibliotecas.txt).");
            log.AddRange(library.Notes);
        }
        catch (Exception ex) { log.Add("Biblioteca de familias no disponible: " + ex.Message); }

        using var t = new Transaction(doc, "CAD-REV: preparar uniones y familias");
        var options = t.GetFailureHandlingOptions();
        options.SetFailuresPreprocessor(new WarningDismisser(new BuildReport()));
        t.SetFailureHandlingOptions(options);
        t.Start();
        try
        {
            var kinds = drawing.SegmentLayers.Select(MepKinds.Suggest).ToHashSet();
            var ids = new List<ElementId>();
            if (Scope is null && kinds.Contains(MepKind.Tuberia)) ids.AddRange(TypesToComplete(catalog, catalog.Types[MepKind.Tuberia]));
            if (Scope is null && kinds.Contains(MepKind.Conducto))
                foreach (var shape in catalog.DuctShapesAvailable())
                    ids.AddRange(TypesToComplete(catalog, catalog.DuctTypesOf(shape)));
            if (kinds.Contains(MepKind.Bandeja)) ids.AddRange(TypesToComplete(catalog, catalog.Types[MepKind.Bandeja]));
            if (kinds.Contains(MepKind.TuboElectrico) && ModelScopes.AllowsAnyFitting(Scope, MepKind.TuboElectrico))
                ids.AddRange(TypesToComplete(catalog, catalog.Types[MepKind.TuboElectrico]));
            log.AddRange(FittingSetup.Complete(doc, ids, library, Scope));
            if (library != null && drawing.Blocks.Count > 0)
                _fallback = BlockFamilies.Prepare(doc, drawing, catalog, library, log, Scope);
            t.Commit();
        }
        catch
        {
            if (t.GetStatus() == TransactionStatus.Started) t.RollBack();
            throw;
        }
        return library;
    }

    /// <summary>
    /// Salas técnicas (RevitAutomation): modela SIN VENTANAS la red de <paramref name="scope"/> (tuberías o bandejas) del
    /// plano ya leído, con su eje a <paramref name="heightMm"/> sobre el nivel (la altura propia de la sala: aquí NO se
    /// aplica la regla «sigue el techo»), con uniones y conexiones, igual que el botón correspondiente. Los bloques de
    /// equipos (bombas, depósitos, cuadros…) NO se colocan: los modela la sala con su volumen. Hay que llamarlo dentro de
    /// un TransactionGroup abierto (lo confirma o deshace quien llama). Devuelve el informe de construcción (null si no
    /// había nada que modelar) y las notas para el informe de la sala.
    /// </summary>
    public static (BuildReport? Report, List<string> Notes) BuildWithoutUi(string revitYear, Document doc, string path,
        CadDrawing drawing, Level level, ModelScope scope, double heightMm, Transform? fallbackPlacement)
    {
        var notes = new List<string>();
        var runner = new ScopedRun(scope);
        var catalog = RevitCatalog.Load(doc);
        UserRules.Current = UserRules.Load();
        var library = runner.PrepareProject(revitYear, doc, drawing, catalog, notes);
        catalog = RevitCatalog.Load(doc);
        foreach (var (block, family) in runner._fallback) catalog.FamilyFallback[block] = family;
        var auto = AutoPlanner.Create(drawing, catalog, (level.Name, level.Id, level.ProjectElevation), scope);
        if (auto.Error != null || auto.Plan is null)
        {
            notes.Add($"{ModelScopes.Label(scope)}: nada que modelar ({auto.Error ?? "sin capas reconocidas"}).");
            notes.AddRange(auto.SkippedLayers.Take(20).Select(k => $"  Capa '{k.Key}': {k.Value}"));
            return (null, notes);
        }
        var plan = auto.Plan;
        int equipment = plan.Blocks.RemoveAll(b => b.Block.Role == BlockRole.Equipo);
        plan.BlockPlans.RemoveAll(b => BlockNames.Role(b.BlockName, b.Layer) == BlockRole.Equipo);
        if (equipment > 0) notes.Add($"{equipment} bloques de equipo no se colocan como familia: la sala los modela con su volumen.");
        // Altura propia de la sala: eje a heightMm. Las redes de tubería con altura SUPUESTA (sin cota en el plano) se
        // suben o bajan enteras a esa altura; las que tienen cota o pendiente en el plano la conservan.
        ApplyHeight(plan, heightMm);
        SeparateHotWater(plan);
        plan.FollowCeiling = false;
        // Uniones de los tipos que va a usar el plan (como hace el botón).
        var typeIds = plan.Network.Segments.Select(s => plan.SegmentPipeTypes.GetValueOrDefault(s.Index)
            ?? plan.SegmentDuctTypes.GetValueOrDefault(s.Index) ?? plan.Layers[s.Layer].TypeId).OfType<ElementId>().ToList();
        if (typeIds.Count > 0)
        {
            using var fittings = new Transaction(doc, "CAD-REV: preparar las uniones de los tipos seleccionados");
            var handling = fittings.GetFailureHandlingOptions();
            handling.SetFailuresPreprocessor(new WarningDismisser(new BuildReport()));
            fittings.SetFailureHandlingOptions(handling);
            fittings.Start();
            notes.AddRange(FittingSetup.Complete(doc, typeIds, library, scope));
            fittings.Commit();
        }
        var (cadT, cadNote, _) = CadPlacement.Find(doc, path, drawing, auto.UnitToMm);
        if (cadT is null && fallbackPlacement is not null)
        {
            cadT = fallbackPlacement;
            cadNote += " Salas técnicas: se usa la posición del CAD vinculado en la vista, igual que los equipos.";
        }
        plan.CadToProject = cadT;
        notes.Add(cadNote);
        var report = MepBuilder.Build(doc, plan);
        notes.Add($"{ModelScopes.Label(scope)}: {report.Summary()}");
        notes.AddRange(report.Problems.Take(30).Select(p => "  " + p));
        return (report, notes);
    }

    /// <summary>
    /// ISO-REV (Tuberías y Conductos): modela la red de un isométrico ya leído (<see cref="IsometricReader"/>) en
    /// <paramref name="level"/>, colocada con <paramref name="placement"/> (de mm locales del isométrico a pies del proyecto,
    /// solo planta: giro y posición; la cota la pone el nivel). <paramref name="pipes"/> son los tramos ya movidos (partes
    /// recolocadas con clic y trozos de bajante incluidos). Usa el mismo motor que el botón de la instalación: tipos,
    /// sistemas, uniones y comprobaciones. Hay que llamarlo dentro de un TransactionGroup abierto.
    /// </summary>
    public static (BuildReport? Report, List<string> Notes) BuildFromIsometric(string revitYear, Document doc, IsoView view,
        IReadOnlyList<IsoPipe> pipes, Level level, Transform placement, string sourcePath)
    {
        var notes = new List<string>();
        var scope = view.Kind switch
        {
            MepKind.Conducto => ModelScope.Conductos,
            MepKind.Bandeja or MepKind.TuboElectrico => ModelScope.Bandejas,
            _ => ModelScope.Tuberias
        };
        // Un dibujo «de mentira» con los tramos 3D en mm, todos en la capa de la red (las uniones solo se hacen en una capa).
        var drawing = new CadDrawing { Path = sourcePath, HeaderUnit = DrawingUnit.Milimetros, HeaderUnitText = "mm (isométrico)" };
        int index = 0;
        // Cada tramo lleva su Ø del isométrico: así dos tramos en línea con distinto Ø no se funden en uno (perdiendo la
        // reducción y quedándose con un solo diámetro) y su nudo se clasifica como transición.
        // Varias instalaciones (agua fría y caliente): cada tramo en su capa, que da su sistema; no se unen entre sí.
        foreach (var p in pipes)
        {
            string layer = view.SeveralServices ? p.Layer : view.Layer;
            drawing.Segments.Add(new CadSegment { Layer = layer, Start = p.Start, End = p.End, Source = "ISOMETRICO", EntityIndex = index++, WidthMm = p.DiameterMm });
            if (!drawing.AllLayers.Contains(layer)) drawing.AllLayers.Add(layer);
        }
        if (!drawing.AllLayers.Contains(view.Layer)) drawing.AllLayers.Add(view.Layer);

        var runner = new ScopedRun(scope);
        var catalog = RevitCatalog.Load(doc);
        UserRules.Current = UserRules.Load();
        var library = runner.PrepareProject(revitYear, doc, drawing, catalog, notes);
        catalog = RevitCatalog.Load(doc);
        var auto = AutoPlanner.Create(drawing, catalog, (level.Name, level.Id, level.ProjectElevation), scope, fromIsometric: true);
        if (auto.Error != null || auto.Plan is null)
        {
            notes.Add($"Nada que modelar: {auto.Error ?? "la capa del isométrico no se reconoce como instalación"}.");
            notes.AddRange(auto.SkippedLayers.Take(10).Select(k => $"  Capa '{k.Key}': {k.Value}"));
            return (null, notes);
        }
        var plan = auto.Plan;
        // Las cotas ya son las del isométrico (los textos mandan): sin pendientes calculadas, sin altura supuesta ni techo.
        plan.Slopes = null;
        plan.Risers = null;
        plan.RisersBySegment.Clear();
        plan.HeightAboveLevelMm = 0;
        plan.HeightChosen = true;
        plan.FollowCeiling = false;
        plan.CadToProject = placement;

        // Diámetro de cada tramo de la red: el del tramo del isométrico sobre el que cae.
        foreach (var seg in plan.Network.Segments)
        {
            var mid = new P3((seg.Start.X + seg.End.X) / 2 - plan.TranslationMm.X, (seg.Start.Y + seg.End.Y) / 2 - plan.TranslationMm.Y,
                (seg.Start.Z + seg.End.Z) / 2 - plan.TranslationMm.Z);
            var source = pipes.Where(p => p.DiameterMm is not null).OrderBy(p => DistanceToSegment(mid, p.Start, p.End)).FirstOrDefault();
            if (source is null || DistanceToSegment(mid, source.Start, source.End) >= 50) continue;
            plan.SegmentSizes[seg.Index] = (source.DiameterMm!.Value, source.HeightMm, "isométrico: " + source.SizeSource);
            // Conductos: redondo si el rótulo es «Ø», rectangular si es «ancho x alto».
            if (view.Kind == MepKind.Conducto)
            {
                var shape = source.HeightMm is null ? ConnectorProfileType.Round : ConnectorProfileType.Rectangular;
                var ductTypes = catalog.DuctTypesOf(shape);
                if (ductTypes.Count > 0)
                    plan.SegmentDuctTypes[seg.Index] = (ductTypes.FirstOrDefault(t => catalog.FittingWarning(t.Name, t.Id) is null) ?? ductTypes[0]).Id;
                else
                    notes.Add($"El proyecto no tiene tipos de conducto {(shape == ConnectorProfileType.Round ? "redondo" : "rectangular")}: " +
                              "ese tramo usa el tipo de la capa. Cárguelo (Gestionar › Transferir normas de proyecto) y repita.");
            }
        }
        // Material de los rótulos («PVC»): el tipo de tubería cuyo nombre lo lleva, si lo hay.
        if (view.Kind == MepKind.Tuberia && view.Material.Length > 0 && plan.Layers.TryGetValue(view.Layer, out var layerPlan) &&
            catalog.Types.TryGetValue(layerPlan.Kind, out var types) &&
            // Solo si ese tipo tiene sus uniones: un tipo «PVC» sin codos ni tes dejaría la red sin unir.
            types.FirstOrDefault(t => t.Name.IndexOf(view.Material, StringComparison.OrdinalIgnoreCase) >= 0 &&
                                      catalog.FittingWarning(t.Name, t.Id) is null) is { } byMaterial)
        {
            plan.Layers[view.Layer] = new LayerPlan
            {
                Layer = layerPlan.Layer, Kind = layerPlan.Kind, SystemTypeId = layerPlan.SystemTypeId, TypeId = byMaterial.Id,
                SizeMm = layerPlan.SizeMm, HeightMm = layerPlan.HeightMm, DoubleLine = false
            };
            foreach (var seg in plan.Network.Segments) plan.SegmentPipeTypes[seg.Index] = byMaterial.Id;
            notes.Add($"Material de los rótulos «{view.Material}»: tipo de tubería «{byMaterial.Name}».");
        }
        else if (view.Kind == MepKind.Tuberia && view.Material.Length > 0)
            notes.Add($"Material de los rótulos «{view.Material}»: no hay ningún tipo de tubería con ese nombre que tenga sus uniones; se usa el tipo con uniones que elige el plan.");

        var typeIds = plan.Network.Segments.Select(s => plan.SegmentPipeTypes.GetValueOrDefault(s.Index)
            ?? plan.SegmentDuctTypes.GetValueOrDefault(s.Index) ?? plan.Layers[s.Layer].TypeId).OfType<ElementId>().Distinct().ToList();
        if (typeIds.Count > 0)
        {
            using var fittings = new Transaction(doc, "CAD-REV: preparar las uniones de los tipos seleccionados");
            var handling = fittings.GetFailureHandlingOptions();
            handling.SetFailuresPreprocessor(new WarningDismisser(new BuildReport()));
            fittings.SetFailureHandlingOptions(handling);
            fittings.Start();
            notes.AddRange(FittingSetup.Complete(doc, typeIds, library, scope));
            fittings.Commit();
        }
        var report = MepBuilder.Build(doc, plan);
        notes.Add(report.Summary().TrimEnd());
        notes.AddRange(plan.Warnings.Take(10).Select(w => "Aviso: " + w));
        notes.AddRange(report.Problems.Take(30).Select(p => "Problema: " + p));
        return (report, notes);
    }

    private static double DistanceToSegment(P3 p, P3 a, P3 b)
    {
        var ab = b - a;
        double l2 = ab.Dot(ab);
        double t = l2 < 1e-9 ? 0 : Math.Max(0, Math.Min(1, (p - a).Dot(ab) / l2));
        return p.DistanceTo(a + ab * t);
    }

    /// <summary>Instancia de un botón concreto para <see cref="BuildWithoutUi"/>.</summary>
    private sealed class ScopedRun : ModelFromCadCommand
    {
        private readonly ModelScope _scope;
        public ScopedRun(ModelScope scope) { _scope = scope; }
        protected override ModelScope? Scope => _scope;
    }

    /// <summary>Si ningún tipo de la lista tiene todas sus uniones, el primero (el que elegirá el plan) se completa.</summary>
    private static IEnumerable<ElementId> TypesToComplete(RevitCatalog catalog, List<NamedId> types)
    {
        if (types.Count == 0 || types.Any(x => catalog.FittingWarning(x.Name, x.Id) is null)) yield break;
        yield return types[0].Id;
    }

    /// <summary>
    /// Pone el eje de las redes sin cota en el plano a <paramref name="heightMm"/> sobre el nivel: tramos y bloques usan esa
    /// altura y las redes de tubería con altura SUPUESTA se suben o bajan enteras (sus pendientes no cambian). Lo que el
    /// plano fija (cotas, pendientes con referencia) se conserva.
    /// </summary>
    /// <summary>Agua caliente (y retorno) 100 mm por encima de la fría, para que no se solapen (ver WaterInlets).</summary>
    private static void SeparateHotWater(BuildPlan plan)
    {
        if (plan.Slopes is not { } slopes) return;
        if (WaterInlets.LiftHotNetworks(slopes, plan.SegmentServices, plan.RisersBySegment.Keys) > 0)
            plan.HotLiftMm = WaterInlets.HotAboveColdMm;
    }

    private static void ApplyHeight(BuildPlan plan, double heightMm)
    {
        plan.HeightAboveLevelMm = heightMm;
        if (plan.Slopes is not { } slopes) return;
        var shifts = new Dictionary<int, double>();
        foreach (var net in slopes.Networks.Where(n => n.AssumedSuspended))
        {
            double shift = heightMm - net.HighestMm;
            shifts[net.Id] = shift;
            foreach (int i in net.Segments.Where(slopes.Pipes.ContainsKey))
            {
                var sp = slopes.Pipes[i];
                slopes.Pipes[i] = sp with
                {
                    Start = new P3(sp.Start.X, sp.Start.Y, sp.Start.Z + shift),
                    End = new P3(sp.End.X, sp.End.Y, sp.End.Z + shift)
                };
            }
        }
        // Bajantes y montantes: su arranque sigue a la red a la que se unen (o a la altura nueva si van sueltas a la
        // altura supuesta); su otro extremo, en la planta de arriba o de abajo, no cambia.
        foreach (int i in plan.RisersBySegment.Keys.Where(slopes.Pipes.ContainsKey))
        {
            var sp = slopes.Pipes[i];
            double? shift = shifts.TryGetValue(sp.Network, out var s) ? s
                : sp.Network == 0 && Math.Abs(sp.Start.Z - PlanDefaults.HeightAboveLevelMm) < 1 ? heightMm - PlanDefaults.HeightAboveLevelMm : null;
            if (shift is double d) slopes.Pipes[i] = sp with { Start = new P3(sp.Start.X, sp.Start.Y, sp.Start.Z + d) };
        }
    }

}

// ---- Un botón por instalación. Revit crea cada comando por su clase: cada una solo cambia lo que modela.

/// <summary>Botón «Tuberías»: cotas, pendientes, codos, tes, reducciones y accesorios.</summary>
[Transaction(TransactionMode.Manual)]
[Regeneration(RegenerationOption.Manual)]
public sealed class ModelPipesCommand : ModelFromCadCommand { protected override ModelScope? Scope => ModelScope.Tuberias; }

/// <summary>Botón «Conductos»: conductos, uniones, terminales y equipos de aire.</summary>
[Transaction(TransactionMode.Manual)]
[Regeneration(RegenerationOption.Manual)]
public sealed class ModelDuctsCommand : ModelFromCadCommand { protected override ModelScope? Scope => ModelScope.Conductos; }

/// <summary>Botón «Bandejas»: bandejas de cables y tubos eléctricos, los dos con codos, tes, cruces y reducciones.</summary>
[Transaction(TransactionMode.Manual)]
[Regeneration(RegenerationOption.Manual)]
public sealed class ModelTraysCommand : ModelFromCadCommand { protected override ModelScope? Scope => ModelScope.Bandejas; }

/// <summary>Botón «Luminarias»: luminarias, interruptores y detectores de presencia.</summary>
[Transaction(TransactionMode.Manual)]
[Regeneration(RegenerationOption.Manual)]
public sealed class ModelLightingCommand : ModelFromCadCommand { protected override ModelScope? Scope => ModelScope.Luminarias; }

/// <summary>Botón «Equipos y PCI»: extintores, BIE, detectores, pulsadores, sirenas, señales, cuadros, tomas y dispositivos.</summary>
[Transaction(TransactionMode.Manual)]
[Regeneration(RegenerationOption.Manual)]
public sealed class ModelEquipmentCommand : ModelFromCadCommand { protected override ModelScope? Scope => ModelScope.EquiposPci; }
