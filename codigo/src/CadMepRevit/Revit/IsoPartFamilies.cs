using Autodesk.Revit.DB;
using CadMepRevit.Core;

namespace CadMepRevit.Revit;

/// <summary>Piezas de fontanería que ISO-REV coloca además de la tubería.</summary>
public enum IsoPartKind { ValvulaCorte, LlaveEscuadra, BombaCalor }

/// <summary>
/// Familias de Autodesk (u otras) para las piezas de ISO-REV: válvula de corte (de bola o de esfera), llave de escuadra y
/// bomba de calor o termo. La API de Revit no puede descargar familias del catálogo «Cargar familia de Autodesk» de la
/// nube, así que se buscan, por este orden:
/// <list type="number">
/// <item>en el proyecto (cargadas a mano una vez desde Insertar › Cargar familia de Autodesk, o de la plantilla);</item>
/// <item>en la caché local de este PC (<see cref="CacheFolder"/>, fuera del repositorio): cada vez que un proyecto las
/// tiene cargadas se guardan ahí (<see cref="Harvest"/>), así que basta con cargarlas una vez en cualquier proyecto;</item>
/// <item>en la biblioteca de familias instalada (bibliotecas.txt).</item>
/// </list>
/// Se reconocen por las palabras de su nombre, en español o en inglés.
/// </summary>
public static class IsoPartFamilies
{
    public static string CacheFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CadMepRevit", "familias_autodesk");

    public static BuiltInCategory[] Categories(IsoPartKind kind) => kind switch
    {
        IsoPartKind.BombaCalor => new[] { BuiltInCategory.OST_MechanicalEquipment, BuiltInCategory.OST_PlumbingFixtures },
        _ => new[] { BuiltInCategory.OST_PipeAccessory }
    };

    public static string Label(IsoPartKind kind) => kind switch
    {
        IsoPartKind.ValvulaCorte => "válvula de corte",
        IsoPartKind.LlaveEscuadra => "llave de escuadra",
        _ => "bomba de calor"
    };

    /// <summary>Lo que buscar en Insertar › Cargar familia de Autodesk si no hay ninguna.</summary>
    public static string SearchHint(IsoPartKind kind) => kind switch
    {
        IsoPartKind.ValvulaCorte => "«válvula de bola»",
        IsoPartKind.LlaveEscuadra => "«válvula de ángulo» o «llave de escuadra»",
        _ => "«bomba de calor» o «calentador de agua»"
    };

    /// <summary>Puntuación de un nombre de familia o tipo para esa pieza (0 = no vale).</summary>
    public static int Score(IsoPartKind kind, string name)
    {
        string n = PipeNetworks.Normalize(name ?? "");
        bool Has(params string[] w) => w.Any(n.Contains);
        switch (kind)
        {
            case IsoPartKind.ValvulaCorte:
                // También en alemán («Kugelhahn»: válvula de bola; la única válvula de corte de las plantillas de Revit está en
                // la alemana BIM_Gebaudetechnik).
                if (!Has("VALVULA", "VALVE", "LLAVE", "HAHN", "VENTIL")) return 0;
                if (Has("ESCUADRA", "ANGULO", "ANGLE", "RETENCION", "CHECK", "SEGURIDAD", "RELIEF", "REDUCTORA", "REDUCING", "EQUILIBR",
                        "BALANCING", "TERMOSTAT", "THERMOSTAT", "MEZCLA", "MIXING", "VACIADO", "DRAIN", "MARIPOSA", "BUTTERFLY", "3-WEGE", "3 WAY",
                        "3-WAY", "DREIWEGE", "RUCKFLUSS", "SICHERHEIT", "HEIZKORPER", "ENTLUFT", "BELUFT", "REGEL", "ECKVENTIL", "DESCARGA", "FLUSH")) return 0;
                return (Has("BOLA", "ESFERA", "BALL", "KUGEL") ? 6 : 0) + (Has("CORTE", "PASO", "SHUTOFF", "SHUT-OFF", "ISOLAT", "ABSPERR") ? 4 : 0) +
                       (Has("COMPUERTA", "GATE", "SCHIEBER") ? 2 : 0) + 1;
            case IsoPartKind.LlaveEscuadra:
                if (!Has("ESCUADRA", "ANGULO", "ANGLE")) return 0;
                return (Has("VALVULA", "VALVE", "LLAVE", "STOP") ? 5 : 0) + (Has("ESCUADRA") ? 3 : 0) + 1;
            default:
                return (Has("BOMBA DE CALOR", "HEAT PUMP", "AEROTERMIA") ? 6 : 0) + (Has("ACS", "AGUA CALIENTE", "DHW") ? 2 : 0) +
                       (Has("CALENTADOR", "TERMO", "ACUMULADOR", "WATER HEATER", "INTERACUMULADOR") ? 4 : 0);
        }
    }

    /// <summary>
    /// Tipo para esa pieza: del proyecto, de la caché local o de la biblioteca (cargándolo). null si no hay ninguno.
    /// Necesita una transacción abierta (puede cargar una familia).
    /// </summary>
    public static FamilySymbol? Find(Document doc, IsoPartKind kind, FamilyLibrary? library, List<string> log)
    {
        if (BestInProject(doc, kind) is { } own) return own;
        // Caché local de este PC.
        if (Directory.Exists(CacheFolder))
            foreach (var file in Directory.GetFiles(CacheFolder, "*.rfa").OrderByDescending(f => Score(kind, Path.GetFileNameWithoutExtension(f))))
            {
                if (Score(kind, Path.GetFileNameWithoutExtension(file)) <= 0) break;
                if (Load(doc, file, log) is not null && BestInProject(doc, kind) is { } cached)
                {
                    log.Add($"{Label(kind)}: familia «{cached.FamilyName}» cargada de la caché de este PC ({CacheFolder}).");
                    return cached;
                }
            }
        // Biblioteca instalada.
        if (library is not null)
            foreach (var file in library.FindLike(n => Score(kind, n) > 0).OrderByDescending(f => Score(kind, Path.GetFileNameWithoutExtension(f))).Take(6))
            {
                var fam = library.LoadFile(doc, file, log);
                if (fam is null || !Categories(kind).Any(c => fam.FamilyCategory?.Id.Value == (long)c)) continue;
                if (BestInProject(doc, kind) is { } loaded) return loaded;
            }
        return null;
    }

    private static FamilySymbol? BestInProject(Document doc, IsoPartKind kind) =>
        new FilteredElementCollector(doc).OfClass(typeof(FamilySymbol)).WherePasses(new ElementMulticategoryFilter(Categories(kind)))
            .Cast<FamilySymbol>().Select(s => (S: s, Score: Math.Max(Score(kind, s.FamilyName), Score(kind, s.FamilyName + " " + s.Name))))
            .Where(x => x.Score > 0).OrderByDescending(x => x.Score).ThenBy(x => x.S.FamilyName.Length).Select(x => x.S).FirstOrDefault();

    private static Family? Load(Document doc, string file, List<string> log)
    {
        try { return doc.LoadFamily(file, new KeepExisting(), out Family fam) ? fam : null; }
        catch (Exception ex) { log.Add($"No se pudo cargar «{Path.GetFileName(file)}»: {ex.Message}"); return null; }
    }

    private sealed class KeepExisting : IFamilyLoadOptions
    {
        public bool OnFamilyFound(bool familyInUse, out bool overwriteParameterValues) { overwriteParameterValues = false; return true; }
        public bool OnSharedFamilyFound(Family sharedFamily, bool familyInUse, out FamilySource source, out bool overwriteParameterValues)
        {
            source = FamilySource.Family;
            overwriteParameterValues = false;
            return true;
        }
    }

    /// <summary>
    /// Guarda en la caché local las familias del documento que sirven para alguna pieza y aún no están en ella, para
    /// poder cargarlas solas en otros proyectos. Debe llamarse SIN ninguna transacción abierta (abre cada familia).
    /// Devuelve lo guardado, para el informe.
    /// </summary>
    public static List<string> Harvest(Document doc)
    {
        var saved = new List<string>();
        if (doc.IsModifiable || doc.IsReadOnly) return saved;
        var cats = Enum.GetValues(typeof(IsoPartKind)).Cast<IsoPartKind>().SelectMany(Categories).Distinct().Select(c => (long)c).ToHashSet();
        List<Family> families;
        try
        {
            families = new FilteredElementCollector(doc).OfClass(typeof(Family)).Cast<Family>()
                .Where(f => f.IsEditable && !f.IsInPlace && f.FamilyCategory is { } c && cats.Contains(c.Id.Value) &&
                            Enum.GetValues(typeof(IsoPartKind)).Cast<IsoPartKind>().Any(k => Score(k, f.Name) > 0))
                .ToList();
        }
        catch { return saved; }
        foreach (var f in families)
        {
            string file = Path.Combine(CacheFolder, SafeName(f.Name) + ".rfa");
            if (File.Exists(file)) continue;
            Document? family = null;
            try
            {
                Directory.CreateDirectory(CacheFolder);
                family = doc.EditFamily(f);
                family.SaveAs(file, new SaveAsOptions { OverwriteExistingFile = true });
                saved.Add($"Familia «{f.Name}» guardada en la caché de este PC para cargarla sola en otros proyectos ({file}).");
            }
            catch { /* la caché es solo una ayuda */ }
            finally { try { family?.Close(false); } catch { /* ya cerrada */ } }
        }
        return saved;
    }

    private static string SafeName(string name) => string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

    /// <summary>Plantillas de Revit que traen alguna de las piezas (revisadas las 626 instaladas el 04-12-2026: solo esta).</summary>
    private static readonly (string FileName, IsoPartKind Kind)[] TemplatesWithParts = { ("BIM_Gebaudetechnik.rte", IsoPartKind.ValvulaCorte) };

    /// <summary>
    /// Si el proyecto no tiene la pieza ni está en la caché de este PC, la copia de una plantilla de Revit instalada que la
    /// trae (la válvula de bola «Kugelhahn» de la plantilla alemana BIM_Gebaudetechnik, de esta versión o anteriores, en
    /// cualquier unidad). Abre la plantilla sin mostrarla y la cierra sin guardar. Debe llamarse SIN ninguna transacción
    /// abierta en <paramref name="doc"/> (abre la suya). Devuelve una línea para el informe, o null si no ha hecho nada.
    /// </summary>
    public static string? CopyFromTemplates(Document doc, IsoPartKind kind)
    {
        if (doc.IsModifiable || BestInProject(doc, kind) is not null) return null;
        if (Directory.Exists(CacheFolder) && Directory.GetFiles(CacheFolder, "*.rfa").Any(f => Score(kind, Path.GetFileNameWithoutExtension(f)) > 0)) return null;
        var app = doc.Application;
        int year = int.TryParse(app.VersionNumber, out int y) ? y : DateTime.Now.Year;
        var files = new List<string>();
        foreach (var (fileName, partKind) in TemplatesWithParts.Where(t => t.Kind == kind))
            for (int v = year; v >= 2023; v--)
                foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
                {
                    string folder = Path.Combine(drive.RootDirectory.FullName, "ProgramData", "Autodesk", $"RVT {v}", "Templates");
                    try { if (Directory.Exists(folder)) files.AddRange(Directory.GetFiles(folder, fileName, SearchOption.AllDirectories)); }
                    catch { /* carpeta sin permiso */ }
                }
        foreach (var file in files.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            Document? source = null;
            try
            {
                source = app.NewProjectDocument(file);
                var best = new FilteredElementCollector(source).OfClass(typeof(FamilySymbol)).WherePasses(new ElementMulticategoryFilter(Categories(kind)))
                    .Cast<FamilySymbol>().Where(s => Score(kind, s.FamilyName) > 0).OrderByDescending(s => Score(kind, s.FamilyName)).FirstOrDefault();
                if (best?.Family is not { } family) continue;
                var ids = family.GetFamilySymbolIds().ToList();
                using var t = new Transaction(doc, $"RevitAutomation: {Label(kind)} de la plantilla de Revit");
                t.Start();
                ElementTransformUtils.CopyElements(source, ids, doc, Transform.Identity, new CopyPasteOptions());
                t.Commit();
                return $"{Label(kind)}: familia «{family.Name}» ({ids.Count} tipos) copiada de la plantilla de Revit «{file}» (contenido de Autodesk " +
                       "ya instalado en este PC; el nombre es alemán: «Kugelhahn» = válvula de bola). El diámetro se ajusta al del tubo.";
            }
            catch { /* esa plantilla no se ha podido abrir: la siguiente */ }
            finally { try { source?.Close(false); } catch { /* descartada */ } }
        }
        return null;
    }

    /// <summary>
    /// Para «Preparar proyecto»: carga en el proyecto la válvula de corte, la llave de escuadra y la bomba de calor si no
    /// las tiene y están en la caché o en la biblioteca. Necesita una transacción abierta. Devuelve líneas para el informe
    /// y, en <paramref name="missing"/>, lo que no se ha encontrado en ningún sitio.
    /// </summary>
    public static List<string> EnsureLoaded(Document doc, FamilyLibrary? library, List<string> missing)
    {
        var log = new List<string>();
        foreach (IsoPartKind kind in Enum.GetValues(typeof(IsoPartKind)))
        {
            bool had = BestInProject(doc, kind) is not null;
            var symbol = Find(doc, kind, library, log);
            if (symbol is null)
                missing.Add($"No hay ninguna familia de {Label(kind)} en el proyecto, en la caché de este PC ni en la biblioteca. Cárguela una vez " +
                            $"desde Insertar › Cargar familia de Autodesk (busque {SearchHint(kind)}): RevitAutomation la guarda en {CacheFolder} " +
                            "y la próxima vez la carga sola.");
            else log.Add($"{Label(kind)}: «{symbol.FamilyName} : {symbol.Name}»{(had ? " (ya estaba en el proyecto)" : " (cargada)")}.");
        }
        return log;
    }
}
