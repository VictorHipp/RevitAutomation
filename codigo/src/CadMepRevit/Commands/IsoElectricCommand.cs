using System.Text;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using CadMepRevit.Core;
using CadMepRevit.Revit;
using CadMepRevit.Ui;
using WF = System.Windows.Forms;

namespace CadMepRevit.Commands;

/// <summary>
/// ISO-REV · Electricidad: coloca en Revit las tomas, mecanismos, luminarias y el cuadro de un isométrico de electricidad
/// (<see cref="IsoElectricReader"/>).
/// <list type="number">
/// <item>Cada punto va a su sitio: por la rejilla de coordenadas del isométrico (sobre el plano de planta vinculado si
/// coincide, también si está girado o desplazado; si no, en las coordenadas del proyecto), o, sin rejilla, respecto al
/// cuadro con un clic.</item>
/// <item>Familia: la del proyecto que mejor encaja con el rótulo («TC», «IC», «HORNO»…); si no hay, la de la biblioteca
/// de Revit; si no, una genérica de su categoría.</item>
/// <item>Tomas, mecanismos, apliques y cuadro, en la cara del muro más cercano (también de la arquitectura vinculada) a
/// la altura del rótulo; puntos de luz y downlights, a la altura del rótulo.</item>
/// <item>El circuito («C2») y el rótulo van en Comentarios (y en el parámetro «Circuito» de la familia si lo tiene).</item>
/// </list>
/// Todo en un TransactionGroup: un solo Ctrl+Z lo deshace.
/// </summary>
[Transaction(TransactionMode.Manual)]
[Regeneration(RegenerationOption.Manual)]
public class IsoElectricCommand : IExternalCommand
{
    private const string Title = "ISO-REV · Electricidad";
    private static string? _lastFolder;
    /// <summary>Distancia máxima del punto del isométrico a la cara del muro para colgarlo de él (mm).</summary>
    public const double WallReachMm = 700;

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
            Messages.Error("La vista activa no es una planta.", "Abra la planta del nivel de la vivienda y vuelva a pulsar el botón.");
            return Result.Cancelled;
        }
        var level = planView.GenLevel;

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
        var views = IsoElectricReader.Read(drawing);
        if (views.Count == 0)
        {
            Messages.Info("No se ha encontrado ningún punto eléctrico en el plano.",
                "Se buscan rótulos con su altura y su circuito («TC SALÓN · C2 · h 0,30») junto al extremo de arriba de una vertical dibujada " +
                "desde el suelo. Compruebe que es un isométrico de electricidad y que los rótulos son textos (no bloques ni imágenes).");
            return Result.Cancelled;
        }

        // 2 · Qué isométrico.
        IsoElectricView view = views[0];
        if (views.Count > 1)
        {
            using var form = new ChoiceForm(Title, $"El plano tiene {views.Count} isométricos de electricidad. Elija cuál colocar en el nivel «{level.Name}».",
                views.Select(v => $"{v.Title}  ·  {v.Devices.Count} puntos ({Count(v, IsoDeviceKind.Toma)} tomas, {Count(v, IsoDeviceKind.Interruptor)} mecanismos, " +
                                  $"{Count(v, IsoDeviceKind.Luminaria)} luminarias{(v.Devices.Any(d => d.Kind == IsoDeviceKind.Cuadro) ? ", cuadro" : "")})" +
                                  (v.Grid is not null ? ", con coordenadas" : "")).ToList());
            if (form.ShowDialog() != WF.DialogResult.OK || form.SelectedIndex < 0) return Result.Cancelled;
            view = views[form.SelectedIndex];
        }

        var log = new StringBuilder();
        log.AppendLine(Title.ToUpperInvariant());
        log.AppendLine($"Fecha: {DateTime.Now:yyyy-MM-dd HH:mm}");
        log.AppendLine($"Plano: {Path.GetFileName(path)}");
        log.AppendLine($"Isométrico: {view.Title}; nivel {level.Name}.");
        log.AppendLine($"Puntos: {view.Devices.Count} ({Count(view, IsoDeviceKind.Toma)} tomas, {Count(view, IsoDeviceKind.Interruptor)} mecanismos, " +
                       $"{Count(view, IsoDeviceKind.Luminaria)} luminarias, {Count(view, IsoDeviceKind.Datos)} de datos/TV, {Count(view, IsoDeviceKind.Cuadro)} cuadro).");
        foreach (var p in view.PanelData) log.AppendLine("Cuadro: " + p);
        foreach (var n in view.Notes.Distinct()) log.AppendLine("  " + n);
        foreach (var a in view.Assumed.Distinct()) log.AppendLine("  SUPUESTO: " + a);
        log.AppendLine("  El isométrico no dibuja tubos ni canalizaciones: solo se colocan los puntos (los tubos del plano de planta, con CAD-REV › Bandejas).");
        log.AppendLine();

        // 3 · Dónde va cada punto (pies del proyecto, en el suelo del nivel).
        var where = new List<XYZ>();
        string placementNote;
        if (view.Grid is not null && view.Devices.All(d => d.Plan is not null))
        {
            var samples = view.Devices.Select(d => (d.Plan!.Value.X / 304.8, d.Plan!.Value.Y / 304.8)).ToList();
            var (cad, cadNote) = CadPlacement.FindByCoordinates(doc, samples, fitByPoints: true);
            var t = cad ?? Transform.Identity;
            foreach (var (x, y) in samples) { var q = t.OfPoint(new XYZ(x, y, 0)); where.Add(new XYZ(q.X, q.Y, level.ProjectElevation)); }
            placementNote = cad is not null
                ? $"Colocado por las coordenadas del isométrico ({view.Grid.Describe()}), {cadNote}."
                : $"Colocado por las coordenadas del isométrico ({view.Grid.Describe()}) tomadas como coordenadas del proyecto (origen interno de Revit): {cadNote}. " +
                  "Si el plano de planta de electricidad está vinculado, se coloca encima de él cuando sus mecanismos coinciden.";
        }
        else
        {
            XYZ click;
            try
            {
                click = uidoc.Selection.PickPoint(ObjectSnapTypes.Endpoints | ObjectSnapTypes.Intersections | ObjectSnapTypes.Nearest | ObjectSnapTypes.Centers,
                    $"{Title}: clic donde va {view.AnchorName} de «{view.Title}» en la planta. Esc cancela.");
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
            foreach (var d in view.Devices)
                where.Add(new XYZ(click.X + d.Local.X / 304.8, click.Y + d.Local.Y / 304.8, level.ProjectElevation));
            placementNote = $"El isométrico no tiene rejilla de coordenadas: {view.AnchorName} va donde se ha hecho clic y el resto respecto a él " +
                            "(muévalo y gírelo después si hace falta).";
        }
        log.AppendLine("COLOCACIÓN");
        log.AppendLine("  " + placementNote);
        log.AppendLine();

        // 4 · Familias y colocación.
        FamilyLibrary? library = null;
        var libraryLog = new List<string>();
        try { library = FamilyLibrary.Open(commandData.Application.Application.VersionNumber, Array.Empty<string>()); }
        catch (Exception ex) { libraryLog.Add("Biblioteca de familias no disponible: " + ex.Message); }
        var walls = WallFaces.Collect(doc);
        var created = new List<ElementId>();
        var lines = new List<string>();
        int failed = 0, onWall = 0, withoutWall = 0;
        var buildReport = new BuildReport();
        using var group = new TransactionGroup(doc, Title);
        group.Start();
        try
        {
            using var tx = new Transaction(doc, Title + ": colocar puntos");
            var handling = tx.GetFailureHandlingOptions();
            handling.SetFailuresPreprocessor(new WarningDismisser(buildReport));
            tx.SetFailureHandlingOptions(handling);
            tx.Start();
            var chooser = new ElectricFamilies(doc, library, libraryLog);
            View? planeView = planView;
            for (int i = 0; i < view.Devices.Count; i++)
            {
                var d = view.Devices[i];
                string head = $"{d.Label} · {d.Circuit ?? "sin circuito"} · h {d.HeightMm:0} mm" +
                              (d.Plan is { } pp ? $" · X={pp.X / 1000:0.###}, Y={pp.Y / 1000:0.###} m" : "");
                var symbol = chooser.For(d);
                if (symbol is null)
                {
                    failed++;
                    lines.Add($"  NO COLOCADO {head}: no hay ninguna familia de {ElectricFamilies.CategoryLabel(d.Kind)} en el proyecto ni en la biblioteca. " +
                              "Cargue una (Insertar › Cargar familia) y repita.");
                    continue;
                }
                var (instance, how, wall) = ElectricPlacer.Place(doc, symbol.Value.Symbol, d, where[i], level, walls, ref planeView);
                if (instance is null)
                {
                    failed++;
                    lines.Add($"  NO COLOCADO {head}: Revit no admite la familia «{symbol.Value.Name}» ahí ({how}).");
                    continue;
                }
                if (wall) onWall++; else if (!d.OnCeiling) withoutWall++;
                created.Add(instance.Id);
                ElectricPlacer.WriteCircuit(instance, d);
                lines.Add($"  {head} → «{symbol.Value.Name}»{(symbol.Value.Generic ? " (genérica: SUPUESTO)" : "")}, {how}.");
            }
            tx.Commit();
            if (created.Count == 0) group.RollBack(); else group.Assimilate();
        }
        catch (Exception ex)
        {
            if (group.HasStarted() && !group.HasEnded()) group.RollBack();
            message = ex.ToString();
            Messages.Error("No se ha podido colocar la electricidad: " + ex.Message, "No se ha modificado el modelo.", ex.ToString());
            return Result.Failed;
        }

        log.AppendLine("FAMILIAS");
        foreach (var l in libraryLog.Distinct()) log.AppendLine("  " + l);
        log.AppendLine();
        log.AppendLine($"PUNTOS ({created.Count} colocados, {failed} sin colocar; {onWall} en la cara de un muro, {withoutWall} de pared sin muro cerca: SUPUESTO, revíselos)");
        foreach (var l in lines) log.AppendLine(l);
        foreach (var p in buildReport.Problems.Take(20)) log.AppendLine("  " + p);

        try { if (created.Count > 0) uidoc.Selection.SetElementIds(created); } catch { /* solo ayuda */ }
        bool wheel = false;
        try { wheel = created.Count > 0 && IsoRotateMode.Start(created); } catch { wheel = false; }
        string file = SaveReport(log.ToString());
        Messages.Info($"«{view.Title}»: {created.Count} de {view.Devices.Count} puntos colocados, que quedan seleccionados.",
            placementNote + "\n" +
            (failed > 0 ? $"{failed} sin colocar: vea el informe. " : "") +
            (withoutWall > 0 ? $"{withoutWall} de pared no tenían muro a menos de {WallReachMm:0} mm: quedan sueltos a su altura. " : "") +
            "Si hiciera falta encajarlo: Desplazar (DE) " + (wheel ? "y Ctrl + rueda para girar" : "y Girar (GI)") + ", sin deseleccionar. " +
            "El circuito y el rótulo están en Comentarios. Ctrl+Z lo deshace todo.\n\nInforme: " + file,
            log.ToString());
        return Result.Succeeded;
    }

    private static int Count(IsoElectricView v, IsoDeviceKind kind) => v.Devices.Count(d => d.Kind == kind);

    private static string? AskForFile()
    {
        using var dialog = new WF.OpenFileDialog
        {
            Title = "Elija el plano con el isométrico de electricidad (DWG o DXF)",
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
            string file = Path.Combine(folder, "ultimo_informe_isometrico_electricidad.txt");
            File.WriteAllText(file, text, new UTF8Encoding(true));
            return file;
        }
        catch (Exception ex) { return "(no se pudo guardar: " + ex.Message + ")"; }
    }
}
