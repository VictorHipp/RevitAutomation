using System.Text;
using System.Text.RegularExpressions;

namespace CadMepRevit.Core;

/// <summary>
/// Busca la plantilla «Sistemas» de Revit (Systems-Default*.rte) esté donde esté, para «Preparar proyecto». Sin Revit:
/// se prueba fuera con CadMepRevit.Tests. Orden (el primero que exista y se abra es el que vale):
/// <list type="number">
/// <item>La que se usó o eligió la última vez en esta versión de Revit (se recuerda en %APPDATA%\CadMepRevit).</item>
/// <item>Las plantillas configuradas en Revit (Opciones › Ubicaciones de archivos, guardadas en su Revit.ini) y la
/// plantilla por defecto de Revit: así se encuentran en D:, en red o en una carpeta de la oficina.</item>
/// <item>La carpeta estándar de cada unidad: &lt;unidad&gt;:\ProgramData\Autodesk\RVT &lt;año&gt;\Templates.</item>
/// <item>Las de versiones anteriores de Revit (Revit las actualiza al abrirlas; nunca una posterior, que no se abre).</item>
/// <item>Una búsqueda acotada por las unidades (carpetas Autodesk, Revit, plantillas…), con límite de tiempo.</item>
/// </list>
/// </summary>
public static class TemplateFinder
{
    /// <summary>Nombre de una plantilla de sistemas en cualquier idioma (Systems-DefaultESPESP.rte, «Plantilla de sistemas.rte»…).</summary>
    private static readonly Regex SystemsName = new(@"(?i)(systems|sistemas|sistemi|syst[eè]me|systeme|systemy)[^\\/]*\.rte$");
    private static readonly Regex RtePath = new(@"(?i)(?:[A-Z]:\\|\\\\)[^=,;""<>|*?\r\n]*?\.rte");
    private static readonly Regex YearInPath = new(@"(?i)RVT\s*(\d{4})");
    private static readonly string[] SkipFolders = { "Windows", "$Recycle.Bin", "System Volume Information", "Recovery", "PerfLogs", "AppData", "node_modules", ".git" };

    /// <summary>Dónde buscar (todo inyectable para las pruebas).</summary>
    public sealed class Inputs
    {
        public int Year { get; init; }
        /// <summary>%APPDATA% (Revit.ini está en Autodesk\Revit\Autodesk Revit &lt;año&gt;).</summary>
        public string AppData { get; init; } = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        /// <summary>Unidades donde buscar la carpeta estándar y hacer la búsqueda acotada (C:\, D:\…).</summary>
        public IReadOnlyList<string> Drives { get; init; } = FixedDrives();
        /// <summary>Archivo donde se recuerda la plantilla de cada versión.</summary>
        public string MemoryFile { get; init; } = "";
        /// <summary>Plantilla por defecto que dice Revit (si la API la da).</summary>
        public string? RevitDefaultTemplate { get; init; }
        /// <summary>Tiempo máximo de la búsqueda acotada por las unidades.</summary>
        public TimeSpan ScanBudget { get; init; } = TimeSpan.FromSeconds(6);
        /// <summary>Profundidad máxima de la búsqueda acotada.</summary>
        public int ScanDepth { get; init; } = 6;
    }

    /// <summary>Resultado: candidatas en orden y dónde se ha mirado (para el informe si no hay ninguna).</summary>
    public sealed class Result
    {
        public List<string> Candidates { get; } = new();
        public List<string> Searched { get; } = new();
    }

    public static string MemoryFileFor(int year) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CadMepRevit", $"plantilla_sistemas_{year}.txt");

    public static Result Find(Inputs input)
    {
        var result = new Result();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var roots = new List<string>();
        void Add(string? file)
        {
            if (string.IsNullOrWhiteSpace(file)) return;
            try
            {
                file = Path.GetFullPath(file!.Trim().Trim('"'));
                if (!File.Exists(file) || !SystemsName.IsMatch(Path.GetFileName(file)) || TooNew(file, input.Year)) return;
                if (seen.Add(file)) result.Candidates.Add(file);
            }
            catch (Exception) { /* ruta no válida: se ignora */ }
        }
        void AddFolder(string? folder, string why)
        {
            if (string.IsNullOrWhiteSpace(folder)) return;
            try
            {
                if (!Directory.Exists(folder) || TooNew(folder!, input.Year)) return;
                result.Searched.Add($"{folder} ({why})");
                foreach (var f in Ranked(SafeFiles(folder!, "*.rte", 4))) Add(f);
            }
            catch (Exception) { /* sin permiso: se sigue */ }
        }

        // 1 · La de la última vez.
        if (input.MemoryFile.Length > 0 && File.Exists(input.MemoryFile))
        {
            try { Add(File.ReadAllText(input.MemoryFile, Encoding.UTF8)); } catch (Exception) { /* archivo de memoria dañado */ }
            result.Searched.Add($"{input.MemoryFile} (la de la última vez)");
        }

        // 2 · Configuración de Revit de esta versión y de las anteriores, y su plantilla por defecto.
        foreach (int year in Enumerable.Range(0, 7).Select(i => input.Year - i))
        {
            foreach (var (file, folder) in FromRevitIni(input.AppData, year, result.Searched))
            {
                Add(file);
                if (folder is not null && !roots.Contains(folder, StringComparer.OrdinalIgnoreCase)) roots.Add(folder);
            }
            if (year == input.Year && input.RevitDefaultTemplate is { Length: > 0 } def)
            {
                Add(def);
                var folder = TemplatesRoot(def);
                if (folder is not null && !roots.Contains(folder, StringComparer.OrdinalIgnoreCase)) roots.Insert(0, folder);
            }
            // Carpetas de plantillas que usa Revit (en cualquier unidad o red): su plantilla de sistemas.
            foreach (var root in roots.ToList()) AddFolder(root, $"carpeta de plantillas de Revit");
            roots.Clear();
            // 3 · Carpeta estándar en cada unidad.
            foreach (var drive in input.Drives)
                AddFolder(Path.Combine(drive, "ProgramData", "Autodesk", "RVT " + year, "Templates"), "carpeta estándar");
            if (year == input.Year && result.Candidates.Count > 0) break;   // ya hay de esta versión: no hace falta mirar las anteriores
        }

        // 5 · Búsqueda acotada por las unidades, si aún no hay ninguna.
        if (result.Candidates.Count == 0)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var drive in input.Drives)
            {
                result.Searched.Add($"{drive} (búsqueda por carpetas de Autodesk, Revit y plantillas)");
                foreach (var f in Ranked(Scan(drive, input.ScanDepth, clock, input.ScanBudget))) Add(f);
                if (clock.Elapsed > input.ScanBudget) { result.Searched.Add("(búsqueda cortada por tiempo)"); break; }
            }
        }

        // Orden final: la recordada primero; después las de esta versión antes que las anteriores; en cada una, español y métrica.
        string? remembered = null;
        try { if (input.MemoryFile.Length > 0 && File.Exists(input.MemoryFile)) remembered = Path.GetFullPath(File.ReadAllText(input.MemoryFile, Encoding.UTF8).Trim()); }
        catch (Exception) { /* sin memoria */ }
        var ordered = result.Candidates
            .Select((f, i) => (File: f, Index: i))
            .OrderBy(x => string.Equals(x.File, remembered, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(x => YearOf(x.File) is int y ? input.Year - y : 0)
            .ThenBy(x => LanguageRank(x.File))
            .ThenBy(x => x.Index)
            .Select(x => x.File).ToList();
        result.Candidates.Clear();
        result.Candidates.AddRange(ordered);
        return result;
    }

    /// <summary>Recuerda la plantilla que ha funcionado (o que eligió el usuario) para esta versión.</summary>
    public static void Remember(string memoryFile, string template)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(memoryFile)!);
            File.WriteAllText(memoryFile, template, new UTF8Encoding(false));
        }
        catch (Exception) { /* no se puede recordar: no pasa nada */ }
    }

    /// <summary>Plantillas (.rte) que nombra el Revit.ini de esa versión y la carpeta «Templates» de cada una.</summary>
    internal static IEnumerable<(string? File, string? Folder)> FromRevitIni(string appData, int year, List<string> searched)
    {
        string ini = Path.Combine(appData, "Autodesk", "Revit", "Autodesk Revit " + year, "Revit.ini");
        if (!File.Exists(ini)) yield break;
        searched.Add($"{ini} (plantillas configuradas en Revit {year})");
        string text;
        try { text = ReadIni(ini); } catch (Exception) { yield break; }
        foreach (Match m in RtePath.Matches(text))
            yield return (m.Value, TemplatesRoot(m.Value));
        foreach (Match m in Regex.Matches(text, @"(?im)^\s*\w*TemplatePath\s*=\s*(.+?)\s*$"))
            yield return (null, m.Groups[1].Value.Trim().Trim('"'));
    }

    /// <summary>Revit.ini suele estar en UTF-16; si no, en UTF-8.</summary>
    private static string ReadIni(string path)
    {
        var bytes = File.ReadAllBytes(path);
        bool utf16 = bytes.Length > 1 && (bytes[0] == 0xFF && bytes[1] == 0xFE || bytes.Length > 3 && bytes[1] == 0 && bytes[3] == 0);
        return utf16 ? Encoding.Unicode.GetString(bytes) : Encoding.UTF8.GetString(bytes);
    }

    /// <summary>La carpeta «Templates» de una plantilla (…\Templates\Spanish\x.rte → …\Templates); si no, su carpeta.</summary>
    internal static string? TemplatesRoot(string file)
    {
        try
        {
            var dir = Path.GetDirectoryName(file);
            if (dir is null) return null;
            var parent = Directory.GetParent(dir);
            return parent is not null && parent.Name.Equals("Templates", StringComparison.OrdinalIgnoreCase) ? parent.FullName : dir;
        }
        catch (Exception) { return null; }
    }

    /// <summary>Las de sistemas primero en español, luego métricas o en inglés, luego el resto.</summary>
    private static IEnumerable<string> Ranked(IEnumerable<string> files) => files
        .Where(f => SystemsName.IsMatch(Path.GetFileName(f)))
        .OrderBy(LanguageRank)
        .ThenBy(f => f, StringComparer.OrdinalIgnoreCase);

    /// <summary>0 = en español (o de la oficina, «…sistemas…»), 1 = métrica o inglés, 2 = otros idiomas.</summary>
    internal static int LanguageRank(string file) =>
        Regex.IsMatch(file, "(?i)spanish|espa[nñ]ol|ESPESP|sistemas") ? 0 : Regex.IsMatch(file, "(?i)metric|english|ENU|GBR") ? 1 : 2;

    private static int? YearOf(string path) => YearInPath.Match(path) is { Success: true } m ? int.Parse(m.Groups[1].Value) : null;

    /// <summary>Una plantilla de una versión posterior de Revit no se puede abrir.</summary>
    private static bool TooNew(string path, int year) => YearOf(path) is int y && y > year;

    private static IEnumerable<string> SafeFiles(string folder, string pattern, int depth)
    {
        var pending = new Queue<(string Dir, int Depth)>();
        pending.Enqueue((folder, 0));
        while (pending.Count > 0)
        {
            var (dir, d) = pending.Dequeue();
            string[] files = Array.Empty<string>(), dirs = Array.Empty<string>();
            try { files = Directory.GetFiles(dir, pattern); } catch (Exception) { /* sin permiso */ }
            foreach (var f in files) yield return f;
            if (d >= depth) continue;
            try { dirs = Directory.GetDirectories(dir); } catch (Exception) { /* sin permiso */ }
            foreach (var sub in dirs) pending.Enqueue((sub, d + 1));
        }
    }

    /// <summary>
    /// Búsqueda acotada: por cada unidad, solo las ramas que pueden tener plantillas de Revit (carpetas con Autodesk,
    /// Revit, RVT, plantilla o template en el nombre, y lo que haya dentro), hasta <paramref name="depth"/> niveles y
    /// con límite de tiempo.
    /// </summary>
    private static IEnumerable<string> Scan(string drive, int depth, System.Diagnostics.Stopwatch clock, TimeSpan budget)
    {
        var pending = new Queue<(string Dir, int Depth, bool Inside)>();
        pending.Enqueue((drive, 0, false));
        var promising = new Regex("(?i)autodesk|revit|rvt|plantilla|template|bim|programdata|program files");
        while (pending.Count > 0 && clock.Elapsed < budget)
        {
            var (dir, d, inside) = pending.Dequeue();
            if (inside)
            {
                string[] files = Array.Empty<string>();
                try { files = Directory.GetFiles(dir, "*.rte"); } catch (Exception) { /* sin permiso */ }
                foreach (var f in files) yield return f;
            }
            if (d >= depth) continue;
            string[] dirs = Array.Empty<string>();
            try { dirs = Directory.GetDirectories(dir); } catch (Exception) { /* sin permiso */ }
            foreach (var sub in dirs)
            {
                string name = Path.GetFileName(sub);
                if (SkipFolders.Any(s => name.Equals(s, StringComparison.OrdinalIgnoreCase))) continue;
                bool next = inside || promising.IsMatch(name);
                if (next || d == 0) pending.Enqueue((sub, d + 1, next));
            }
        }
    }

    private static List<string> FixedDrives()
    {
        try
        {
            return DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => d.RootDirectory.FullName).ToList();
        }
        catch (Exception) { return new List<string> { "C:\\" }; }
    }
}
