using ACadSharp;
using ACadSharp.Entities;
using ACadSharp.IO;
using ACadSharp.Tables;
using CadMepRevit.Core;
using CSMath;

/// <summary>
/// Plano de TUBERÍAS FRIGORÍFICAS como los que exportan los programas de climatización VRF: cada línea es el par de tubos
/// (líquido y gas) con un rótulo «3/8:5/8» en pulgadas y su línea de referencia en una capa «…_INDEX», unidades
/// exteriores («…_ODU_…») y huecos de montante. Como el plano real que lo destapó: dibujado en METROS aunque la cabecera
/// diga milímetros y pegado entero como bloque «A$C…». Escribe «frigorificas_pegadas.dxf» (copia en
/// ejemplos/pegado_como_bloque para probarlo en Revit con el botón Tuberías).
/// </summary>
public static class RefrigerantCaseTests
{
    private const string Pipe = "LATS_PIPE_REFRIGERANT";
    private const string Index = "LATS_PIPE_REFRIGERANT_INDEX";

    public static string Write(string folder)
    {
        Directory.CreateDirectory(folder);
        var doc = new CadDocument();
        doc.Header.InsUnits = ACadSharp.Types.Units.UnitsType.Millimeters; // y dibujado en metros, como el real
        var pipe = new Layer(Pipe); var index = new Layer(Index); var odu = new Layer("LATS_EQ_ODU");
        var hole = new Layer("LATS_EQ_RISERHOLE"); var grid = new Layer("S-GRID");
        foreach (var l in new[] { pipe, index, odu, hole, grid }) doc.Layers.Add(l);
        var pasted = new BlockRecord("A$C0f1e2d3c");
        void Add(Entity e) => pasted.Entities.Add(e);
        static LwPolyline Poly(Layer layer, params (double X, double Y)[] pts)
        {
            var p = new LwPolyline { Layer = layer };
            foreach (var (x, y) in pts) p.Vertices.Add(new LwPolyline.Vertex(new XY(x, y)));
            return p;
        }
        var unit = new BlockRecord("LATS_ODU_A");
        unit.Entities.Add(new LwPolyline { IsClosed = true, Vertices = { new(new XY(-0.5, -0.4)), new(new XY(0.5, -0.4)), new(new XY(0.5, 0.4)), new(new XY(-0.5, 0.4)) } });
        unit.Entities.Add(new Circle { Center = new XYZ(0, 0, 0), Radius = 0.3 });
        doc.BlockRecords.Add(unit);
        var riser = new BlockRecord("LATS_RISER_HOLE");
        riser.Entities.Add(new Circle { Center = new XYZ(0, 0, 0), Radius = 0.15 });
        doc.BlockRecords.Add(riser);

        // Rótulo con su línea de referencia: del final del texto (0,1 m de alto) a un punto del tubo.
        void Label(string text, double x, double y, (double X, double Y) onPipe)
        {
            Add(new TextEntity { Value = text, InsertPoint = new XYZ(x, y, 0), Height = 0.1, Layer = index });
            double end = x + 0.1 * CadReader.CharWidthFactor * text.Length + 0.03;
            Add(Poly(index, (end, y + 0.05), (end + 0.15, y + 0.05), onPipe));
        }
        // F1) Par 3/8:5/8 con un codo. F2) Trío 1/2:3/4:7/8 con dos codos. F3) Par 1/4:1/2 recto.
        Add(Poly(pipe, (2, 10), (2, 6), (8, 6))); Label("3/8:5/8", 3.0, 6.3, (3.9, 6.0));
        Add(Poly(pipe, (12, 10), (12, 6), (18, 6), (18, 4))); Label("1/2:3/4:7/8", 13.0, 6.3, (14.4, 6.0));
        Add(Poly(pipe, (22, 10), (22, 6))); Label("1/4:1/2", 22.2, 8.0, (22.0, 7.6));
        foreach (var (x, y) in new[] { (8.5, 6.0), (18.0, 3.5), (22.0, 5.5) }) Add(new Insert(unit) { InsertPoint = new XYZ(x, y, 0), Layer = odu });
        foreach (var x in new[] { 2.0, 12.0, 22.0 }) Add(new Insert(riser) { InsertPoint = new XYZ(x, 10, 0), Layer = hole });
        for (int i = 0; i < 6; i++) Add(new Line(new XYZ(i * 5, -2, 0), new XYZ(i * 5, 12, 0)) { Layer = grid });
        doc.BlockRecords.Add(pasted);
        doc.Entities.Add(new Insert(pasted) { InsertPoint = new XYZ(0, 0, 0) });
        string path = Path.Combine(folder, "frigorificas_pegadas.dxf");
        DxfWriter.Write(path, doc, false);
        return path;
    }

    public static void Run(Action<bool, string> check, string folder)
    {
        Console.WriteLine("2z) Tuberías frigoríficas (rótulos «3/8:5/8», capa INDEX, unidades exteriores), pegadas como bloque");
        // Rótulos de tubería frigorífica: diámetro exterior del tubo mayor (gas), en mm.
        static bool Near(double? a, double b) => a is double v && Math.Abs(v - b) < 0.02;
        check(Near(SizeAnnotations.ParseLabel("3/8:5/8")?.ValueMm, 15.88) && Near(SizeAnnotations.ParseLabel("1/2:3/4:7/8")?.ValueMm, 22.23) &&
              Near(SizeAnnotations.ParseLabel("Ø1/4\":Ø1/2\"")?.ValueMm, 12.70) && Near(SizeAnnotations.ParseLabel("1 1/8:1 3/8")?.ValueMm, 34.93),
            "Frigoríficas: «3/8:5/8» → Ø15,88; «1/2:3/4:7/8» → Ø22,23; «Ø1/4\":Ø1/2\"» → Ø12,7; «1 1/8:1 3/8» → Ø34,93 (el tubo mayor)");
        check(SizeAnnotations.ParseLabel("1:50") is null && SizeAnnotations.ParseLabel("E 1:100") is null && SizeAnnotations.ParseLabel("1/50") is null &&
              SizeAnnotations.ParseLabel("12:30") is null && SizeAnnotations.ParseLabel("3/8") is null,
            "Frigoríficas: escalas («1:50», «E 1:100», «1/50»), horas y una fracción sola no son rótulos de medida");
        check(SizeAnnotations.ParseLabel("Ø1/2\"")?.ValueMm == 15 && SizeAnnotations.ParseLabel("DN50")?.ValueMm == 50,
            "Frigoríficas: los rótulos de siempre («Ø1/2\"» → DN15, «DN50») no cambian");
        check(MepKinds.Suggest(Index) == MepKind.NoImportar && MepKinds.Suggest(Pipe) == MepKind.Tuberia &&
              MepKinds.Suggest("P-PIPE-IDX") == MepKind.NoImportar && MepKinds.Suggest("AF_LABELS") == MepKind.NoImportar,
            $"Frigoríficas: la capa de rótulos «…_INDEX» no es tubería ({MepKinds.Suggest(Index)}); la de tubería sí ({MepKinds.Suggest(Pipe)})");
        check(BlockNames.Role("LATS_ODU_A", "LATS_EQ_ODU") == BlockRole.Equipo && BlockNames.Role("UNIDAD EXTERIOR 14kW", "0") == BlockRole.Equipo &&
              ModelScopes.Includes(ModelScope.Tuberias, BlockRole.Equipo, "LATS_ODU_A") && !ModelScopes.Includes(ModelScope.Conductos, BlockRole.Equipo, "LATS_ODU_A") &&
              BlockElevations.For(BlockRole.Equipo, "LATS_ODU_A") == (0, true) && BlockNames.Role("PRODUCTO_X", "0") == BlockRole.Otro,
            "Frigoríficas: la unidad exterior («…_ODU_…», «UNIDAD EXTERIOR») es un equipo de Tuberías, apoyado en el suelo (cota 0, supuesta)");

        var d = CadReader.Read(Write(folder));
        LayerPlanning.FixImplausibleUnits(d);
        double k = DrawingUnits.ToMillimeters(d.HeaderUnit ?? DrawingUnit.Milimetros);
        check(d.PastedBlocks.Count == 1 && d.Segments.Count(s => s.Layer == Pipe) == 6,
            $"Frigoríficas: el plano pegado como bloque se lee ({d.Segments.Count(s => s.Layer == Pipe)} tramos de tubería frigorífica)");
        check(d.UnitCorrection.Length > 0 && Math.Abs(k - 1000) < 1e-9,
            $"Frigoríficas: dibujado en metros con la cabecera en mm → se lee en metros (1 unidad = {k:0} mm). {d.UnitCorrection}");
        var labels = d.Texts.Where(t => t.Layer == Index).ToList();
        bool Anchored(string text, double x, double y) => labels.Any(t => t.Value == text && t.Anchor is P3 a && Math.Abs(a.X - x) < 1e-6 && Math.Abs(a.Y - y) < 1e-6);
        check(labels.Count == 3 && Anchored("3/8:5/8", 3.9, 6.0) && Anchored("1/2:3/4:7/8", 14.4, 6.0) && Anchored("1/4:1/2", 22.0, 7.6),
            "Frigoríficas: cada rótulo señala su tubo por su línea de referencia → " +
            string.Join(", ", labels.Select(t => $"«{t.Value}» → {(t.Anchor is P3 a ? $"({a.X:0.##}, {a.Y:0.##})" : "sin directriz")}")));
        check(d.Blocks.Count(b => b.BlockName == "LATS_ODU_A" && b.Role == BlockRole.Equipo) == 3,
            "Frigoríficas: las 3 unidades exteriores se leen como equipos");
    }
}
