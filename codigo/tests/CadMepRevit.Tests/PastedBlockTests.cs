using ACadSharp;
using ACadSharp.Entities;
using ACadSharp.IO;
using ACadSharp.Tables;
using CadMepRevit.Core;
using CSMath;

/// <summary>
/// Plano PEGADO COMO BLOQUE: en AutoCAD, «Pegar como bloque» (Ctrl+Mayús+V) mete todo lo pegado en un bloque anónimo
/// «A$C…». Así llegó un plano de tuberías de un cliente: el botón Tuberías no veía ninguna línea («no hay nada que
/// modele»). Aquí se mete entero cada plano de prueba en un bloque «A$C…», insertado tal cual o desplazado, y se
/// comprueba que se lee lo mismo que el plano suelto (tramos, curvas, círculos de bajantes, rótulos, directrices,
/// bloques y luminarias). Un símbolo pequeño pegado como bloque sigue siendo un bloque.
/// </summary>
public static class PastedBlockTests
{
    /// <summary>
    /// Copia de <paramref name="source"/> con 20 líneas cortas más en una capa de arquitectura, lejos: así hasta los
    /// planos de prueba más pequeños (3 entidades) son un «trozo de plano» al pegarlos como bloque.
    /// </summary>
    public static string WritePadded(string source, string target)
    {
        var doc = DxfReader.Read(source);
        var walls = new Layer("A-REFERENCIA");
        doc.Layers.Add(walls);
        for (int i = 0; i < CadReader.PastedDrawingMinEntities; i++)
            doc.Entities.Add(new Line(new XYZ(100000 + 1000 * i, 100000, 0), new XYZ(100000 + 1000 * i, 100500, 0)) { Layer = walls });
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        DxfWriter.Write(target, doc, false);
        return target;
    }

    /// <summary>Escribe <paramref name="source"/> con todo su espacio modelo dentro de un bloque «A$C…» insertado en (dx, dy).</summary>
    public static string WritePasted(string source, string target, double dx, double dy)
    {
        var doc = DxfReader.Read(source);
        var all = doc.ModelSpace.Entities.ToList();
        var block = new BlockRecord("A$C5e41ab87");
        doc.BlockRecords.Add(block);
        foreach (var e in all) { doc.ModelSpace.Entities.Remove(e); block.Entities.Add(e); }
        doc.Entities.Add(new Insert(block) { InsertPoint = new XYZ(dx, dy, 0) });
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        DxfWriter.Write(target, doc, false);
        return target;
    }

    public static void Run(Action<bool, string> check, string samplesDir, string folder)
    {
        Console.WriteLine("2y) Plano pegado como bloque (A$C…): se lee como el plano suelto");
        Directory.CreateDirectory(folder);
        var sources = new[]
        {
            Path.Combine(samplesDir, "ejemplo_mep.dxf"),
            Path.Combine(samplesDir, "codos", "codos_dificiles.dxf"),
            Path.Combine(samplesDir, "bajantes", "red_colgada_1.dxf"),
            Path.Combine(samplesDir, "pendientes", "LEADER_1.dxf"),
            Path.Combine(samplesDir, "pendientes", "MLEADER_1.dxf"),
            Path.Combine(samplesDir, "pendientes", "bloque_1.dxf"),
            Path.Combine(samplesDir, "luminarias", "luminarias_dificiles.dxf")
        }.Where(File.Exists).ToList();
        check(sources.Count == 7, $"Pegado como bloque: planos de partida generados por las pruebas anteriores ({sources.Count} de 7)");
        // Plano de ejemplo para probarlo en Revit (copia en ejemplos/pegado_como_bloque): los codos difíciles pegados
        // como bloque y desplazados 5 m en X y 3 m en Y; deben salir los mismos 13 codos, desplazados.
        if (sources.FirstOrDefault(s => s.EndsWith("codos_dificiles.dxf", StringComparison.Ordinal)) is { } elbows)
            WritePasted(elbows, Path.Combine(folder, "codos_pegados_como_bloque.dxf"), 5000, 3000);

        static string P(P3 p, double dx, double dy) => $"{Math.Round(p.X - dx, 3)};{Math.Round(p.Y - dy, 3)}";
        // Lo que está en uno y no en el otro (para el mensaje).
        static string Diff(string a, string b)
        {
            var x = a.Split('|'); var y = b.Split('|');
            return string.Join(" ; ", x.Except(y).Select(v => "pegado " + v).Concat(y.Except(x).Select(v => "suelto " + v)).Take(4));
        }
        foreach (string original in sources)
        {
            string name = Path.GetFileNameWithoutExtension(original);
            string source = WritePadded(original, Path.Combine(folder, name + "_suelto.dxf"));
            var flat = CadReader.Read(source);
            foreach (var (dx, dy, how) in new[] { (0.0, 0.0, "tal cual"), (5000.0, 3000.0, "desplazado") })
            {
                var pasted = CadReader.Read(WritePasted(source, Path.Combine(folder, $"{name}_pegado_{(dx == 0 ? "tal_cual" : "desplazado")}.dxf"), dx, dy));
                string Segs(CadDrawing d, double ox, double oy) => string.Join("|", d.Segments
                    .Select(s => $"{s.Layer}:{P(s.Start, ox, oy)}>{P(s.End, ox, oy)}:{s.Source}:{s.ArcCorner is not null}").Order(StringComparer.Ordinal));
                string Circles(CadDrawing d, double ox, double oy) => string.Join("|", d.Circles
                    .Select(c => $"{c.Layer}:{P(c.Center, ox, oy)}:{Math.Round(c.Radius, 3)}").Order(StringComparer.Ordinal));
                string Texts(CadDrawing d, double ox, double oy) => string.Join("|", d.Texts
                    .Select(t => $"{t.Layer}:{t.Value}:{P(t.Position, ox, oy)}").Order(StringComparer.Ordinal));
                string Blocks(CadDrawing d, double ox, double oy) => string.Join("|", d.Blocks
                    .Select(b => $"{b.Layer}:{b.BlockName}:{P(b.Position, ox, oy)}:{b.Mirrored}:" +
                                 (b.Footprint is { } f ? $"{Math.Round(Math.Max(f.SizeX, f.SizeY))}x{Math.Round(Math.Min(f.SizeX, f.SizeY))}" : "-"))
                    .Order(StringComparer.Ordinal));
                string Arrows(CadDrawing d, double ox, double oy) => string.Join("|", d.Arrows
                    .Select(a => $"{a.Layer}:{P(a.Tail, ox, oy)}>{P(a.Tip, ox, oy)}:{a.Source}").Order(StringComparer.Ordinal));
                string label = $"Pegado como bloque ({how}) '{name}'";
                check(Arrows(pasted, dx, dy) == Arrows(flat, 0, 0),
                    $"{label}: mismas flechas en su sitio ({pasted.Arrows.Count} y {flat.Arrows.Count}) {Diff(Arrows(pasted, dx, dy), Arrows(flat, 0, 0))}");
                check(pasted.PastedBlocks.Count == 1 && pasted.Warnings.Any(w => w.StartsWith("Dibujo pegado como bloque")),
                    $"{label}: el bloque A$C se reconoce como plano pegado");
                check(Segs(pasted, dx, dy) == Segs(flat, 0, 0),
                    $"{label}: mismos tramos ({pasted.Segments.Count} y {flat.Segments.Count} en el plano suelto)");
                check(Circles(pasted, dx, dy) == Circles(flat, 0, 0),
                    $"{label}: mismos círculos ({pasted.Circles.Count} y {flat.Circles.Count})");
                check(Texts(pasted, dx, dy) == Texts(flat, 0, 0),
                    $"{label}: mismos textos ({pasted.Texts.Count} y {flat.Texts.Count}) {Diff(Texts(pasted, dx, dy), Texts(flat, 0, 0))}");
                check(Blocks(pasted, dx, dy) == Blocks(flat, 0, 0),
                    $"{label}: mismos bloques ({pasted.Blocks.Count} y {flat.Blocks.Count}) {Diff(Blocks(pasted, dx, dy), Blocks(flat, 0, 0))}");
                check(pasted.Arrows.Count == flat.Arrows.Count && pasted.Leaders.Count == flat.Leaders.Count &&
                      pasted.FixtureShapes.Count == flat.FixtureShapes.Count && pasted.Dimensions.Count == flat.Dimensions.Count,
                    $"{label}: mismas flechas, directrices, luminarias y cotas ({pasted.Arrows.Count}/{flat.Arrows.Count}, " +
                    $"{pasted.Leaders.Count}/{flat.Leaders.Count}, {pasted.FixtureShapes.Count}/{flat.FixtureShapes.Count}, {pasted.Dimensions.Count}/{flat.Dimensions.Count})");
                check(!pasted.Warnings.Any(w => w.StartsWith("No se encontró ninguna línea")) || flat.Segments.Count == 0,
                    $"{label}: ya no avisa de que el plano no tiene líneas");
            }
        }

        // Bloque contenedor GIRADO 30° (una zona con sus luminarias) con una lineal 1200x100 sin girar y otra girada 30°
        // dentro: al explotarlo, cada una conserva su medida y queda a 30° y 60°. ACadSharp les cambiaba las escalas.
        {
            var rd = new CadDocument();
            rd.Header.InsUnits = ACadSharp.Types.Units.UnitsType.Millimeters;
            var lum = new Layer("E-ILUMINACION");
            rd.Layers.Add(lum);
            var linear = new BlockRecord("LUM_LINEAL_1200");
            var outline = new LwPolyline { IsClosed = true };
            foreach (var (x, y) in new[] { (-600.0, -50.0), (600.0, -50.0), (600.0, 50.0), (-600.0, 50.0) }) outline.Vertices.Add(new LwPolyline.Vertex(new XY(x, y)));
            linear.Entities.Add(outline);
            rd.BlockRecords.Add(linear);
            var zone = new BlockRecord("ZONA TIPO");
            zone.Entities.Add(new Insert(linear) { InsertPoint = new XYZ(2000, 0, 0), Layer = lum });
            zone.Entities.Add(new Insert(linear) { InsertPoint = new XYZ(0, 2000, 0), Rotation = Math.PI / 6, Layer = lum });
            rd.BlockRecords.Add(zone);
            rd.Entities.Add(new Insert(zone) { InsertPoint = new XYZ(10000, 0, 0), Rotation = Math.PI / 6 });
            string rotated = Path.Combine(folder, "zona_girada_30.dxf");
            DxfWriter.Write(rotated, rd, false);
            var rz = CadReader.Read(rotated);
            var found = LooseFixtures.Find(rz, 1);
            static double Deg(double rad) { double v = rad * 180 / Math.PI % 180; return v < 0 ? v + 180 : v; }
            bool Has(double angle) => found.Any(f => Math.Abs(f.LongMm - 1200) < 1 && Math.Abs(f.ShortMm - 100) < 1 && Math.Abs(Deg(f.AngleRad) - angle) < 0.5);
            check(found.Count == 2 && Has(30) && Has(60),
                "Bloque contenedor girado 30°: sus luminarias lineales conservan su medida (1200x100) y quedan a 30° y 60° → " +
                string.Join(", ", found.Select(f => $"{f.LongMm:0}x{f.ShortMm:0} a {Deg(f.AngleRad):0.#}°")));
        }

        // Un símbolo pequeño pegado como bloque (pocas entidades, 300 mm) sigue siendo un bloque, no líneas sueltas.
        var doc = new CadDocument();
        doc.Header.InsUnits = ACadSharp.Types.Units.UnitsType.Millimeters;
        var layer = new Layer("AF");
        doc.Layers.Add(layer);
        var symbol = new BlockRecord("A$C77aa01bc");
        symbol.Entities.Add(new Line(new XYZ(0, 0, 0), new XYZ(300, 0, 0)));
        symbol.Entities.Add(new Line(new XYZ(0, -100, 0), new XYZ(0, 100, 0)));
        doc.BlockRecords.Add(symbol);
        doc.Entities.Add(new Insert(symbol) { InsertPoint = new XYZ(1000, 1000, 0), Layer = layer });
        string small = Path.Combine(folder, "simbolo_pegado.dxf");
        DxfWriter.Write(small, doc, false);
        var s = CadReader.Read(small);
        check(s.PastedBlocks.Count == 0 && s.Segments.Count == 0 && s.Blocks.Count == 1,
            $"Pegado como bloque: un símbolo pequeño pegado como bloque sigue siendo un bloque ({s.Segments.Count} tramos, {s.Blocks.Count} bloques)");
    }
}
