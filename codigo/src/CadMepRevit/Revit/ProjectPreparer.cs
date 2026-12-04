using System.Text;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Electrical;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using CadMepRevit.Core;

namespace CadMepRevit.Revit;

/// <summary>
/// «Preparar proyecto»: completa el proyecto abierto con lo que le falte de la plantilla «Sistemas» de Revit (tipos y
/// sistemas de tubería, conducto, bandeja y tubo, uniones, accesorios, familias de red, etiquetas, cajetines, plantillas
/// de vista y aislamientos). Nunca sobrescribe nada: lo que ya existe con el mismo nombre se conserva. Después añade
/// a los tipos del proyecto sin uniones las que haya (FittingSetup). Todo queda en un solo Ctrl+Z.
/// Ver docs/ESPEC_PROYECTOS_INICIADOS_2026-12-01.md, apartado 4.
/// </summary>
public static class ProjectPreparer
{
    /// <summary>Resultado para el informe y el resumen en pantalla.</summary>
    public sealed class Outcome
    {
        public string? TemplatePath { get; set; }
        public List<string> Added { get; } = new();
        public List<string> Kept { get; } = new();
        public List<string> FittingsLog { get; } = new();
        public List<string> Problems { get; } = new();
        public bool Done { get; set; }

        public string Format(string projectTitle)
        {
            var sb = new StringBuilder();
            sb.AppendLine("PREPARAR PROYECTO · " + DateTime.Now.ToString("dd/MM/yyyy HH:mm"));
            sb.AppendLine("Proyecto: " + projectTitle);
            sb.AppendLine("Plantilla de origen: " + (TemplatePath ?? "(no encontrada)"));
            sb.AppendLine();
            sb.AppendLine($"AÑADIDO AL PROYECTO ({Added.Count})");
            foreach (var a in Added) sb.AppendLine("  + " + a);
            if (Added.Count == 0) sb.AppendLine("  (nada: el proyecto ya tenía todo lo de la plantilla)");
            sb.AppendLine();
            var kept = Kept.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            sb.AppendLine($"YA EXISTÍA EN EL PROYECTO Y SE CONSERVA ({kept.Count})");
            foreach (var k in kept) sb.AppendLine("  = " + k);
            sb.AppendLine();
            sb.AppendLine("UNIONES DE LOS TIPOS DEL PROYECTO");
            foreach (var f in FittingsLog) sb.AppendLine("  " + f);
            if (FittingsLog.Count == 0) sb.AppendLine("  (todos los tipos ya tenían sus uniones)");
            if (Problems.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine($"NO SE PUDO ({Problems.Count})");
                foreach (var p in Problems) sb.AppendLine("  ! " + p);
            }
            return sb.ToString();
        }
    }

    // Tipos que se copian por clase (se compara por clase y nombre).
    private static readonly (Type Class, string Label)[] TypeClasses =
    {
        (typeof(PipeType), "Tipo de tubería"),
        (typeof(FlexPipeType), "Tipo de tubería flexible"),
        (typeof(PipingSystemType), "Tipo de sistema de tuberías"),
        (typeof(DuctType), "Tipo de conducto"),
        (typeof(FlexDuctType), "Tipo de conducto flexible"),
        (typeof(MechanicalSystemType), "Tipo de sistema de conductos"),
        (typeof(CableTrayType), "Tipo de bandeja de cables"),
        (typeof(ConduitType), "Tipo de tubo"),
        (typeof(PipeInsulationType), "Tipo de aislamiento de tubería"),
        (typeof(DuctInsulationType), "Tipo de aislamiento de conducto"),
    };

    // Familias que se copian por categoría (se compara por nombre de familia).
    private static readonly (string Label, BuiltInCategory[] Categories)[] FamilyGroups =
    {
        ("Uniones", new[] { BuiltInCategory.OST_PipeFitting, BuiltInCategory.OST_DuctFitting,
                            BuiltInCategory.OST_CableTrayFitting, BuiltInCategory.OST_ConduitFitting }),
        ("Accesorios", new[] { BuiltInCategory.OST_PipeAccessory, BuiltInCategory.OST_DuctAccessory }),
        ("Familias de red", new[] { BuiltInCategory.OST_LightingFixtures, BuiltInCategory.OST_LightingDevices,
                                    BuiltInCategory.OST_ElectricalFixtures, BuiltInCategory.OST_DataDevices,
                                    BuiltInCategory.OST_TelephoneDevices, BuiltInCategory.OST_FireAlarmDevices,
                                    BuiltInCategory.OST_ElectricalEquipment, BuiltInCategory.OST_MechanicalEquipment,
                                    BuiltInCategory.OST_DuctTerminal, BuiltInCategory.OST_PlumbingFixtures,
                                    BuiltInCategory.OST_Sprinklers }),
        ("Etiquetas", new[] { BuiltInCategory.OST_PipeTags, BuiltInCategory.OST_DuctTags, BuiltInCategory.OST_CableTrayTags,
                              BuiltInCategory.OST_ConduitTags, BuiltInCategory.OST_FlexPipeTags, BuiltInCategory.OST_FlexDuctTags,
                              BuiltInCategory.OST_PipeFittingTags, BuiltInCategory.OST_DuctFittingTags,
                              BuiltInCategory.OST_PipeAccessoryTags, BuiltInCategory.OST_DuctAccessoryTags,
                              BuiltInCategory.OST_LightingFixtureTags, BuiltInCategory.OST_LightingDeviceTags,
                              BuiltInCategory.OST_ElectricalFixtureTags, BuiltInCategory.OST_ElectricalEquipmentTags,
                              BuiltInCategory.OST_MechanicalEquipmentTags, BuiltInCategory.OST_DuctTerminalTags,
                              BuiltInCategory.OST_PlumbingFixtureTags, BuiltInCategory.OST_SprinklerTags,
                              BuiltInCategory.OST_PipeInsulationsTags, BuiltInCategory.OST_DuctInsulationsTags }),
        ("Cajetines", new[] { BuiltInCategory.OST_TitleBlocks }),
    };

    /// <summary>
    /// Plantillas «Sistemas» candidatas para la versión de Revit en uso, en orden, estén donde estén (ver
    /// <see cref="TemplateFinder"/>): la de la última vez, las configuradas en Revit (C:, D:, red…), la carpeta estándar de
    /// cada unidad, las de versiones anteriores y una búsqueda acotada por las unidades.
    /// </summary>
    public static TemplateFinder.Result FindSystemsTemplates(Autodesk.Revit.ApplicationServices.Application app)
    {
        int year = int.TryParse(app.VersionNumber, out int y) ? y : DateTime.Now.Year;
        string? revitDefault = null;
        // Plantilla por defecto de Revit, si esta versión de la API la da (por reflexión: no existe en todas).
        try { revitDefault = app.GetType().GetProperty("DefaultProjectTemplate")?.GetValue(app) as string; }
        catch (Exception) { /* no disponible */ }
        return TemplateFinder.Find(new TemplateFinder.Inputs
        {
            Year = year,
            MemoryFile = TemplateFinder.MemoryFileFor(year),
            RevitDefaultTemplate = revitDefault
        });
    }

    /// <summary>Si no se encuentra ninguna: pedir el archivo una vez (se recuerda para la próxima).</summary>
    private static string? AskForTemplate(string revitYear, IEnumerable<string> searched)
    {
        using var dialog = new System.Windows.Forms.OpenFileDialog
        {
            Title = $"No encuentro la plantilla «Sistemas» de Revit {revitYear}: elíjala (Systems-Default….rte) y la recordaré",
            Filter = "Plantillas de Revit (*.rte)|*.rte",
            CheckFileExists = true
        };
        return dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK ? dialog.FileName : null;
    }

    /// <summary>
    /// Lo que le falta al proyecto para este botón (vacío = nada): tipos de tramo de la instalación o uniones de esos
    /// tipos. Los botones de familias (Luminarias, Equipos y PCI) no lo necesitan: colocan genéricas si faltan.
    /// </summary>
    public static List<string> MissingFor(Document doc, ModelScope? scope)
    {
        var missing = new List<string>();
        void Check<T>(string label) where T : MEPCurveType
        {
            var types = new FilteredElementCollector(doc).OfClass(typeof(T)).Cast<MEPCurveType>().ToList();
            if (types.Count == 0) { missing.Add("tipos de " + label); return; }
            var sinUniones = types.Where(t => RevitCatalog.MissingFittingsOf(t).Count > 0).Select(t => t.Name).ToList();
            if (sinUniones.Count == types.Count)
                missing.Add($"uniones de {label} (ningún tipo las tiene: {string.Join(", ", sinUniones.Take(4))})");
        }
        bool all = scope is null;
        if (all || scope == ModelScope.Tuberias) Check<PipeType>("tubería");
        if (all || scope == ModelScope.Conductos) Check<DuctType>("conducto");
        if (all || scope == ModelScope.Bandejas) { Check<CableTrayType>("bandeja de cables"); Check<ConduitType>("tubo eléctrico"); }
        return missing;
    }

    /// <summary>Copia desde la plantilla lo que falte. Abre la plantilla sin mostrarla y la cierra sin guardar.</summary>
    public static Outcome Run(Document doc)
    {
        var outcome = new Outcome();
        var app = doc.Application;
        // La plantilla se busca sola (esté en C:, en D:, en red…); se prueba cada candidata hasta que una se abra.
        var found = FindSystemsTemplates(app);
        var failures = new List<string>();
        Document? source = null;
        foreach (var candidate in found.Candidates)
        {
            // Un proyecto nuevo creado con la plantilla (no se abre ni se bloquea el archivo .rte).
            try { source = app.NewProjectDocument(candidate); outcome.TemplatePath = candidate; break; }
            catch (Exception ex) { failures.Add($"«{candidate}»: {ex.Message}"); }
        }
        if (source is null)
        {
            // Ninguna: se pide una vez y se recuerda.
            var chosen = AskForTemplate(app.VersionNumber, found.Searched);
            if (chosen is not null)
            {
                try { source = app.NewProjectDocument(chosen); outcome.TemplatePath = chosen; }
                catch (Exception ex) { failures.Add($"«{chosen}»: {ex.Message}"); }
            }
        }
        if (source is null)
        {
            outcome.Problems.Add($"No se encuentra ninguna plantilla «Sistemas» de Revit {app.VersionNumber} que se pueda abrir. " +
                                 "Se ha buscado en: " + string.Join("; ", found.Searched.Distinct().Take(12)) + "." +
                                 (failures.Count > 0 ? " No se pudieron abrir: " + string.Join("; ", failures.Take(5)) + "." : "") +
                                 " Cómo corregirlo: vuelva a pulsar el botón y elija el archivo Systems-Default….rte cuando lo pida " +
                                 "(se recordará), o instale las plantillas de Revit (contenido del instalador). No se ha cambiado nada.");
            return outcome;
        }
        if (int.TryParse(app.VersionNumber, out int year)) TemplateFinder.Remember(TemplateFinder.MemoryFileFor(year), outcome.TemplatePath!);

        try
        {

            // Válvulas, llaves de escuadra y bombas de calor de Autodesk que ya tenga este proyecto o la plantilla: a la caché de
            // este PC (fuera del repositorio), para cargarlas solas en los demás proyectos.
            outcome.FittingsLog.AddRange(IsoPartFamilies.Harvest(doc));
            outcome.FittingsLog.AddRange(IsoPartFamilies.Harvest(source));
            var typesBefore = TypeKeys(doc);
            var familiesBefore = FamilyNames(doc);
            var templatesBefore = ViewTemplateNames(doc);

            using var group = new TransactionGroup(doc, "RevitAutomation: preparar proyecto");
            group.Start();

            // 1 · Tipos (arrastran sus familias de unión y sus preferencias de enrutamiento).
            CopyStep(doc, "Preparar proyecto: tipos", outcome, () =>
            {
                var ids = new List<ElementId>();
                foreach (var (cls, label) in TypeClasses)
                    foreach (var e in new FilteredElementCollector(source).OfClass(cls).WhereElementIsElementType())
                    {
                        if (typesBefore.Contains(Key(cls, e.Name))) outcome.Kept.Add($"{label}: {e.Name}");
                        else ids.Add(e.Id);
                    }
                return ids;
            }, source);

            // 2 · Familias por grupos (las que haya traído el paso 1 ya están y no se repiten).
            foreach (var (label, cats) in FamilyGroups)
            {
                CopyStep(doc, "Preparar proyecto: " + label.ToLowerInvariant(), outcome, () =>
                {
                    var present = FamilyNames(doc);
                    var ids = new List<ElementId>();
                    foreach (var cat in cats)
                    {
                        IEnumerable<FamilySymbol> symbols;
                        try { symbols = new FilteredElementCollector(source).OfClass(typeof(FamilySymbol)).OfCategory(cat).Cast<FamilySymbol>().ToList(); }
                        catch { continue; }
                        foreach (var fs in symbols)
                        {
                            string fam = fs.Family?.Name ?? fs.FamilyName;
                            if (present.Contains(fam))
                            {
                                if (familiesBefore.Contains(fam)) outcome.Kept.Add($"{label}: {fam}");
                                continue;
                            }
                            ids.Add(fs.Id);
                        }
                    }
                    return ids;
                }, source);
            }

            // 3 · Plantillas de vista.
            CopyStep(doc, "Preparar proyecto: plantillas de vista", outcome, () =>
            {
                var ids = new List<ElementId>();
                foreach (var v in new FilteredElementCollector(source).OfClass(typeof(View)).Cast<View>().Where(v => v.IsTemplate))
                {
                    if (templatesBefore.Contains(v.Name)) outcome.Kept.Add("Plantilla de vista: " + v.Name);
                    else ids.Add(v.Id);
                }
                return ids;
            }, source);

            // 3b · Válvula de corte, llave de escuadra y bomba de calor para ISO-REV (de la caché de este PC o de la biblioteca).
            using (var t = new Transaction(doc, "Preparar proyecto: válvulas y llaves"))
            {
                Quiet(t);
                t.Start();
                try
                {
                    FamilyLibrary? library = null;
                    try { library = FamilyLibrary.Open(app.VersionNumber, Array.Empty<string>()); } catch { library = null; }
                    var missing = new List<string>();
                    outcome.FittingsLog.AddRange(IsoPartFamilies.EnsureLoaded(doc, library, missing));
                    outcome.Problems.AddRange(missing);
                    t.Commit();
                }
                catch (Exception ex)
                {
                    if (t.HasStarted() && !t.HasEnded()) t.RollBack();
                    outcome.Problems.Add("No se pudieron cargar las válvulas y llaves: " + ex.Message);
                }
            }

            // 3c · Si sigue sin válvula de corte, la válvula de bola de la plantilla alemana de Revit (si está instalada).
            try
            {
                if (IsoPartFamilies.CopyFromTemplates(doc, IsoPartKind.ValvulaCorte) is { } copied)
                {
                    outcome.FittingsLog.Add(copied);
                    outcome.Problems.RemoveAll(p => p.Contains(IsoPartFamilies.Label(IsoPartKind.ValvulaCorte)));
                }
            }
            catch (Exception ex) { outcome.Problems.Add("No se pudo copiar la válvula de la plantilla de Revit: " + ex.Message); }

            // 4 · Uniones de los tipos del proyecto que no las tengan (con lo que ya hay cargado, incluido lo copiado).
            using (var t = new Transaction(doc, "Preparar proyecto: uniones de los tipos"))
            {
                Quiet(t);
                t.Start();
                try
                {
                    var typeIds = new FilteredElementCollector(doc).OfClass(typeof(MEPCurveType)).Cast<MEPCurveType>()
                        .Where(m => m is PipeType or DuctType or CableTrayType or ConduitType)
                        .Where(m => RevitCatalog.MissingFittingsOf(m).Count > 0)
                        .Select(m => m.Id).ToList();
                    if (typeIds.Count > 0) outcome.FittingsLog.AddRange(FittingSetup.Complete(doc, typeIds, null));
                    t.Commit();
                }
                catch (Exception ex)
                {
                    if (t.HasStarted() && !t.HasEnded()) t.RollBack();
                    outcome.Problems.Add("No se pudieron completar las uniones de los tipos: " + ex.Message);
                }
            }

            // Lo añadido, por diferencia con lo que había (incluye lo que vino arrastrado por los tipos).
            foreach (var k in TypeKeys(doc).Except(typesBefore).OrderBy(k => k)) outcome.Added.Add(LabelOf(k));
            foreach (var f in FamilyNames(doc).Except(familiesBefore).OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase))
                outcome.Added.Add("Familia: " + f);
            foreach (var v in ViewTemplateNames(doc).Except(templatesBefore).OrderBy(v => v, StringComparer.CurrentCultureIgnoreCase))
                outcome.Added.Add("Plantilla de vista: " + v);

            group.Assimilate();
            outcome.Done = true;
        }
        catch (Exception ex)
        {
            outcome.Problems.Add("Error inesperado; no se ha cambiado nada: " + ex.Message);
        }
        finally
        {
            try { source?.Close(false); } catch { /* el proyecto temporal se descarta */ }
        }
        return outcome;
    }

    /// <summary>Prepara el proyecto y guarda el informe en %LOCALAPPDATA%\CadMepRevit\preparar_proyecto.txt.</summary>
    public static (Outcome Outcome, string ReportPath) RunWithReport(Document doc)
    {
        System.Windows.Forms.Cursor.Current = System.Windows.Forms.Cursors.WaitCursor;
        Outcome outcome;
        try { outcome = Run(doc); }
        finally { System.Windows.Forms.Cursor.Current = System.Windows.Forms.Cursors.Default; }
        string path = ModelReport.Save(outcome.Format(doc.Title), "preparar_proyecto");
        return (outcome, path);
    }

    /// <summary>
    /// Al empezar un botón de CAD-REV: si al proyecto le falta lo que el botón necesita, ofrece prepararlo. Devuelve
    /// false si el usuario cancela; en <paramref name="note"/>, una línea para el informe del botón (o null).
    /// </summary>
    public static bool OfferBefore(Document doc, ModelScope? scope, out string? note)
    {
        note = null;
        var missing = MissingFor(doc, scope);
        if (missing.Count == 0) return true;
        var td = new Autodesk.Revit.UI.TaskDialog("RevitAutomation")
        {
            MainIcon = Autodesk.Revit.UI.TaskDialogIcon.TaskDialogIconInformation,
            MainInstruction = "Al proyecto le falta lo que necesita este botón.",
            MainContent = "Falta: " + string.Join("; ", missing) + ".\n\n«Preparar proyecto» lo copia de la plantilla «Sistemas» de Revit " +
                          "sin cambiar nada de lo que ya tiene el proyecto (también está en el panel Proyecto, el primero de la pestaña).",
            CommonButtons = Autodesk.Revit.UI.TaskDialogCommonButtons.Cancel,
            DefaultButton = Autodesk.Revit.UI.TaskDialogResult.CommandLink1
        };
        td.AddCommandLink(Autodesk.Revit.UI.TaskDialogCommandLinkId.CommandLink1, "Preparar el proyecto ahora y seguir",
            "Se deshace aparte con Ctrl+Z. El informe queda en preparar_proyecto.txt.");
        td.AddCommandLink(Autodesk.Revit.UI.TaskDialogCommandLinkId.CommandLink2, "Seguir sin preparar",
            "Como hasta ahora: lo que falte se indica en el informe.");
        var answer = td.Show();
        if (answer == Autodesk.Revit.UI.TaskDialogResult.CommandLink2)
        {
            note = "Al proyecto le faltaba: " + string.Join("; ", missing) + ". Se siguió sin «Preparar proyecto».";
            return true;
        }
        if (answer != Autodesk.Revit.UI.TaskDialogResult.CommandLink1) return false;
        var (outcome, path) = RunWithReport(doc);
        note = outcome.Done
            ? $"Proyecto preparado antes de modelar: {outcome.Added.Count} elementos añadidos de la plantilla Sistemas (ver {path})."
            : "No se pudo preparar el proyecto: " + string.Join(" ", outcome.Problems);
        if (!outcome.Done) Ui.Messages.Error("No se pudo preparar el proyecto; se sigue sin prepararlo.", string.Join("\n", outcome.Problems));
        return true;
    }

    /// <summary>Copia un grupo en su propia transacción; si falla en bloque, prueba elemento a elemento.</summary>
    private static void CopyStep(Document doc, string name, Outcome outcome, Func<List<ElementId>> collect, Document source)
    {
        var ids = collect();
        if (ids.Count == 0) return;
        var options = new CopyPasteOptions();
        options.SetDuplicateTypeNamesHandler(new KeepProjectTypes());
        using var t = new Transaction(doc, name);
        Quiet(t);
        t.Start();
        try
        {
            ElementTransformUtils.CopyElements(source, ids, doc, Transform.Identity, options);
            t.Commit();
            return;
        }
        catch
        {
            if (t.HasStarted() && !t.HasEnded()) t.RollBack();
        }
        // En bloque ha fallado: uno a uno, para conservar lo que sí se puede copiar.
        foreach (var id in ids)
        {
            using var one = new Transaction(doc, name);
            Quiet(one);
            one.Start();
            try
            {
                ElementTransformUtils.CopyElements(source, new List<ElementId> { id }, doc, Transform.Identity, options);
                one.Commit();
            }
            catch (Exception ex)
            {
                if (one.HasStarted() && !one.HasEnded()) one.RollBack();
                var e = source.GetElement(id);
                outcome.Problems.Add($"{name.Replace("Preparar proyecto: ", "")}: no se pudo copiar «{e?.Name ?? id.ToString()}» ({ex.Message}).");
            }
        }
    }

    private static void Quiet(Transaction t)
    {
        var o = t.GetFailureHandlingOptions();
        o.SetFailuresPreprocessor(new DismissWarnings());
        t.SetFailureHandlingOptions(o);
    }

    private static string Key(Type cls, string name) => cls.Name + "|" + name;

    private static string LabelOf(string key)
    {
        int bar = key.IndexOf('|');
        string cls = key.Substring(0, bar), name = key.Substring(bar + 1);
        var label = TypeClasses.FirstOrDefault(c => c.Class.Name == cls).Label ?? cls;
        return $"{label}: {name}";
    }

    private static HashSet<string> TypeKeys(Document doc)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (cls, _) in TypeClasses)
            foreach (var e in new FilteredElementCollector(doc).OfClass(cls).WhereElementIsElementType())
                set.Add(Key(cls, e.Name));
        return set;
    }

    private static HashSet<string> FamilyNames(Document doc) =>
        new(new FilteredElementCollector(doc).OfClass(typeof(Family)).Select(f => f.Name), StringComparer.OrdinalIgnoreCase);

    private static HashSet<string> ViewTemplateNames(Document doc) =>
        new(new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().Where(v => v.IsTemplate).Select(v => v.Name),
            StringComparer.OrdinalIgnoreCase);

    /// <summary>Si un tipo copiado ya existe con el mismo nombre, se usa el del proyecto (no se sobrescribe).</summary>
    private sealed class KeepProjectTypes : IDuplicateTypeNamesHandler
    {
        public DuplicateTypeAction OnDuplicateTypeNamesFound(DuplicateTypeNamesHandlerArgs args) => DuplicateTypeAction.UseDestinationTypes;
    }

    /// <summary>Cierra los avisos de Revit al copiar (p. ej. «tipos duplicados»), sin ventanas.</summary>
    private sealed class DismissWarnings : IFailuresPreprocessor
    {
        public FailureProcessingResult PreprocessFailures(FailuresAccessor accessor)
        {
            foreach (var msg in accessor.GetFailureMessages())
                if (msg.GetSeverity() == FailureSeverity.Warning) accessor.DeleteWarning(msg);
            return FailureProcessingResult.Continue;
        }
    }
}
