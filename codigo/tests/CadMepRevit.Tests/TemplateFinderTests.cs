using System.Text;
using CadMepRevit.Core;

/// <summary>
/// «Preparar proyecto» encuentra la plantilla Sistemas esté donde esté: en otra unidad, en una carpeta configurada en
/// Revit (red, oficina), de una versión anterior, la recordada o con una búsqueda por las unidades. Todo con carpetas
/// falsas dentro de la carpeta de pruebas (nunca toca las del equipo).
/// </summary>
public static class TemplateFinderTests
{
    public static void Run(Action<bool, string> check, string folder)
    {
        Console.WriteLine("2y) Plantilla Sistemas: búsqueda en cualquier unidad o carpeta");
        string root = Path.Combine(folder, "plantillas_" + Guid.NewGuid().ToString("N").Substring(0, 6));
        string Make(params string[] parts)
        {
            string file = Path.Combine(new[] { root }.Concat(parts).ToArray());
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "plantilla de prueba");
            return file;
        }
        string Drive(string name) { var d = Path.Combine(root, name) + Path.DirectorySeparatorChar; Directory.CreateDirectory(d); return d; }
        try
        {
            string c = Drive("C"), d = Drive("D"), e = Drive("E");
            string appData = Path.Combine(root, "AppData");
            Directory.CreateDirectory(appData);
            TemplateFinder.Result Find(IReadOnlyList<string> drives, string memory = "") => TemplateFinder.Find(new TemplateFinder.Inputs
            {
                Year = 2024, AppData = appData, Drives = drives, MemoryFile = memory, ScanBudget = TimeSpan.FromSeconds(10)
            });

            // 1 · Revit instalado en D: (C: sin plantillas).
            string onD = Make("D", "ProgramData", "Autodesk", "RVT 2024", "Templates", "Spanish", "Systems-DefaultESPESP.rte");
            Make("D", "ProgramData", "Autodesk", "RVT 2024", "Templates", "English", "Systems-Default_Metric.rte");
            Make("D", "ProgramData", "Autodesk", "RVT 2024", "Templates", "Spanish", "DefaultESPESP.rte");
            var r = Find(new[] { c, d });
            check(r.Candidates.FirstOrDefault() == onD, $"Plantilla en D: (no en C:): la encuentra, y la española antes que la métrica ({r.Candidates.FirstOrDefault()})");

            // 2 · Carpeta de la oficina configurada en Revit (Revit.ini en UTF-16): va primero.
            string office = Make("Red", "Oficina", "Plantillas Revit", "Plantilla de sistemas.rte");
            string iniFolder = Path.Combine(appData, "Autodesk", "Revit", "Autodesk Revit 2024");
            Directory.CreateDirectory(iniFolder);
            File.WriteAllText(Path.Combine(iniFolder, "Revit.ini"),
                $"[DirectoriesESP]\r\nDefaultTemplate=Plantilla arquitectónica={Path.Combine(root, "Red", "Oficina", "Plantillas Revit", "Arquitectura.rte")}, Sistemas={office}\r\n",
                Encoding.Unicode);
            r = Find(new[] { c, d });
            check(r.Candidates.FirstOrDefault() == office && r.Candidates.Contains(onD),
                $"Plantilla de la oficina configurada en Revit (en red): va la primera; la de D: queda de reserva ({r.Candidates.FirstOrDefault()})");

            // 3 · La recordada (la que eligió el usuario) va siempre primero.
            string chosen = Make("E", "Mis plantillas", "Systems-DefaultESPESP.rte");
            string memory = Path.Combine(root, "AppData", "CadMepRevit", "plantilla_sistemas_2024.txt");
            TemplateFinder.Remember(memory, chosen);
            r = Find(new[] { c, d }, memory);
            check(r.Candidates.FirstOrDefault() == chosen, "La plantilla elegida a mano se recuerda y es la primera la próxima vez");
            File.Delete(memory);
            File.Delete(Path.Combine(iniFolder, "Revit.ini"));

            // 4 · Solo de versiones anteriores (2023) y posteriores (2027): la anterior sí, la posterior nunca (no se abre).
            Directory.Delete(Path.Combine(d, "ProgramData"), true);
            string older = Make("D", "ProgramData", "Autodesk", "RVT 2023", "Templates", "Spanish", "Systems-DefaultESPESP.rte");
            string newer = Make("C", "ProgramData", "Autodesk", "RVT 2027", "Templates", "Spanish", "Systems-DefaultESPESP.rte");
            r = Find(new[] { c, d });
            check(r.Candidates.Contains(older) && !r.Candidates.Contains(newer),
                "Sin plantilla de su versión: usa la de una versión anterior (2023) y nunca la de una posterior (2027)");

            // 5 · En una carpeta cualquiera de otra unidad (contenido de Revit instalado fuera de su sitio): la búsqueda la encuentra.
            Directory.Delete(Path.Combine(d, "ProgramData"), true);
            Directory.Delete(Path.Combine(c, "ProgramData"), true);
            string scattered = Make("E", "Programas", "Autodesk", "Revit 2024 Contenido", "Plantillas", "Spanish", "Systems-DefaultESPESP.rte");
            r = Find(new[] { c, e });
            check(r.Candidates.Contains(scattered), $"Plantilla en una carpeta no estándar de otra unidad: la búsqueda por las unidades la encuentra ({r.Candidates.Count})");

            // 6 · Ninguna: lista vacía y dice dónde ha mirado (para el mensaje).
            r = Find(new[] { c });
            check(r.Candidates.Count == 0 && r.Searched.Count > 0, $"Sin ninguna plantilla: no inventa nada y dice dónde ha buscado ({r.Searched.Count} sitios)");
        }
        finally
        {
            try { Directory.Delete(root, true); } catch (Exception) { /* carpeta de pruebas */ }
        }
    }
}
