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
/// <item>Clic en la planta donde va su bajante; vista previa en planta con «Girar 90°»; clic en las demás bajantes si las
/// hay. Se repite para cada vivienda igual (Esc termina).</item>
/// <item>Se modela con el motor de CAD-REV (tipos, sistemas, codos, tes, reducciones) y se escribe un informe.</item>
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
        log.AppendLine();

        // Colocación automática: si el mismo plano trae la planta de la vivienda (con sus aparatos), el isométrico se encaja
        // sobre ella por sus aparatos y se coloca encima del CAD vinculado, sin clics. Si no encaja, se coloca con clic.
        double unitToMm = DrawingUnits.ToMillimeters(drawing.HeaderUnit ?? DrawingUnit.Milimetros);
        var fits = IsoPlanMatcher.FindAll(view, drawing.SanitaryFixtures, unitToMm);
        bool useAuto = false;
        Transform cadToProject = Transform.Identity;
        string cadNote = "";
        if (fits.Count > 0)
        {
            var (cadT, note, _) = CadPlacement.Find(doc, path, drawing, unitToMm);
            cadNote = note;
            if (cadT is not null) cadToProject = cadT;
            var ask = new TaskDialog(Title)
            {
                MainInstruction = $"«{Short(view.Title)}» encaja sobre la planta del plano ({fits.Count} vivienda{(fits.Count == 1 ? "" : "s")}).",
                MainContent = string.Join("\n", fits.Select((f, i) => $"{i + 1}) {(f.ByName.Length > 0 ? f.ByName + ", " : "")}giro {f.RotationDeg:0}°" +
                                  (f.Mirrored ? " en simetría" : "") + $", {f.Pairs.Count} aparatos emparejados ({string.Join(", ", f.Pairs.Select(p => p.Iso))}), " +
                                  $"desvío medio {f.RmsMm:0} mm")) +
                              "\n\nEl isométrico está dibujado a mano: la red queda a unos centímetros de su sitio real; revise la bajante." +
                              (cadT is null ? "\n\nAtención: el plano no está vinculado en el proyecto; se usan las coordenadas del DWG. " +
                                              "Para que quede encima de la planta, vincúlelo (Insertar › Vincular CAD) y repita." : ""),
                CommonButtons = TaskDialogCommonButtons.Cancel
            };
            ask.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Colocar automáticamente sobre la planta", "Sin clics, en los niveles elegidos.");
            ask.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Colocarlo yo con un clic en la bajante", "Como antes: clic, vista previa y «Girar 90°».");
            var answer = ask.Show();
            if (answer == TaskDialogResult.CommandLink1) useAuto = true;
            else if (answer != TaskDialogResult.CommandLink2) return Result.Cancelled;
        }

        int placed = 0, failures = 0;
        string anchorName = view.Parts.FirstOrDefault(p => !p.Estimated)?.AnchorName ?? "salida";
        string anchorWhat = view.HasStack ? (Kind == MepKind.Conducto ? "el montante" : "la bajante") + " " + anchorName
            : "el punto de referencia (la cota «z=» o el punto más bajo del isométrico)";
        using var group = new TransactionGroup(doc, Title);
        group.Start();
        try
        {
            if (useAuto)
            {
                log.AppendLine("COLOCACIÓN AUTOMÁTICA SOBRE LA PLANTA DEL PLANO");
                log.AppendLine("  " + cadNote);
                foreach (var fit in fits)
                {
                    foreach (var level in chosenLevels)
                    {
                        double? storey = StoreyMm(levels, level);
                        // De mm locales del isométrico a mm del dibujo (encima de su planta); el CAD vinculado lleva al proyecto.
                        var pipes = view.Pipes.Concat(view.StackPieces(storey ?? 3000))
                            .Select(p => p with { Start = fit.ToPlan(p.Start, p.Part), End = fit.ToPlan(p.End, p.Part) }).ToList();
                        log.AppendLine($"COLOCACIÓN {placed + 1} · nivel {level.Name} · {(fit.ByName.Length > 0 ? fit.ByName + " · " : "")}giro {fit.RotationDeg:0}°" +
                                       (fit.Mirrored ? " en simetría" : "") + $" · desvío medio {fit.RmsMm:0} mm");
                        foreach (var pr in fit.Pairs) log.AppendLine($"  {pr.Iso} ↔ aparato de la planta a {pr.DistanceMm:0} mm");
                        foreach (var pr in fit.PartPairs) log.AppendLine($"  {pr.Iso} ↔ aparato de la planta (encaja su parte suelta)");
                        foreach (var n in fit.Notes) log.AppendLine("  " + n);
                        if (storey is null && view.HasStack)
                            log.AppendLine("  SUPUESTO: no hay nivel encima a una distancia normal: el trozo de bajante mide 3000 mm.");
                        var (report, notes) = ModelFromCadCommand.BuildFromIsometric(commandData.Application.Application.VersionNumber, doc, view, pipes, level, cadToProject, path);
                        foreach (var n in notes.Where(n => !string.IsNullOrWhiteSpace(n))) log.AppendLine("  " + n.Replace("\n", "\n  "));
                        if (report is null || report.Status != TransactionStatus.Committed) failures++;
                        log.AppendLine();
                    }
                    placed++;
                }
            }
            else while (true)
            {
                XYZ anchor;
                try
                {
                    anchor = uidoc.Selection.PickPoint(Snaps,
                        $"{Title}: clic donde va {anchorWhat} de «{Short(view.Title)}» ({placed} colocadas; Esc termina).");
                }
                catch (Autodesk.Revit.Exceptions.OperationCanceledException) { break; }

                // Vista previa en planta con «Girar 90°».
                var choice = PreviewLoop(doc, uidoc, planView, view, anchor, ref rotation, Title);
                if (choice == PreviewChoice.Skip) continue;
                if (choice == PreviewChoice.Stop) break;
                var placement = Placement(anchor, rotation);

                // Las demás partes (otras bajantes sin unir a la principal): clic para fijarlas.
                var shifts = new Dictionary<int, P3>();
                foreach (var part in view.Parts.Where(p => p.Estimated))
                {
                    try
                    {
                        var q = uidoc.Selection.PickPoint(Snaps, $"{Title}: clic en {part.AnchorName} (Esc: dejarla donde la estima el isométrico).");
                        var local = placement.Inverse.OfPoint(new XYZ(q.X, q.Y, 0));
                        shifts[part.Index] = new P3(local.X * 304.8 - part.Anchor.X, local.Y * 304.8 - part.Anchor.Y, 0);
                    }
                    catch (Autodesk.Revit.Exceptions.OperationCanceledException)
                    {
                        log.AppendLine($"  SUPUESTO: {part.AnchorName} queda donde la estima el isométrico (sin clic).");
                    }
                }

                foreach (var level in chosenLevels)
                {
                    double? storey = StoreyMm(levels, level);
                    var pipes = Shifted(view.Pipes.Concat(view.StackPieces(storey ?? 3000)), shifts).ToList();
                    log.AppendLine($"COLOCACIÓN {placed + 1} · nivel {level.Name} · {anchorName} en ({anchor.X * 304.8:0}, {anchor.Y * 304.8:0}) mm, giro {rotation:0}°");
                    if (storey is null && view.HasStack)
                        log.AppendLine("  SUPUESTO: no hay nivel encima a una distancia normal: el trozo de bajante mide 3000 mm.");
                    var (report, notes) = ModelFromCadCommand.BuildFromIsometric(commandData.Application.Application.VersionNumber, doc, view, pipes, level, placement, path);
                    foreach (var n in notes.Where(n => !string.IsNullOrWhiteSpace(n))) log.AppendLine("  " + n.Replace("\n", "\n  "));
                    if (report is null || report.Status != TransactionStatus.Committed) failures++;
                    log.AppendLine();
                }
                placed++;
            }
            if (placed == 0) { group.RollBack(); return Result.Cancelled; }
            group.Assimilate();
        }
        catch (Exception ex)
        {
            if (group.HasStarted() && !group.HasEnded()) group.RollBack();
            message = ex.ToString();
            Messages.Error("No se ha podido modelar el isométrico: " + ex.Message, "No se ha modificado el modelo. Revise el informe anterior o envíe este mensaje.", ex.ToString());
            return Result.Failed;
        }

        string file = SaveReport(log.ToString());
        Messages.Info($"{placed} colocaciones en {chosenLevels.Count} nivel(es) desde «{Short(view.Title)}».",
            (failures > 0 ? $"En {failures} casos Revit no pudo crearlo todo: vea el informe. " : "") +
            "Revise en 3D " + (Kind == MepKind.Conducto ? "las cotas, las medidas y las uniones" : "las pendientes, las bajadas a los aparatos y las uniones") +
            ". Ctrl+Z lo deshace todo.\n\nInforme: " + file,
            log.ToString());
        return Result.Succeeded;
    }

    // ---------------------------------------------------------------- vista previa

    private enum PreviewChoice { Accept, Skip, Stop }

    /// <summary>Dibuja la red en planta (líneas de detalle temporales) y pregunta; «Girar 90°» repite con otro giro.</summary>
    private static PreviewChoice PreviewLoop(Document doc, UIDocument uidoc, ViewPlan planView, IsoView view, XYZ anchor, ref double rotation, string Title)
    {
        double z = planView.GenLevel.ProjectElevation;
        while (true)
        {
            var placement = Placement(anchor, rotation);
            using var preview = new Transaction(doc, "Vista previa del isométrico");
            preview.Start();
            try
            {
                foreach (var p in view.Pipes.Concat(view.StackPieces(1)))
                {
                    var a = placement.OfPoint(new XYZ(p.Start.X / 304.8, p.Start.Y / 304.8, 0));
                    var b = placement.OfPoint(new XYZ(p.End.X / 304.8, p.End.Y / 304.8, 0));
                    a = new XYZ(a.X, a.Y, z); b = new XYZ(b.X, b.Y, z);
                    if (a.DistanceTo(b) > 0.01) doc.Create.NewDetailCurve(planView, Line.CreateBound(a, b));
                    else if (p.IsStack)
                        doc.Create.NewDetailCurve(planView, Arc.Create(a, 150 / 304.8, 0, 2 * Math.PI * 0.999, XYZ.BasisX, XYZ.BasisY));
                }
                doc.Regenerate();
                uidoc.RefreshActiveView();
                var dialog = new TaskDialog(Title)
                {
                    MainInstruction = $"¿Coloco aquí «{Short(view.Title)}»? (giro {rotation:0}°)",
                    MainContent = "La red se ve en planta con líneas provisionales. Si está girada, pulse «Girar 90°» hasta que encaje con la vivienda. " +
                                  "Las cotas, pendientes y diámetros son los del isométrico.",
                    CommonButtons = TaskDialogCommonButtons.Cancel
                };
                dialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Colocar aquí");
                dialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Girar 90°");
                dialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink3, "Elegir otro punto");
                var answer = dialog.Show();
                switch (answer)
                {
                    case TaskDialogResult.CommandLink1: return PreviewChoice.Accept;
                    case TaskDialogResult.CommandLink2: rotation = (rotation + 90) % 360; break;
                    case TaskDialogResult.CommandLink3: return PreviewChoice.Skip;
                    default: return PreviewChoice.Stop;
                }
            }
            finally
            {
                if (preview.GetStatus() == TransactionStatus.Started) preview.RollBack();
            }
        }
    }

    // ---------------------------------------------------------------- ayudas

    /// <summary>De mm locales del isométrico (XY) a pies del proyecto: giro alrededor de la bajante y traslado al clic.</summary>
    private static Transform Placement(XYZ anchor, double rotationDegrees)
    {
        var t = Transform.CreateRotation(XYZ.BasisZ, rotationDegrees * Math.PI / 180);
        t.Origin = new XYZ(anchor.X, anchor.Y, 0);
        return t;
    }

    private static IEnumerable<IsoPipe> Shifted(IEnumerable<IsoPipe> pipes, Dictionary<int, P3> shifts) =>
        pipes.Select(p => shifts.TryGetValue(p.Part, out var d) ? p with { Start = p.Start + d, End = p.End + d } : p);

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
