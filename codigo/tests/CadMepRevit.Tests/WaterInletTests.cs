using ACadSharp;
using ACadSharp.Entities;
using ACadSharp.IO;
using ACadSharp.Tables;
using CadMepRevit.Core;
using CSMath;

/// <summary>
/// Fontanería de viviendas (agua fría y caliente), como los planos exportados de Revit: la arquitectura es un bloque
/// con los aparatos sanitarios dentro (lavabo, inodoro, ducha y fregadero) y cada aparato trae dibujadas sus tomas
/// (lazo de dos triángulos unidos por la punta y una flecha). Las tuberías van en sus capas, se cruzan, una acaba en la
/// toma y otra pasa por delante; sobre la de agua fría hay una llave de corte de dos triángulos rellenos. Escribe
/// «agua_fria_caliente.dxf» (copia en ejemplos/agua_fria_caliente para probarlo en Revit con el botón Tuberías).
/// </summary>
public static class WaterInletTests
{
    public static string Write(string folder)
    {
        Directory.CreateDirectory(folder);
        var doc = new CadDocument();
        doc.Header.InsUnits = ACadSharp.Types.Units.UnitsType.Millimeters;
        var af = new Layer("FONTANERIA_AF"); var acs = new Layer("FONTANERIA_ACS"); var arq = new Layer("ARQ_APARATOS");
        foreach (var l in new[] { af, acs, arq }) doc.Layers.Add(l);

        // Toma: lazo vertical de 150 mm (dos triángulos unidos por la punta) con su flecha encima.
        static void Inlet(BlockRecord b, Layer layer, double x, double y)
        {
            void L(double x1, double y1, double x2, double y2) => b.Entities.Add(new Line { Layer = layer, StartPoint = new XYZ(x1, y1, 0), EndPoint = new XYZ(x2, y2, 0) });
            L(x, y, x + 50, y + 75); L(x, y, x - 50, y + 75); L(x - 50, y + 75, x + 50, y + 75);   // triángulo de arriba
            L(x, y, x + 50, y - 75); L(x, y, x - 50, y - 75); L(x - 50, y - 75, x + 50, y - 75);   // triángulo de abajo
            L(x, y + 125, x, y + 75); L(x, y + 200, x + 50, y + 125); L(x, y + 200, x - 50, y + 125); L(x - 50, y + 125, x + 50, y + 125); // flecha
        }
        static BlockRecord Fixture(CadDocument d, string name, Layer layer, double w, double h, params (double X, double Y)[] inlets)
        {
            var b = new BlockRecord(name);
            b.Entities.Add(new LwPolyline { Layer = layer, IsClosed = true, Vertices = { new(new XY(0, 0)), new(new XY(w, 0)), new(new XY(w, h)), new(new XY(0, h)) } });
            foreach (var (x, y) in inlets) Inlet(b, layer, x, y);
            d.BlockRecords.Add(b);
            return b;
        }
        var lavabo = Fixture(doc, "EQ_Lavabo_ejemplo - 600x450", arq, 600, 450, (225, 300), (375, 300));
        var inodoro = Fixture(doc, "EQ_Inodoro_ejemplo", arq, 400, 650, (200, 500));
        var ducha = Fixture(doc, "EQ_Ducha_ejemplo - 1200x800", arq, 1200, 800, (1050, 325), (1050, 475));
        var fregadero = Fixture(doc, "EQ_Modulo_Fregadero_ejemplo", arq, 600, 600);
        var vivienda = new BlockRecord("ARQ_Vivienda_ejemplo");
        void Put(BlockRecord b, double x, double y) => vivienda.Entities.Add(new Insert(b) { Layer = arq, InsertPoint = new XYZ(x, y, 0) });
        Put(lavabo, 0, 0); Put(inodoro, 1000, 0); Put(ducha, 2000, 0); Put(fregadero, 4000, 0);
        // Un muro de la vivienda, para que el bloque sea arquitectura de verdad.
        vivienda.Entities.Add(new Line { Layer = arq, StartPoint = new XYZ(-500, -300, 0), EndPoint = new XYZ(5000, -300, 0) });
        doc.BlockRecords.Add(vivienda);
        doc.Entities.Add(new Insert(vivienda) { Layer = arq, InsertPoint = new XYZ(0, 0, 0) });

        void Pipe(Layer l, double x1, double y1, double x2, double y2) => doc.Entities.Add(new Line { Layer = l, StartPoint = new XYZ(x1, y1, 0), EndPoint = new XYZ(x2, y2, 0) });
        // Agua fría: pasa por delante del lavabo (te en la toma 225), acaba en el inodoro y sigue a la ducha y al fregadero.
        Pipe(af, -800, 150, 1200, 150);          // pasa por delante del lavabo y acaba bajo el inodoro (toma en x=1200)
        Pipe(af, 1200, 150, 1200, 400);          // sube al inodoro: acaba a 100 mm de su toma (1200, 500)
        Pipe(af, 1200, 150, 3050, 150);          // sigue hacia la ducha
        Pipe(af, 3050, 150, 3050, 325);          // acaba en la toma de abajo de la ducha
        Pipe(af, 3050, 150, 4300, 150);          // sigue hasta el fregadero
        Pipe(af, 4300, 150, 4300, 300);          // acaba dentro del fregadero (sin toma dibujada)
        // Agua caliente: cruza la fría, acaba en la toma 375 del lavabo y va a la ducha y al fregadero.
        Pipe(acs, 375, -100, 375, 250);          // cruza la fría (y = 150) y acaba bajo la toma del lavabo
        Pipe(acs, 375, -100, 2950, -100);
        Pipe(acs, 2950, -100, 2950, 475);        // pasa junto a la toma de arriba de la ducha y acaba a su altura
        Pipe(acs, 2950, -100, 4400, -100);
        Pipe(acs, 4400, -100, 4400, 300);        // acaba dentro del fregadero
        // Llave de corte sobre la fría: dos triángulos rellenos unidos por la punta en (-400, 150).
        doc.Entities.Add(new Solid { Layer = af, FirstCorner = new XYZ(-400, 150, 0), SecondCorner = new XYZ(-348, 180, 0), ThirdCorner = new XYZ(-348, 120, 0), FourthCorner = new XYZ(-348, 120, 0) });
        doc.Entities.Add(new Solid { Layer = af, FirstCorner = new XYZ(-400, 150, 0), SecondCorner = new XYZ(-452, 180, 0), ThirdCorner = new XYZ(-452, 120, 0), FourthCorner = new XYZ(-452, 120, 0) });
        doc.Entities.Add(new TextEntity { Layer = af, Value = "AF Ø25", InsertPoint = new XYZ(-700, 200, 0), Height = 100 });
        doc.Entities.Add(new TextEntity { Layer = acs, Value = "ACS Ø20", InsertPoint = new XYZ(1500, -50, 0), Height = 100 });

        string file = Path.Combine(folder, "agua_fria_caliente.dxf");
        using (var w = new DxfWriter(file, doc, false)) w.Write();
        return file;
    }

    public static void Run(Action<bool, string> check, string folder)
    {
        Console.WriteLine("2v) Agua fría y caliente: tomas de los aparatos, bajadas, llaves de corte y separación");
        check(WaterInlets.KindOf("ING_EQ_BA_Lavabo_SA - 600x450-123-FON - P01") == SanitaryKind.Lavabo &&
              WaterInlets.KindOf("EQ_Inodoro_ejemplo") == SanitaryKind.Inodoro && WaterInlets.KindOf("Plato de ducha 80") == SanitaryKind.Ducha &&
              WaterInlets.KindOf("Modulo_Fregadero") == SanitaryKind.Fregadero && WaterInlets.KindOf("Bañera 170") == SanitaryKind.Banera &&
              WaterInlets.StandardHeightMm(SanitaryKind.Lavabo) == 550 && WaterInlets.StandardHeightMm(SanitaryKind.Inodoro) == 200 &&
              WaterInlets.StandardHeightMm(SanitaryKind.Ducha) == 1000 && WaterInlets.ColdOnly(SanitaryKind.Inodoro) && !WaterInlets.ColdOnly(SanitaryKind.Lavabo),
            "Tipo de aparato por su nombre y altura estándar de su toma (lavabo 550, inodoro 200 y solo agua fría, ducha 1000)");

        var file = Write(folder);
        var d = CadReader.Read(file);
        double k = DrawingUnits.ToMillimeters(d.HeaderUnit ?? DrawingUnit.Milimetros);
        var kinds = d.SanitaryFixtures.Select(f => WaterInlets.KindOf(f.Name)).OrderBy(x => x).ToList();
        var glyphs = d.SanitaryFixtures.ToDictionary(f => WaterInlets.KindOf(f.Name), f => WaterInlets.FindBowties(f.Lines, WaterInlets.MinBowtieMm / k, WaterInlets.MaxBowtieMm / k).Count);
        check(d.SanitaryFixtures.Count == 4 && glyphs[SanitaryKind.Lavabo] == 2 && glyphs[SanitaryKind.Inodoro] == 1 &&
              glyphs[SanitaryKind.Ducha] == 2 && glyphs[SanitaryKind.Fregadero] == 0,
            $"Aparatos dentro de la arquitectura y sus tomas dibujadas: lavabo 2, inodoro 1, ducha 2, fregadero 0 ({string.Join(", ", glyphs.Select(g => g.Key + " " + g.Value))})");

        int valves = WaterInlets.AddValveBlocks(d, k, l => PipeNetworks.LayerKind(l) == MepKind.Tuberia);
        var valve = d.Blocks.FirstOrDefault(b => b.BlockName == WaterInlets.ValveBlockName);
        check(valves == 1 && valve != null && valve.Position.DistanceTo(new P3(-400, 150, 0)) < 1 &&
              Math.Abs(Math.Abs(Math.Cos(valve.RotationRadians)) - 1) < 1e-6 && BlockNames.Role(valve.BlockName, valve.Layer) == BlockRole.Accesorio,
            "La llave de corte rellena sobre la tubería se convierte en una válvula en línea, en su sitio y en la dirección del tramo");

        var byLayer = LayerPlanning.ByLayer(d);
        var layers = d.SegmentLayers.Select(l => (Layer: l, Kind: MepKinds.Suggest(l), DoubleLine: false)).Where(x => x.Kind == MepKind.Tuberia).ToList();
        var net = NetworkBuilder.Build(LayerPlanning.NetworkInput(byLayer, layers, k, 10, null), new NetworkBuilder.Settings { UnitToMm = k });
        var services = net.Segments.ToDictionary(s => s.Index, s => PipeNetworks.Recognize(s.Layer));
        check(services.Values.Count(s => s == PipeService.Cold) > 0 && services.Values.Count(s => s == PipeService.Hot) > 0 &&
              !net.Junctions.Any(j => j.Ends.Select(e => services[e.Segment]).Distinct().Count() > 1),
            "Agua fría y caliente son redes distintas: donde se cruzan no se unen");

        var (drops, notes) = WaterInlets.Plan(d, net.Segments, net.Junctions, services, new HashSet<int>(), k, new P3(0, 0, 0));
        string Desc(WaterDrop x) => $"{WaterInlets.KindOf(x.Fixture)} {x.Service} {(x.AtEnd ? "extremo" : "te")}";
        var list = drops.Select(Desc).OrderBy(x => x).ToList();
        check(drops.Count == 7 &&
              list.Count(x => x.StartsWith("Lavabo")) == 2 && drops.Any(x => WaterInlets.KindOf(x.Fixture) == SanitaryKind.Lavabo && x.Service == PipeService.Cold && !x.AtEnd) &&
              drops.Any(x => WaterInlets.KindOf(x.Fixture) == SanitaryKind.Lavabo && x.Service == PipeService.Hot && x.AtEnd) &&
              drops.Count(x => WaterInlets.KindOf(x.Fixture) == SanitaryKind.Inodoro) == 1 && drops.Single(x => WaterInlets.KindOf(x.Fixture) == SanitaryKind.Inodoro).Service == PipeService.Cold &&
              drops.Count(x => WaterInlets.KindOf(x.Fixture) == SanitaryKind.Ducha) == 2 &&
              drops.Count(x => WaterInlets.KindOf(x.Fixture) == SanitaryKind.Fregadero && x.AtEnd) == 2,
            $"7 bajadas: lavabo fría con te (pasa por delante) y caliente en el extremo, inodoro solo fría, ducha 2 y fregadero 2 por los extremos ({string.Join("; ", list)})");
        check(drops.All(x => x.Assumed) && drops.Where(x => WaterInlets.KindOf(x.Fixture) == SanitaryKind.Ducha).All(x => x.InletMm == 1000) &&
              drops.Where(x => WaterInlets.KindOf(x.Fixture) == SanitaryKind.Inodoro).All(x => x.InletMm == 200),
            "Sin altura escrita, cada toma va a la altura estándar de su aparato, marcada SUPUESTA");

        // Separación: la red caliente sube 100 mm; la fría no.
        var pipes = net.Segments;
        var slopes = SlopeSolver.Solve(pipes, new SlopeAssociation(), 10);
        double ColdZ() => slopes.Pipes.Where(p => services[p.Key] == PipeService.Cold).Max(p => p.Value.Start.Z);
        double HotZ() => slopes.Pipes.Where(p => services[p.Key] == PipeService.Hot).Max(p => p.Value.Start.Z);
        double cold0 = ColdZ(), hot0 = HotZ();
        int lifted = WaterInlets.LiftHotNetworks(slopes, services, Array.Empty<int>());
        check(lifted > 0 && Math.Abs(HotZ() - hot0 - WaterInlets.HotAboveColdMm) < 1e-6 && Math.Abs(ColdZ() - cold0) < 1e-6,
            $"La red de agua caliente sube {WaterInlets.HotAboveColdMm:0} mm y la fría se queda: ya no se solapan ({lifted} tramos subidos)");

        // Escalones de pocos centímetros (como los del CAD junto a una bomba de calor): la Z se endereza, la U no.
        CadSegment Seg(double x1, double y1, double x2, double y2) => new() { Layer = "FONTANERIA_ACS", Start = new P3(x1, y1, 0), End = new P3(x2, y2, 0) };
        var jogSettings = new NetworkBuilder.Settings { UnitToMm = 1, MaxJogMm = PlanDefaults.MaxPipeJogMm };
        // Bajante larga en x=0, escalón de 52 mm a x=52, trocito de 48 mm y codo hacia la derecha (como en el plano real).
        var zNet = NetworkBuilder.Build(new[] { Seg(0, 1100, 0, 48), Seg(0, 48, 52, 48), Seg(52, 48, 52, 0), Seg(52, 0, 280, 0) }, jogSettings);
        var vertical = zNet.Segments.FirstOrDefault(x => Math.Abs(x.Start.X - x.End.X) < 1e-6);
        var horizontal = zNet.Segments.FirstOrDefault(x => Math.Abs(x.Start.Y - x.End.Y) < 1e-6);
        check(zNet.JogsStraightened.Count == 1 && zNet.Segments.Count == 2 && vertical != null && Math.Abs(vertical.Start.X) < 1e-6 &&
              Math.Min(vertical.Start.Y, vertical.End.Y) < 1e-6 && horizontal != null && Math.Min(horizontal.Start.X, horizontal.End.X) < 1e-6 &&
              zNet.Junctions.Count(j => j.Kind == JunctionKind.Codo) == 1,
            $"Escalón en Z de 52 mm: se quita y queda una sola esquina con codo (el trocito se alinea; {zNet.Segments.Count} tramos, {zNet.JogsStraightened.Count} enderezado)");
        var uNet = NetworkBuilder.Build(new[] { Seg(0, 0, 1000, 0), Seg(1000, 0, 1000, 70), Seg(1000, 70, 0, 70) }, jogSettings);
        check(uNet.JogsStraightened.Count == 0 && uNet.ShortLinksRemoved.Count == 1 && uNet.Segments.Count == 2 && uNet.Junctions.Count == 0,
            "Dos tuberías a 70 mm unidas por un trocito (U pequeña): no se endereza; el trocito se quita y quedan sin unir (no caben dos codos)");
        // Como junto a la bomba de calor: dos bajantes a 52 mm que acaban en la misma tubería principal (dos tes a 52 mm).
        var twin = NetworkBuilder.Build(new[] { Seg(-1000, 1000, 1000, 1000), Seg(0, 1000, 0, 0), Seg(52, 1000, 52, 0) }, jogSettings);
        check(twin.ShortLinksRemoved.Count == 1 && twin.Junctions.All(j => j.Kind != JunctionKind.Te || twin.Junctions.Count(x => x.Kind == JunctionKind.Te) == 1),
            $"Dos tes a 52 mm en la misma tubería: el trocito de 52 mm entre ellas se quita y no quedan dos piezas pegadas ({twin.ShortLinksRemoved.Count} quitado)");
        var offNet = NetworkBuilder.Build(new[] { Seg(0, 0, 0, 1000), Seg(0, 0, 60, 0), Seg(60, 0, 60, -1000) }, new NetworkBuilder.Settings { UnitToMm = 1 });
        check(offNet.JogsStraightened.Count == 0, "Sin activar (botones que no son Tuberías) no se endereza nada");

        // Un aparato con tomas pero sin tubería cerca: no se inventa la bajada, se avisa.
        var lone = new CadDrawing();
        lone.SanitaryFixtures.Add(d.SanitaryFixtures.First(f => WaterInlets.KindOf(f.Name) == SanitaryKind.Lavabo) with { Lines = d.SanitaryFixtures.First(f => WaterInlets.KindOf(f.Name) == SanitaryKind.Lavabo).Lines });
        var far = new List<NetSegment>();
        var farNet = NetworkBuilder.Build(new[] { new CadSegment { Layer = "FONTANERIA_AF", Start = new P3(10000, 10000, 0), End = new P3(12000, 10000, 0) } }, new NetworkBuilder.Settings { UnitToMm = 1 });
        var (none, warn) = WaterInlets.Plan(lone, farNet.Segments, farNet.Junctions, farNet.Segments.ToDictionary(s => s.Index, _ => PipeService.Cold), new HashSet<int>(), 1, new P3(0, 0, 0));
        check(none.Count == 0 && warn.Count == 2, "Toma sin tubería de agua cerca: no se pone bajada y el informe lo dice");
    }
}
