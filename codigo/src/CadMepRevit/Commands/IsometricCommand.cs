using System.Text;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using CadMepRevit.Core;
using CadMepRevit.Revit;
using CadMepRevit.Ui;
using WF = System.Windows.Forms;

namespace CadMepRevit.Commands;

/// <summary>
/// ISO-REV (botones Tuberías y Conductos): modela en Revit la red dibujada en un isométrico CAD. Cada botón lee solo las
/// capas de su instalación (<see cref="Kind"/>).
/// <list type="number">
/// <item>Se elige el DWG/DXF; <see cref="IsometricReader"/> encuentra sus isométricos y los pasa a 3D (los textos
/// mandan: «z=», «h=», «Ø», «%»).</item>
/// <item>Se elige cuál (p. ej. «VIVIENDA TIPO 1A») y en qué niveles se repite.</item>
/// <item>Clic en la bajante del isométrico dibujado en el CAD (en cualquier punto de ella: se ajusta a su llegada) o donde
/// vaya en la planta.</item>
/// <item>Se modela con el motor de CAD-REV (tipos, sistemas, codos, tes, reducciones) y se escribe un informe.</item>
/// <item>Lo creado queda seleccionado para encajarlo con Desplazar y Girar de Revit (ratón, cualquier ángulo).</item>
/// </list>
/// Todo dentro de un TransactionGroup: un solo Ctrl+Z lo deshace.
/// </summary>
[Transaction(TransactionMode.Manual)]
[Regeneration(RegenerationOption.Manual)]
public class IsometricCommand : IExternalCommand
{
    /// <summary>Qué modela este botón: Tuberías (por defecto) o Conductos. Solo se leen las capas de esa instalación.</summary>
    protected virtual MepKind Kind => MepKind.Tuberia;

    private string Title => "ISO-REV · " + (Kind == MepKind.Conducto ? "Conductos" : "Tuberías");
    private string Plural => Kind == MepKind.Conducto ? "conductos" : "tuberías";
    private static string? _lastFolder;
    private static readonly ObjectSnapTypes Snaps = ObjectSnapTypes.Endpoints | ObjectSnapTypes.Intersections | ObjectSnapTypes.Centers |
                                                    ObjectSnapTypes.Midpoints | ObjectSnapTypes.Nearest | ObjectSnapTypes.Quadrants;

    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        var uidoc = commandData.Application.ActiveUIDocument;
        if (uidoc?.Document is not { IsFamilyDocument: false, IsReadOnly: false } doc)
        {
            Messages.Error("No hay un proyecto de Revit editable abierto.", "Abra el proyecto y vuelva a pulsar el botón.");
            return Result.Cancelled;
        }
        if (doc.ActiveView is not ViewPlan planView || planView.GenLevel is null)
        {
            Messages.Error("La vista activa no es una planta.", "Abra la planta del nivel donde va la red (la de la vivienda) y vuelva a pulsar el botón: " +
                                                                  "en ella se hace clic en la bajante.");
            return Result.Cancelled;
        }

        // 1 · Archivo y lectura.
        string? path = AskForFile();
        if (path is null) return Result.Cancelled;
        CadDrawing drawing;
        try { drawing = CadReader.Read(path); }
        catch (Exception ex)
        {
            Messages.Error($"No se ha podido leer «{Path.GetFileName(path)}»: {ex.Message}",
                "Ábralo en AutoCAD y guárdelo como DXF (Archivo › Guardar como › DXF de AutoCAD), y vuelva a pulsar el botón eligiendo el DXF.");
            return Result.Cancelled;
        }
        var views = IsometricReader.Read(drawing, k => k == Kind);
        if (views.Count == 0)
        {
            Messages.Info($"No se ha encontrado ningún isométrico de {Plural} en el plano.",
                $"Se buscan líneas en capas de {Plural} ({(Kind == MepKind.Conducto ? "conductos, clima, ventilación, extracción…" : "tuberías, saneamiento, fontanería, AF, ACS…")}) " +
                "dibujadas en isométrico: horizontales a 30° y 150° y verticales a 90°. Compruebe que la red está en esas capas y no dentro de un bloque de otra capa; " +
                $"si es de la otra instalación, use el otro botón de ISO-REV; si el plano es una planta, use CAD-REV.");
            return Result.Cancelled;
        }

        // 2 · Qué isométrico, en qué niveles y con qué giro.
        var levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => l.ProjectElevation).ToList();
        IsoView view;
        List<Level> chosenLevels;
        double rotation;
        using (var form = new IsometricForm(views, levels, planView.GenLevel.Id, Path.GetFileName(path), Title))
        {
            if (form.ShowDialog() != WF.DialogResult.OK || form.SelectedView is null) return Result.Cancelled;
            view = form.SelectedView;
            chosenLevels = form.SelectedLevels;
            rotation = form.RotationDegrees;
        }
        if (chosenLevels.Count == 0) chosenLevels.Add(planView.GenLevel);

        // Sin tipos con uniones (codos, tes, transiciones) no se crea ninguna: como en CAD-REV, se ofrece «Preparar proyecto»
        // (copia de la plantilla Sistemas lo que falte) antes de colocar nada.
        if (!ProjectPreparer.OfferBefore(doc, Kind == MepKind.Conducto ? ModelScope.Conductos : ModelScope.Tuberias, out string? prepareNote))
            return Result.Cancelled;

        // 3 · Colocar (una o varias viviendas iguales) y modelar.
        var log = new StringBuilder();
        log.AppendLine(Title.ToUpperInvariant());
        log.AppendLine($"Fecha: {DateTime.Now:yyyy-MM-dd HH:mm}");
        log.AppendLine($"Plano: {Path.GetFileName(path)}");
        log.AppendLine($"Isométrico: {view.Title}");
        log.AppendLine($"Red: capa '{view.Layer}' ({MepKinds.Label(view.Kind)}{(view.Gravity ? ", por gravedad" : "")}); {view.Pipes.Count} tramos, " +
                       $"{view.TotalLengthMm / 1000:0.00} m; bajantes: {(view.HasStack ? string.Join(", ", view.Stacks.Select(s => s.Name)) : "ninguna")}; " +
                       $"aparatos: {view.Fixtures.Count}" + (view.Material.Length > 0 ? $"; material {view.Material}" : "") + ".");
        log.AppendLine($"Niveles: {string.Join(", ", chosenLevels.Select(l => l.Name))}.");
        if (prepareNote is not null) log.AppendLine(prepareNote);
        log.AppendLine();
        log.AppendLine("LECTURA DEL ISOMÉTRICO");
        foreach (var n in view.Notes.Distinct()) log.AppendLine("  " + n);
        foreach (var a in view.Assumed.Distinct()) log.AppendLine("  SUPUESTO: " + a);
        foreach (var f in view.Fixtures)
            log.AppendLine($"  Aparato {f.Name}: desagüe {(f.DiameterMm is double d ? $"Ø{d:0}" : "sin Ø")}" +
                           $"{(f.HeightMm is double h ? $" a {h:0} mm del suelo" : "")} («{f.Text}»).");
        foreach (var c in view.Clashes)
            log.AppendLine($"  CHOQUE sin resolver entre '{c.LayerA}' y '{c.LayerB}' ({-c.ClearanceMm:0} mm de solape) " +
                           (view.PlanPoint(c.Point.X, c.Point.Y) is { } cp ? $"en X={cp.X / 1000:0.###}, Y={cp.Y / 1000:0.###} m de la planta" : $"en ({c.Point.X:0}, {c.Point.Y:0}) mm del isométrico") +
                           $", a {c.Point.Z:0} mm del suelo: sepárelos a mano.");
        log.AppendLine();

        // Colocación. Con rejilla de coordenadas («X=…», «Y=…»), sola: cada punto va a sus coordenadas de la planta, sobre el
        // plano de planta vinculado si está (o, si no, en las coordenadas del proyecto). Sin rejilla, un clic sobre la bajante
        // del isométrico dibujado en el CAD (en cualquier punto de ella) o donde vaya en la planta. En los dos casos la red
        // queda seleccionada para moverla y girarla con el ratón si hiciera falta.
        double unitToMm = DrawingUnits.ToMillimeters(drawing.HeaderUnit ?? DrawingUnit.Milimetros);
        string anchorName = view.Parts.FirstOrDefault(p => !p.Estimated)?.AnchorName ?? "salida";
        string anchorWhat = view.HasStack ? (Kind == MepKind.Conducto ? "el montante" : "la bajante") + " " + anchorName
            : "el punto de referencia (la cota «z=» o el punto más bajo del isométrico)";
        Transform placement;
        string anchorNote, cadNote;
        bool byCoordinates = view.Grid is not null;
        if (view.Grid is not null)
        {
            (placement, anchorNote) = CoordinatePlacement(doc, view, path);
            cadNote = "Posición por la " + view.Grid.Describe() + ".";
        }
        else
        {
            Transform? cadToProject;
            (cadToProject, cadNote, _) = CadPlacement.Find(doc, path, drawing, unitToMm);
            XYZ click;
            try
            {
                click = uidoc.Selection.PickPoint(Snaps,
                    $"{Title}: clic en {anchorWhat} de «{Short(view.Title)}» (sobre el isométrico del CAD, en cualquier punto de ella) o donde vaya en la planta. Esc cancela.");
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
            XYZ anchorPoint;
            (anchorPoint, anchorNote) = Anchor(view, click, cadToProject, unitToMm, anchorWhat);
            placement = Placement(anchorPoint, rotation);
        }
        var anchor = placement.Origin;

        // Válvulas, llaves de escuadra y bombas de calor que tenga ya el proyecto: a la caché de este PC (fuera de toda
        // transacción), para cargarlas solas en otros proyectos; y la biblioteca de familias para buscarlas si faltan.
        foreach (var h in IsoPartFamilies.Harvest(doc)) log.AppendLine("  " + h);
        FamilyLibrary? library = null;
        try { library = FamilyLibrary.Open(commandData.Application.Application.VersionNumber, Array.Empty<string>()); } catch { library = null; }

        int failures = 0;
        var created = new List<ElementId>();
        long lastIdBefore = LastMepId(doc);
        using var group = new TransactionGroup(doc, Title);
        group.Start();
        try
        {
            log.AppendLine("COLOCACIÓN");
            log.AppendLine("  " + anchorNote);
            log.AppendLine("  " + cadNote);
            foreach (var part in view.Parts.Where(p => p.Estimated))
                log.AppendLine($"  SUPUESTO: {part.AnchorName} queda donde la estima el isométrico (el papel no da la profundidad): selecciónela y muévala a su sitio.");
            log.AppendLine();
            foreach (var level in chosenLevels)
            {
                double? storey = StoreyMm(levels, level);
                var pipes = view.Pipes.Concat(view.StackPieces(storey ?? 3000)).ToList();
                log.AppendLine(byCoordinates
                    ? $"NIVEL {level.Name} · {anchorName} en ({anchor.X * 304.8:0}, {anchor.Y * 304.8:0}) mm del proyecto, por coordenadas"
                    : $"NIVEL {level.Name} · {anchorName} en ({anchor.X * 304.8:0}, {anchor.Y * 304.8:0}) mm, giro inicial {rotation:0}°");
                if (storey is null && view.HasStack)
                    log.AppendLine("  SUPUESTO: no hay nivel encima a una distancia normal: el trozo de bajante mide 3000 mm.");
                long levelStart = LastMepId(doc);
                var (report, notes) = ModelFromCadCommand.BuildFromIsometric(commandData.Application.Application.VersionNumber, doc, view, pipes, level, placement, path);
                foreach (var n in notes.Where(n => !string.IsNullOrWhiteSpace(n))) log.AppendLine("  " + n.Replace("\n", "\n  "));
                // Válvulas de corte, caja de la llave general, llaves de escuadra en las tomas y bomba de calor. Si no hay
                // ninguna válvula de corte en el proyecto ni en la caché, la de la plantilla alemana de Revit (dentro del grupo).
                var partsLog = new List<string>();
                if (view.Valves.Count > 0)
                    try { if (IsoPartFamilies.CopyFromTemplates(doc, IsoPartKind.ValvulaCorte) is { } copied) partsLog.Add(copied); }
                    catch (Exception ex) { partsLog.Add("No se pudo copiar la válvula de la plantilla de Revit: " + ex.Message); }
                IsoPartsPlacer.Place(doc, level, view, placement, library, levelStart, partsLog);
                foreach (var n in partsLog) log.AppendLine("  " + n);
                if (report is null || report.Status != TransactionStatus.Committed) failures++;
                log.AppendLine();
            }
            created = CreatedSince(doc, lastIdBefore);
            if (created.Count == 0 && failures == chosenLevels.Count) { group.RollBack(); }
            else group.Assimilate();
        }
        catch (Exception ex)
        {
            if (group.HasStarted() && !group.HasEnded()) group.RollBack();
            message = ex.ToString();
            Messages.Error("No se ha podido modelar el isométrico: " + ex.Message, "No se ha modificado el modelo. Revise el informe anterior o envíe este mensaje.", ex.ToString());
            return Result.Failed;
        }

        // La red queda seleccionada: Desplazar y Girar de Revit la mueven entera (tuberías, codos, tes y accesorios juntos).
        try { if (created.Count > 0) uidoc.Selection.SetElementIds(created); } catch { /* la selección es solo una ayuda */ }
        // Mientras siga seleccionada, Ctrl + rueda del ratón la gira alrededor de su bajante.
        bool wheel = false;
        try { wheel = created.Count > 0 && IsoRotateMode.Start(created); } catch { wheel = false; }

        string file = SaveReport(log.ToString());
        Messages.Info($"«{Short(view.Title)}» modelado en {chosenLevels.Count} nivel(es): {created.Count} elementos, que quedan seleccionados.",
            (failures > 0 ? $"En {failures} nivel(es) Revit no pudo crearlo todo: vea el informe. " : "") +
            (byCoordinates ? anchorNote + "\nSi aun así no cuadra, encájelo con el ratón, sin deseleccionar:\n"
                           : "Ahora encájelo sobre el CAD con el ratón, sin deseleccionar:\n") +
            "• Mover: Desplazar (DE o MV), clic en la bajante y clic donde va.\n" +
            (wheel
                ? $"• Girar: Ctrl + rueda del ratón, {IsoRotateMode.StepDegrees:0}° por muesca (Ctrl + Mayús + rueda: {IsoRotateMode.BigStepDegrees:0}°), " +
                  "alrededor de la bajante. Funciona mientras la red siga seleccionada; al deseleccionarla, la rueda vuelve a hacer zoom.\n"
                : "• Girar: Girar (GI o RO), arrastre el centro de giro a la bajante y gire a cualquier ángulo.\n") +
            "Las cotas, pendientes y diámetros no cambian al moverlo o girarlo. Para otra vivienda igual, cópiela (CO) o pulse otra vez el botón. " +
            "Ctrl+Z deshace el modelado entero.\n\nInforme: " + file,
            log.ToString());
        return Result.Succeeded;
    }

    // ---------------------------------------------------------------- colocación

    /// <summary>
    /// Punto del proyecto donde va el (0, 0) de la red. Si el clic cae sobre la bajante del isométrico dibujado (o dentro de
    /// él) en el CAD del proyecto, la llegada de la bajante en el papel, sea cual sea el punto de la bajante en que se hizo
    /// clic; si no, el clic tal cual.
    /// </summary>
    private static (XYZ Anchor, string Note) Anchor(IsoView view, XYZ click, Transform? cadToProject, double unitToMm, string anchorWhat)
    {
        var flat = new XYZ(click.X, click.Y, 0);
        if (cadToProject is null)
            return (flat, $"Clic en ({click.X * 304.8:0}, {click.Y * 304.8:0}) mm: el plano no está vinculado en el proyecto, se usa el clic tal cual.");
        // Del proyecto (pies) al dibujo: el CAD lleva mm del dibujo (en pies) al proyecto.
        var inDrawing = cadToProject.Inverse.OfPoint(flat);
        var paper = view.PaperAnchor((inDrawing.X * 304.8 / unitToMm, inDrawing.Y * 304.8 / unitToMm), unitToMm);
        if (paper is not { } p)
            return (flat, $"Clic en ({click.X * 304.8:0}, {click.Y * 304.8:0}) mm, fuera del isométrico dibujado: se usa el clic tal cual.");
        var q = cadToProject.OfPoint(new XYZ(p.X * unitToMm / 304.8, p.Y * unitToMm / 304.8, 0));
        return (new XYZ(q.X, q.Y, 0), $"Clic sobre el isométrico dibujado: {anchorWhat} se coloca en su llegada tal como está dibujada " +
                                       $"(se corrige {flat.DistanceTo(new XYZ(q.X, q.Y, 0)) * 304.8:0} mm desde el clic).");
    }

    /// <summary>
    /// Colocación por la rejilla de coordenadas: de mm locales del isométrico a pies del proyecto. Las coordenadas de la
    /// planta se buscan sobre el CAD del proyecto con el que coinciden (el plano de planta de la instalación); si ninguno
    /// coincide, son las del proyecto (origen interno de Revit).
    /// </summary>
    private static (Transform T, string Note) CoordinatePlacement(Document doc, IsoView view, string isometricFile)
    {
        (double X, double Y) P(double x, double y) => view.PlanPoint(x, y)!.Value;
        // Puntos de la red en coordenadas de la planta, para buscar el CAD sobre el que caen.
        var samples = view.Pipes.SelectMany(p => new[] { p.Start, p.End }).Concat(view.Fixtures.Select(f => f.Point)).Concat(view.Stacks.Select(s => s.Point))
            .Select(q => P(q.X, q.Y)).Select(q => (Math.Round(q.X / 50), Math.Round(q.Y / 50))).Distinct()
            .Select(q => (q.Item1 * 50 / 304.8, q.Item2 * 50 / 304.8)).ToList();
        var (cad, cadNote) = CadPlacement.FindByCoordinates(doc, samples, excludeFile: isometricFile);
        var toProject = cad ?? Transform.Identity;
        var o = P(0, 0); var x = P(1000, 0); var y = P(0, 1000);
        var t = Transform.Identity;
        t.Origin = toProject.OfPoint(new XYZ(o.X / 304.8, o.Y / 304.8, 0));
        t.BasisX = toProject.OfVector(new XYZ((x.X - o.X) / 1000, (x.Y - o.Y) / 1000, 0));
        t.BasisY = toProject.OfVector(new XYZ((y.X - o.X) / 1000, (y.Y - o.Y) / 1000, 0));
        t.BasisZ = XYZ.BasisZ;
        t.Origin = new XYZ(t.Origin.X, t.Origin.Y, 0);
        string where = $"X={o.X / 1000:0.###}, Y={o.Y / 1000:0.###} m";
        return (t, cad is not null
            ? $"Colocado por las coordenadas del isométrico ({where} de la planta), {cadNote}."
            : $"Colocado por las coordenadas del isométrico ({where}) tomadas como coordenadas del proyecto (origen interno de Revit): {cadNote}. " +
              "Si el plano de planta de la instalación está vinculado en otra posición, vincúlelo y repita para que se coloque encima.");
    }

    private static readonly BuiltInCategory[] MepCategories =
    {
        BuiltInCategory.OST_PipeCurves, BuiltInCategory.OST_PipeFitting, BuiltInCategory.OST_PipeAccessory, BuiltInCategory.OST_FlexPipeCurves,
        BuiltInCategory.OST_DuctCurves, BuiltInCategory.OST_DuctFitting, BuiltInCategory.OST_DuctAccessory, BuiltInCategory.OST_DuctTerminal,
        BuiltInCategory.OST_FlexDuctCurves, BuiltInCategory.OST_PlumbingFixtures, BuiltInCategory.OST_MechanicalEquipment, BuiltInCategory.OST_GenericModel
    };

    private static FilteredElementCollector MepElements(Document doc) =>
        new FilteredElementCollector(doc).WherePasses(new ElementMulticategoryFilter(MepCategories)).WhereElementIsNotElementType();

    /// <summary>Número del último elemento de instalaciones del proyecto: los que se creen después tendrán uno mayor.</summary>
    private static long LastMepId(Document doc) => MepElements(doc).Select(e => e.Id.Value).DefaultIfEmpty(0).Max();

    /// <summary>Lo creado por este botón (tuberías o conductos, uniones, accesorios), para dejarlo seleccionado.</summary>
    private static List<ElementId> CreatedSince(Document doc, long lastIdBefore) =>
        MepElements(doc).Where(e => e.Id.Value > lastIdBefore && e.ViewSpecific == false).Select(e => e.Id).ToList();

    // ---------------------------------------------------------------- ayudas

    /// <summary>De mm locales del isométrico (XY) a pies del proyecto: giro alrededor de la bajante y traslado al clic.</summary>
    private static Transform Placement(XYZ anchor, double rotationDegrees)
    {
        var t = Transform.CreateRotation(XYZ.BasisZ, rotationDegrees * Math.PI / 180);
        t.Origin = new XYZ(anchor.X, anchor.Y, 0);
        return t;
    }

    /// <summary>Altura de planta (mm) hasta el nivel de encima, si es razonable (1,5 a 10 m).</summary>
    private static double? StoreyMm(List<Level> levels, Level level)
    {
        var next = levels.FirstOrDefault(l => l.ProjectElevation > level.ProjectElevation + 1e-6);
        if (next is null) return null;
        double mm = (next.ProjectElevation - level.ProjectElevation) * 304.8;
        return mm is >= 1500 and <= 10000 ? mm : null;
    }

    private static string Short(string title) => title.Length <= 60 ? title : "…" + title.Substring(title.Length - 58);

    private static string? AskForFile()
    {
        using var dialog = new WF.OpenFileDialog
        {
            Title = "Elija el plano con el isométrico (DWG o DXF)",
            Filter = "Planos CAD (*.dwg;*.dxf)|*.dwg;*.dxf|Todos los archivos|*.*",
            InitialDirectory = _lastFolder ?? Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
        };
        if (dialog.ShowDialog() != WF.DialogResult.OK) return null;
        _lastFolder = Path.GetDirectoryName(dialog.FileName);
        return dialog.FileName;
    }

    private static string SaveReport(string text)
    {
        try
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CadMepRevit");
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, "ultimo_informe_isometrico.txt");
            File.WriteAllText(file, text, new UTF8Encoding(true));
            return file;
        }
        catch (Exception ex) { return "(no se pudo guardar: " + ex.Message + ")"; }
    }
}
