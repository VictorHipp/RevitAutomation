using ACadSharp;
using ACadSharp.Entities;
using ACadSharp.IO;
using ACadSharp.Tables;
using CadMepRevit.Core;
using CSMath;

/// <summary>
/// Plano con VARIAS PLANTAS apiladas en el mismo espacio modelo, como los que exportan los programas de diseño de
/// instalaciones: cada planta con su marco, su título («Sotano», «Baja», «Primera», «Cubierta»), la rejilla de ejes
/// con sus etiquetas y tuberías dentro, separadas por distancias distintas, y al lado una columna de esquemas de
/// principio en capa de tubería. Escribe «varias_plantas.dxf» (copia en ejemplos/varias_plantas para Revit).
/// </summary>
public static class FloorsTests
{
    private static readonly (string Title, double Y)[] Floors = { ("Cubierta", 300_000), ("Primera", 200_000), ("Baja", 105_000), ("Sotano", 0) };

    public static string Write(string folder)
    {
        Directory.CreateDirectory(folder);
        var doc = new CadDocument();
        doc.Header.InsUnits = ACadSharp.Types.Units.UnitsType.Millimeters;
        var frame = new Layer("MARCO_PLANTA"); var title = new Layer("TITULO_PLANTA"); var grid = new Layer("S-GRID");
        var gridId = new Layer("S-GRID-IDEN"); var af = new Layer("FONTANERIA_AF"); var schem = new Layer("FONTANERIA_AF_ESQ");
        foreach (var l in new[] { frame, title, grid, gridId, af, schem }) doc.Layers.Add(l);
        void Line(Layer l, double x1, double y1, double x2, double y2) =>
            doc.Entities.Add(new Line { Layer = l, StartPoint = new XYZ(x1, y1, 0), EndPoint = new XYZ(x2, y2, 0) });
        void Text(Layer l, string v, double x, double y, double h) =>
            doc.Entities.Add(new TextEntity { Layer = l, Value = v, InsertPoint = new XYZ(x, y, 0), Height = h });

        foreach (var (name, y) in Floors)
        {
            // Marco de 60 × 60 m y título.
            Line(frame, 0, y, 60_000, y); Line(frame, 60_000, y, 60_000, y + 60_000);
            Line(frame, 60_000, y + 60_000, 0, y + 60_000); Line(frame, 0, y + 60_000, 0, y);
            Text(title, name, 5_000, y + 3_000, 400);
            // Ejes A, B, C (horizontales) y 1, 2, 3 (verticales) con sus etiquetas, salvo en el sótano.
            if (name != "Sotano")
            {
                string[] rows = { "A", "B", "C" }, cols = { "1", "2", "3" };
                for (int i = 0; i < 3; i++)
                {
                    Line(grid, 8_000, y + 15_000 + i * 12_000, 52_000, y + 15_000 + i * 12_000);
                    Text(gridId, rows[i], 6_000, y + 15_000 + i * 12_000, 300);
                    Line(grid, 15_000 + i * 12_000, y + 8_000, 15_000 + i * 12_000, y + 52_000);
                    Text(gridId, cols[i], 15_000 + i * 12_000, y + 54_000, 300);
                }
            }
            // Tubería en L dentro de la planta.
            Line(af, 10_000, y + 20_000, 45_000, y + 20_000);
            Line(af, 45_000, y + 20_000, 45_000, y + 45_000);
        }
        // Columna de esquemas de principio a 7 m de las plantas, en capa de tubería.
        for (int i = 0; i < 6; i++)
        {
            double y = 20_000 + i * 55_000;
            Line(schem, 67_000, y, 85_000, y);
            for (int j = 0; j < 4; j++) Line(schem, 70_000 + j * 4_000, y, 70_000 + j * 4_000, y + 6_000);
        }
        string file = Path.Combine(folder, "varias_plantas.dxf");
        using (var w = new DxfWriter(file, doc, false)) w.Write();
        return file;
    }

    public static void Run(Action<bool, string> check, string folder)
    {
        Console.WriteLine("2zzz) Varias plantas en el mismo CAD (apiladas, con esquemas al lado)");
        check(DrawingFloors.Order("Sotano") == -1 && DrawingFloors.Order("Sótano 2") == -2 && DrawingFloors.Order("Baja") == 0 &&
              DrawingFloors.Order("PLANTA PRIMERA") == 1 && DrawingFloors.Order("Cuarta") == 4 && DrawingFloors.Order("Cubierta") == 1000 &&
              DrawingFloors.Order("Planta 2") == 2 && DrawingFloors.Order("P02") == 2 && DrawingFloors.Order("N-1") == -1 &&
              DrawingFloors.Order("Level 3") == 3 && DrawingFloors.Order("Planta Baja") == 0 && DrawingFloors.Order("Nivel 1") == 1 &&
              DrawingFloors.Order("2ª") == 2 && DrawingFloors.Order("Entreplanta") == 0.5 && DrawingFloors.Order("Hall") is null,
            "Orden de las plantas por su nombre (sótano −1, baja 0, primera 1, «Planta 2», «P02», «N-1», «Level 3», cubierta arriba)");

        var file = Write(folder);
        var d = CadReader.Read(file);
        double k = DrawingUnits.ToMillimeters(d.HeaderUnit ?? DrawingUnit.Milimetros);
        var groups = DrawingFloors.Detect(d, k);
        var floors = groups.Where(g => g.IsFloor).ToList();
        check(floors.Count == 4 && floors.Select(f => f.Name).SequenceEqual(new[] { "Cubierta", "Primera", "Baja", "Sotano" }) &&
              floors.All(f => f.NameSource == "título del plano"),
            $"4 plantas con su título, de arriba abajo ({string.Join(", ", floors.Select(f => f.Name))})");
        check(groups.Count(g => !g.IsFloor && g.Segments > 0) >= 1 && groups.Where(g => !g.IsFloor).Sum(g => g.Segments) == 6 * 5,
            $"La columna de esquemas queda aparte ({groups.Where(g => !g.IsFloor).Sum(g => g.Segments)} líneas, no se modelan)");
        check(DrawingFloors.ForLevel(floors, "Planta 1")?.Name == "Primera" && DrawingFloors.ForLevel(floors, "Nivel -1")?.Name == "Sotano" &&
              DrawingFloors.ForLevel(floors, "Planta Baja")?.Name == "Baja" && DrawingFloors.ForLevel(floors, "Cubierta")?.Name == "Cubierta" &&
              DrawingFloors.ForLevel(floors, "Planta 7") is null,
            "Se propone la planta del nivel de Revit por su nombre («Planta 1» → Primera, «Nivel -1» → Sotano); ninguna si no hay");

        var baja = floors.First(f => f.Name == "Baja");
        var byGrid = DrawingFloors.Offset(d, floors.First(f => f.Name == "Primera"), baja, k);
        var byFrame = DrawingFloors.Offset(d, floors.First(f => f.Name == "Sotano"), baja, k);
        check(byGrid is { } g1 && Math.Abs(g1.Dx) < 1 && Math.Abs(g1.Dy + 95_000) < 1 && g1.How.Contains("ejes") &&
              byFrame is { } g2 && Math.Abs(g2.Dx) < 1 && Math.Abs(g2.Dy - 105_000) < 1 && g2.How.Contains("marco"),
            "Alinear sobre la planta baja: la primera por los ejes (−95 m), el sótano sin ejes por su marco (+105 m)");

        DrawingFloors.Keep(d, new[] { floors.First(f => f.Name == "Primera") }, "En otra planta o en un dibujo aparte");
        var pipes = d.Segments.Where(s => s.Layer == "FONTANERIA_AF" || s.Layer == "FONTANERIA_AF_ESQ").ToList();
        check(pipes.Count == 2 && pipes.All(s => s.Start.Y >= 200_000 && s.Start.Y <= 260_000),
            $"Al elegir «Primera» solo quedan sus 2 tramos: ni las otras plantas ni los esquemas ({pipes.Count})");
        var inv = ModelInventory.Classify(new InventoryInput { Drawing = d });
        check(inv.Entities.Count(e => e.Reason == "En otra planta o en un dibujo aparte") > 30,
            "En el informe, lo de las otras plantas y los esquemas sale como «en otra planta o en un dibujo aparte»");

        // Un plano pequeño con casos de prueba separados no es un plano de plantas: no se toca.
        var small = new CadDrawing();
        for (int i = 0; i < 5; i++)
            small.Segments.Add(new CadSegment { Layer = "AF", Start = new P3(i * 6000, 0, 0), End = new P3(i * 6000 + 3000, 0, 0), EntityIndex = i + 1 });
        check(DrawingFloors.Detect(small, 1).Count == 0, "Un plano de casos pequeños separados (como los de ejemplo) no se toma por plantas");
    }
}
