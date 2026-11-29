using ACadSharp;
using ACadSharp.IO;
using ACadSharp.Tables;
using CadMepRevit.Core;
using static DoubleLineDrawing;

/// <summary>
/// Plano sintético de BANDEJAS a doble línea (curvas a inglete y con arcos, tes, cruces, reducciones concéntrica y
/// excéntrica, cambio solo de alto, giros de 45° y 135°) y de TUBOS ELÉCTRICOS a una línea (codo, te, cruz, reducción),
/// como en los planos de electricidad. Rótulos «300x60» y «Ø25» en una capa común de textos. Escribe
/// «bandejas_dificiles.dxf» (copia en ejemplos/bandejas para probarlo dentro de Revit con el botón Bandejas).
/// Coordenadas en mm; cada caso en su columna de 6 m.
/// </summary>
public static class TrayCaseTests
{
    private const string Tray = "ELEC_BANDEJA";
    private const string Conduit = "ELEC_TUBO_ELEC";
    private const string Notes = "ELEC_TEXTOS";

    public static string Write(string folder)
    {
        Directory.CreateDirectory(folder);
        var doc = new CadDocument();
        doc.Header.InsUnits = ACadSharp.Types.Units.UnitsType.Millimeters;
        var tray = new Layer(Tray); var conduit = new Layer(Conduit); var notes = new Layer(Notes);
        doc.Layers.Add(tray); doc.Layers.Add(conduit); doc.Layers.Add(notes);
        void L(string text, double x, double y) => Label(doc, notes, text, x, y, 100);
        void T(params Node[] nodes) => DoubleLineDrawing.Run(doc, tray, nodes);
        void C((double X, double Y) a, (double X, double Y) b) => Line(doc, conduit, a, b);
        double Sin(double deg) => Math.Sin(deg * Math.PI / 180);
        double Cos(double deg) => Math.Cos(deg * Math.PI / 180);

        // B1) Codo de 90° a inglete, 300x60.
        T(new(0, 0, 300), new(0, 3000, 300), new(3000, 3000, 300)); L("300x60", 250, 1500);
        // B2) Curva de 90° dibujada con dos arcos (radio 450 en el eje), 300x60.
        CurvedElbow(doc, tray, 6000, 0, 3000, 9000, 300, 450); L("300x60", 6250, 1500);
        // B3) Te: principal 400x60 y derivación 200x60 a la derecha.
        T(new(12000, 0, 400), new(12000, 6000, 400)); T(new(12200, 3000, 200), new(14500, 3000, 200));
        L("400x60", 11300, 1500); L("200x60", 13300, 3200);
        // B4) Cruz: principal 300x60 y dos derivaciones 200x60.
        T(new(18000, 0, 300), new(18000, 6000, 300)); T(new(18150, 3000, 200), new(20500, 3000, 200)); T(new(17850, 3000, 200), new(16800, 3000, 200));
        L("300x60", 18250, 1500); L("200x60", 19300, 3200); L("200x60", 17000, 3200);
        // B5) Reducción concéntrica 400x60 → 200x60 (trapecio de 300 mm).
        T(new(24000, 0, 400), new(24000, 3000, 400, 200), new(24000, 3300, 200), new(24000, 6300, 200));
        L("400x60", 24300, 1500); L("200x60", 24200, 4800);
        // B6) Reducción EXCÉNTRICA 400x60 → 200x60 (lado izquierdo recto): el eje se desplaza 100 mm.
        T(new(30000, 0, 400), new(30000, 3000, 400, 200), new(29900, 3300, 200), new(29900, 6300, 200));
        L("400x60", 30300, 1500); L("200x60", 30100, 4800);
        // B7) Cambio solo de alto: 300x60 → 300x100 (mismo ancho en planta; lo dicen los rótulos).
        T(new(36000, 0, 300), new(36000, 3000, 300)); T(new(36000, 3000, 300), new(36000, 6000, 300));
        L("300x60", 36250, 1500); L("300x100", 36250, 4500);
        // B8) Codo de 45°.
        T(new(42000, 0, 300), new(42000, 3000, 300), new(42000 + 3000 * Sin(45), 3000 + 3000 * Cos(45), 300)); L("300x60", 42250, 1500);
        // B9) Giro de 135°.
        T(new(48000, 0, 300), new(48000, 3000, 300), new(48000 + 3000 * Sin(135), 3000 + 3000 * Cos(135), 300)); L("300x60", 48250, 1500);
        // B10) Codo con cambio de ancho en la esquina: 400x60 → 300x60.
        T(new(54000, 0, 400), new(54000, 3000, 300), new(57000, 3000, 300)); L("400x60", 54300, 1500); L("300x60", 55500, 3200);

        // Tubos eléctricos a una línea (su eje), rótulos «Ø…».
        // C1) Codo de 90°.
        C((60000, 0), (60000, 3000)); C((60000, 3000), (62500, 3000)); L("Ø25", 60100, 1500);
        // C2) Te.
        C((64000, 0), (64000, 3000)); C((64000, 3000), (64000, 6000)); C((64000, 3000), (65000, 3000)); L("Ø25", 64100, 1500);
        // C3) Cruz.
        C((68000, 0), (68000, 3000)); C((68000, 3000), (68000, 6000)); C((68000, 3000), (69500, 3000)); C((68000, 3000), (67200, 3000));
        L("Ø25", 68100, 1500);
        // C4) Cambio de diámetro en línea: Ø32 → Ø25.
        C((72000, 0), (72000, 3000)); C((72000, 3000), (72000, 6000)); L("Ø32", 72100, 1500); L("Ø25", 72100, 4500);
        // C5) Codo de 45°.
        C((76000, 0), (76000, 3000)); C((76000, 3000), (76000 + 2500 * Sin(45), 3000 + 2500 * Cos(45))); L("Ø25", 76100, 1500);

        string path = Path.Combine(folder, "bandejas_dificiles.dxf");
        DxfWriter.Write(path, doc, false);
        return path;
    }

    public static void Run(Action<bool, string> check, string folder)
    {
        Console.WriteLine("2w) Bandejas difíciles (plano sintético bandejas_dificiles.dxf)");
        var drawing = CadReader.Read(Write(folder));
        check(drawing.Segments.Count(s => s.Layer == Tray) >= 40 && drawing.Segments.Count(s => s.Layer == Conduit) == 13,
            $"Bandejas difíciles: plano escrito ({drawing.Segments.Count} líneas y cuerdas)");
    }
}
