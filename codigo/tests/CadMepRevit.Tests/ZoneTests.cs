using ACadSharp;
using ACadSharp.Entities;
using ACadSharp.IO;
using ACadSharp.Tables;
using CadMepRevit.Core;
using CSMath;

/// <summary>
/// «Modelar solo una zona» (DrawingZone): recorte de tramos en el borde, círculos y bloques por su centro, CAD girado y
/// en otra unidad, entidades fuera apuntadas para el informe y cuadre del inventario con la zona.
/// </summary>
public static class ZoneTests
{
    public static void Run(Action<bool, string> check, string folder)
    {
        Console.WriteLine("2zz) Modelar solo una zona del plano (recorte por rectángulo)");

        // Recorte de un segmento con el rectángulo (0,0)-(10,10).
        check(DrawingZone.Clip(-5, 5, 15, 5, 0, 0, 10, 10, out var a0, out var a1) && Math.Abs(a0 - 0.25) < 1e-9 && Math.Abs(a1 - 0.75) < 1e-9,
            "Un tramo que atraviesa la zona se recorta en los dos bordes");
        check(DrawingZone.Clip(2, 2, 8, 8, 0, 0, 10, 10, out var b0, out var b1) && b0 == 0 && b1 == 1, "Un tramo dentro queda entero");
        check(!DrawingZone.Clip(-5, -5, -1, 20, 0, 0, 10, 10, out _, out _) && !DrawingZone.Clip(11, 0, 11, 10, 0, 0, 10, 10, out _, out _),
            "Un tramo fuera (también paralelo al borde) no entra");

        // Dibujo en milímetros; la zona en «pies del proyecto» con el CAD girado 90° y desplazado: (x, y) → (−y/k + 100, x/k + 50).
        const double k = 304.8; // mm por pie
        (double X, double Y) ToZone(double x, double y) => (-y / k + 100, x / k + 50);
        var d = new CadDrawing();
        void Seg(int i, double x1, double y1, double x2, double y2)
        {
            d.Segments.Add(new CadSegment { Layer = "AF", Start = new P3(x1, y1, 0), End = new P3(x2, y2, 0), Source = "LINE", EntityIndex = i });
            d.Entities.Add(new CadEntityInfo(i, "LINE", "AF", 0));
        }
        // Zona: X del proyecto entre 95 y 100 → y del dibujo entre 0 y 1524 mm; Y entre 50 y 60 → x entre 0 y 3048 mm.
        Seg(1, 500, 500, 2500, 500);      // dentro
        Seg(2, -1000, 1000, 4000, 1000);  // atraviesa: se recorta a x 0..3048
        Seg(3, 500, 5000, 2500, 5000);    // fuera
        d.Circles.Add(new CadCircle(new P3(1000, 1000, 0), 50, "AF", 4)); d.Entities.Add(new CadEntityInfo(4, "CIRCLE", "AF", 0));
        d.Circles.Add(new CadCircle(new P3(9000, 1000, 0), 50, "AF", 5)); d.Entities.Add(new CadEntityInfo(5, "CIRCLE", "AF", 0));
        d.Blocks.Add(new CadBlockRef { Layer = "PCI", BlockName = "EXTINTOR", Position = new P3(200, 200, 0), EntityIndex = 6 });
        d.Blocks.Add(new CadBlockRef { Layer = "PCI", BlockName = "EXTINTOR", Position = new P3(200, 9000, 0), EntityIndex = 7 });
        d.Entities.Add(new CadEntityInfo(6, "INSERT", "PCI", 0)); d.Entities.Add(new CadEntityInfo(7, "INSERT", "PCI", 0));
        d.Texts.Add(new CadText { EntityIndex = 8, Layer = "AF", Value = "Ø32", Position = new P3(9000, 9000, 0) });

        var r = DrawingZone.Crop(d, ToZone, 95, 50, 100, 60);
        var cut = d.Segments.FirstOrDefault(s => s.EntityIndex == 2);
        check(r.SegmentsKept == 2 && r.SegmentsClipped == 1 && r.SegmentsRemoved == 1 && cut != null &&
              Math.Abs(cut.Start.X - 0) < 1e-6 && Math.Abs(cut.End.X - 3048) < 1e-6 && Math.Abs(cut.Start.Y - 1000) < 1e-6,
            $"CAD girado 90° y en mm: 1 tramo entero, 1 recortado en el borde (x 0..3048 mm) y 1 fuera ({r.SegmentsKept}/{r.SegmentsClipped}/{r.SegmentsRemoved})");
        check(d.Circles.Count == 1 && d.Circles[0].EntityIndex == 4 && d.Blocks.Count == 1 && d.Blocks[0].EntityIndex == 6,
            "Círculos y bloques entran solo si su centro o su punto de inserción está dentro");
        check(d.Texts.Count == 1, "Los textos de todo el plano se conservan (sirven para leer medidas)");
        check(d.OutsideZone.SetEquals(new[] { 3, 5, 7 }) && !r.Empty,
            $"Entidades enteras fuera de la zona, para el informe: 3, 5 y 7 ({string.Join(", ", d.OutsideZone.OrderBy(i => i))})");
        check(DrawingZone.Crop(new CadDrawing { Segments = { new CadSegment { Start = new P3(0, 0, 0), End = new P3(1, 0, 0), EntityIndex = 1 } } },
                  (x, y) => (x, y), 50, 50, 60, 60).Empty,
            "Una zona sin nada del plano dentro se detecta (el botón avisa y no modela)");

        // Plano real escrito y leído: recorte por la mitad, red y cuadre del inventario con el motivo «fuera de la zona».
        Directory.CreateDirectory(folder);
        var doc = new CadDocument();
        doc.Header.InsUnits = ACadSharp.Types.Units.UnitsType.Millimeters;
        var af = new Layer("FONTANERIA_AF");
        doc.Layers.Add(af);
        doc.Entities.Add(new Line { Layer = af, StartPoint = new XYZ(0, 0, 0), EndPoint = new XYZ(8000, 0, 0) });
        doc.Entities.Add(new Line { Layer = af, StartPoint = new XYZ(8000, 0, 0), EndPoint = new XYZ(8000, 3000, 0) });
        doc.Entities.Add(new Line { Layer = af, StartPoint = new XYZ(2000, 0, 0), EndPoint = new XYZ(2000, 2000, 0) });
        string file = Path.Combine(folder, "zona.dxf");
        using (var w = new DxfWriter(file, doc, false)) w.Write();
        var read = CadReader.Read(file);
        var rz = DrawingZone.Crop(read, (x, y) => (x, y), -500, -500, 5000, 2500);
        var byLayer = LayerPlanning.ByLayer(read);
        var layers = read.SegmentLayers.Select(l => (Layer: l, Kind: MepKinds.Suggest(l), DoubleLine: false)).Where(x => x.Kind != MepKind.NoImportar).ToList();
        var net = NetworkBuilder.Build(LayerPlanning.NetworkInput(byLayer, layers, 1, 10, null), new NetworkBuilder.Settings());
        var inv = ModelInventory.Classify(new InventoryInput
        {
            Drawing = read, Created = net.Segments.Select(s => new ModeledRun(s.Layer, s.Start, s.End, 0, "Modelada")).ToList()
        });
        double maxX = net.Segments.Count == 0 ? 0 : net.Segments.Max(s => Math.Max(s.Start.X, s.End.X));
        check(rz.SegmentsClipped == 1 && rz.SegmentsRemoved == 1 && Math.Abs(maxX - 5000) < 1 &&
              inv.Entities.Count(e => e.Reason == ModelInventory.ReasonOutsideZone) == 1 && inv.UnexplainedRuns.Count == 0,
            $"Plano leído y recortado: el tramo largo acaba en el borde (x máx. {maxX:0} mm), la bajada fuera de la zona sale en el informe como «fuera de la zona» y todo lo creado está explicado");
    }
}
