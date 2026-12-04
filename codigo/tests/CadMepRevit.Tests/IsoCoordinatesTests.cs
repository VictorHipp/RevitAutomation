using ACadSharp;
using ACadSharp.Entities;
using ACadSharp.IO;
using ACadSharp.Tables;
using CadMepRevit.Core;
using CSMath;

/// <summary>
/// ISO-REV con rejilla de coordenadas, agua fría y caliente y electricidad (dibujos sintéticos):
/// <list type="bullet">
/// <item>Saneamiento dibujado «desde el otro lado» (+X hacia 210° del papel) con rejilla «X=…/Y=…» en metros: la bajante,
/// el aparato y una segunda bajante suelta caen en sus coordenadas de la planta; las líneas de la rejilla no son tubos.</item>
/// <item>Fontanería con agua fría y caliente a la misma altura: dos redes que no se unen, la caliente 100 mm más alta,
/// las tomas a su «h» con el Ø de cada una («AFS Ø16 / ACS Ø16») y sin choques.</item>
/// <item>Electricidad: verticales de suelo a punto con su rótulo «TC SALÓN · C2 · h 0,30», rejilla con marcas, cuadro.</item>
/// </list>
/// Escribe «isometrico_coordenadas.dxf», «isometrico_fontaneria.dxf» e «isometrico_electricidad.dxf».
/// </summary>
public static class IsoCoordinatesTests
{
    public static void Run(Action<bool, string> check, string folder)
    {
        Console.WriteLine("2w2) ISO-REV: rejilla de coordenadas, agua fría y caliente, electricidad");
        RunGridDrainage(check, folder);
        RunWater(check, folder);
        RunElectric(check, folder);
        RunPointFit(check);
    }

    /// <summary>
    /// Encaje por puntos: unos mecanismos con otras coordenadas (girados 58,4° y desplazados, con 4–8 cm de error y
    /// algunos que faltan o sobran en el plano) se encajan sobre los bloques con su giro y desplazamiento.
    /// </summary>
    private static void RunPointFit(Action<bool, string> check)
    {
        var rnd = new Random(7);
        var iso = Enumerable.Range(0, 40).Select(_ => (X: rnd.NextDouble() * 8000, Y: rnd.NextDouble() * 11000)).ToList();
        double a = 58.4 * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
        var plan = iso.Take(30).Select(p => (c * p.X - s * p.Y + 50000 + (rnd.NextDouble() - 0.5) * 120, s * p.X + c * p.Y - 20000 + (rnd.NextDouble() - 0.5) * 120))
            .Concat(Enumerable.Range(0, 12).Select(_ => (40000 + rnd.NextDouble() * 15000, -25000 + rnd.NextDouble() * 15000))).ToList();
        var fit = PointFit.Rigid(iso, plan, 100);
        check(fit is not null && Math.Abs(fit.AngleDeg - 58.4) < 0.5 && Math.Abs(fit.Dx - 50000) < 150 && Math.Abs(fit.Dy + 20000) < 150 && fit.Hits >= 25,
            $"ISO-REV encaje por puntos: giro 58,4° y desplazamiento hallados con error y puntos de más y de menos " +
            $"({fit?.AngleDeg:0.00}°, {fit?.Dx:0}, {fit?.Dy:0}, {fit?.Hits}/{fit?.Tried})");
        var random = Enumerable.Range(0, 40).Select(_ => (rnd.NextDouble() * 20000, rnd.NextDouble() * 20000)).ToList();
        var none = PointFit.Rigid(iso, random, 100);
        check(none is null || none.Hits < Math.Max(6, (int)Math.Ceiling(0.4 * none.Tried)),
            $"ISO-REV encaje por puntos: con puntos que no tienen nada que ver no se acepta ningún encaje ({none?.Hits}/{none?.Tried})");
    }

    private sealed class Sheet
    {
        public readonly CadDocument Doc = new();
        public Sheet() => Doc.Header.InsUnits = ACadSharp.Types.Units.UnitsType.Millimeters;
        private readonly Dictionary<string, Layer> _layers = new();
        public Layer L(string name)
        {
            if (!_layers.TryGetValue(name, out var l)) { l = new Layer(name); Doc.Layers.Add(l); _layers[name] = l; }
            return l;
        }
        public void Line(string layer, (double U, double V) a, (double U, double V) b) =>
            Doc.Entities.Add(new Line { Layer = L(layer), StartPoint = new XYZ(a.U, a.V, 0), EndPoint = new XYZ(b.U, b.V, 0) });
        public void Text(string layer, string value, (double U, double V) at, double height = 50) =>
            Doc.Entities.Add(new TextEntity { Layer = L(layer), Value = value, InsertPoint = new XYZ(at.U, at.V, 0), Height = height });
        public string Save(string folder, string name)
        {
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, name);
            using (var w = new DxfWriter(file, Doc, false)) w.Write();
            return file;
        }
    }

    /// <summary>
    /// Punto del papel de un punto de la planta (m) a una cota (mm), en un isométrico dibujado girado <paramref name="quarter"/>
    /// cuartos de vuelta (0: +X hacia 30°; 2: +X hacia 210°, «desde el otro lado»).
    /// </summary>
    private static (double U, double V) Paper((double U, double V) at, double xm, double ym, double zmm, int quarter, (double X, double Y) origin)
    {
        double x = (xm - origin.X) * 1000, y = (ym - origin.Y) * 1000;
        for (int i = 0; i < quarter; i++) (x, y) = (-y, x);
        var (u, v) = IsometricReader.Project(new P3(x, y, zmm));
        return (at.U + u, at.V + v);
    }

    private static void Grid(Sheet s, string layer, (double U, double V) at, int quarter, (double X, double Y) origin, int x0, int x1, int y0, int y1, bool ticks)
    {
        for (int x = x0; x <= x1; x++)
        {
            var a = Paper(at, x, y0, 0, quarter, origin); var b = Paper(at, x, y1, 0, quarter, origin);
            s.Line(layer, a, b);
            var beyond = Paper(at, x, y0 - (ticks ? 0.35 : 0.25), 0, quarter, origin);
            if (ticks) s.Line(layer, a, beyond);
            s.Text(layer, $"X={x}", ticks ? Paper(at, x, y0 - 0.45, 0, quarter, origin) : beyond, 40);
        }
        for (int y = y0; y <= y1; y++)
        {
            var a = Paper(at, x0, y, 0, quarter, origin); var b = Paper(at, x1, y, 0, quarter, origin);
            s.Line(layer, a, b);
            var beyond = Paper(at, x0 - (ticks ? 0.35 : 0.25), y, 0, quarter, origin);
            if (ticks) s.Line(layer, a, beyond);
            s.Text(layer, $"Y={y}", ticks ? Paper(at, x0 - 0.45, y, 0, quarter, origin) : beyond, 40);
        }
    }

    // ---------------------------------------------------------------- saneamiento con rejilla

    private static void RunGridDrainage(Action<bool, string> check, string folder)
    {
        var s = new Sheet();
        var at = (U: 0.0, V: 0.0);
        const int q = 2;                       // dibujado desde el otro lado: +X hacia 210°
        var o = (X: -16.0, Y: 38.0);
        (double U, double V) P(double x, double y, double z) => Paper(at, x, y, z, q, o);
        Grid(s, "ISO_COORDENADAS", at, q, o, -18, -12, 36, 40, ticks: false);
        // BF-1 en (-16,382, 38,242), colector de 2 m por +X a -450, ramal de 0,8 m por +Y y bajada a un lavabo a h=0,45.
        s.Line("VERTICALES FECALES", P(-16.382, 38.242, -1000), P(-16.382, 38.242, 1500));
        s.Line("SANEAMIENTO RESIDUALES", P(-16.382, 38.242, -450), P(-14.382, 38.242, -450));
        s.Line("SANEAMIENTO RESIDUALES", P(-14.382, 38.242, -450), P(-14.382, 39.042, -450));
        s.Line("SANEAMIENTO RESIDUALES", P(-14.382, 39.042, -450), P(-14.382, 39.042, 450));
        var top = P(-14.382, 39.042, 450);
        s.Line("ROTULOS-ISO", top, (top.U + 400, top.V + 300));
        s.Text("ROTULOS-ISO", "Desagüe Ø40  h=0,45 m", (top.U + 400, top.V + 300));
        s.Text("ROTULOS-ISO", "LAVABO", (top.U + 400, top.V + 390));
        var arr = P(-16.382, 38.242, -450);
        s.Text("ROTULOS-ISO", "z=-0,45", (arr.U + 80, arr.V - 80));
        s.Text("ROTULOS-ISO", "BF-1  Ø110 PVC", (arr.U + 150, arr.V + 900));
        // BF-2 suelta en (-12,6, 37,0), con su llegada a -600 y un tramo de 1 m por -Y.
        s.Line("VERTICALES FECALES", P(-12.6, 37.0, -1000), P(-12.6, 37.0, 1500));
        s.Line("SANEAMIENTO RESIDUALES", P(-12.6, 37.0, -600), P(-12.6, 36.0, -600));
        var arr2 = P(-12.6, 37.0, -600);
        s.Text("ROTULOS-ISO", "z=-0,60", (arr2.U + 80, arr2.V - 80));
        s.Text("ROTULOS-ISO", "BF-2  Ø110", (arr2.U + 150, arr2.V + 900));
        s.Text("ROTULOS-ISO", "ISOMÉTRICO DE SANEAMIENTO - VIVIENDA TIPO C", (at.U - 1000, at.V - 4500), 100);
        var file = s.Save(folder, "isometrico_coordenadas.dxf");

        var drawing = CadReader.Read(file);
        var grids = IsoGrids.Find(drawing);
        check(grids.Count == 1 && grids[0].RangeX == (-18, -12) && grids[0].RangeY == (36, 40) && Math.Abs(grids[0].UnitMm - 1000) < 0.5 &&
              Math.Abs(grids[0].AngleXDeg - 210) < 0.5 && grids[0].ResidualMm < 1,
            $"ISO-REV rejilla: «X=-18…-12», «Y=36…40» en metros, +X hacia 210° (dibujado desde el otro lado) ({string.Join(" | ", grids.Select(g => g.Describe()))})");
        var views = IsometricReader.Read(drawing, k => k == MepKind.Tuberia);
        check(views.Count == 1, $"ISO-REV rejilla: un isométrico ({views.Count})");
        if (views.Count != 1) return;
        var v = views[0];
        check(v.Grid is not null && v.Pipes.Sum(p => p.Length) < 5000 && v.Pipes.All(p => !p.Layer.Contains("COORDEN")),
            $"ISO-REV rejilla: las líneas de la rejilla no son tubos ({v.Pipes.Count} tramos, {v.TotalLengthMm:0} mm)");
        var bf1 = v.Stacks.FirstOrDefault(x => x.Name == "BF-1");
        var bf2 = v.Stacks.FirstOrDefault(x => x.Name == "BF-2");
        var lav = v.Fixtures.FirstOrDefault(f => f.Name == "LAVABO");
        bool At(P3? p, double x, double y) => p is { } pp && v.PlanPoint(pp.X, pp.Y) is { } c && Math.Abs(c.X - x * 1000) < 5 && Math.Abs(c.Y - y * 1000) < 5;
        check(At(bf1?.Point, -16.382, 38.242) && At(lav?.Point, -14.382, 39.042),
            $"ISO-REV rejilla: BF-1 en X=-16,382, Y=38,242 y el lavabo en X=-14,382, Y=39,042 de la planta " +
            $"({(bf1 is null ? "" : v.PlanPoint(bf1.Point.X, bf1.Point.Y)?.ToString())}, {(lav is null ? "" : v.PlanPoint(lav.Point.X, lav.Point.Y)?.ToString())})");
        check(At(bf2?.Point, -12.6, 37.0) && bf2 is { PositionEstimated: false } && v.Parts.All(p => !p.Estimated),
            $"ISO-REV rejilla: la BF-2 suelta (llegada a -600, distinta de la principal) cae en su sitio, sin suponer nada " +
            $"({(bf2 is null ? "" : v.PlanPoint(bf2.Point.X, bf2.Point.Y)?.ToString())})");
        var pp = v.PlanPoint(1000, 0)!.Value; var p0 = v.PlanPoint(0, 0)!.Value;
        check(Math.Abs(Math.Sqrt((pp.X - p0.X) * (pp.X - p0.X) + (pp.Y - p0.Y) * (pp.Y - p0.Y)) - 1000) < 1,
            "ISO-REV rejilla: 1 m del isométrico es 1 m de la planta (sin escala)");
    }

    // ---------------------------------------------------------------- fontanería: fría y caliente

    private static void RunWater(Action<bool, string> check, string folder)
    {
        var s = new Sheet();
        var at = (U: 0.0, V: 0.0);
        var o = (X: 0.0, Y: 0.0);
        (double U, double V) P(double x, double y, double z) => Paper(at, x, y, z, 0, o);
        // Fría por y=0 y caliente por y=0,15, las dos a 2300; un ramal de la caliente cruza la fría en planta a la misma altura.
        s.Line("FONTANERIA AFS", P(0, 0, 2300), P(3, 0, 2300));
        s.Line("FONTANERIA AFS", P(3, 0, 2300), P(3, 0, 550));
        s.Line("FONTANERIA ACS", P(0, 0.15, 2300), P(3, 0.15, 2300));
        s.Line("FONTANERIA ACS", P(3, 0.15, 2300), P(3, 0.15, 550));
        s.Line("FONTANERIA ACS", P(1.5, 0.15, 2300), P(1.5, -0.6, 2300));
        s.Line("FONTANERIA ACS", P(1.5, -0.6, 2300), P(1.5, -0.6, 800));
        var cold = P(3, 0, 550);
        s.Line("FONT_TEXTOS", cold, (cold.U + 500, cold.V - 300));
        s.Text("FONT_TEXTOS", "AFS Ø16 / ACS Ø20  h=0,55 m", (cold.U + 500, cold.V - 300));
        s.Text("FONT_TEXTOS", "LAVABO", (cold.U + 500, cold.V - 210));
        var hot2 = P(1.5, -0.6, 800);
        s.Line("FONT_TEXTOS", hot2, (hot2.U - 600, hot2.V - 300));
        s.Text("FONT_TEXTOS", "ACS Ø16  h=0,80 m", (hot2.U - 600, hot2.V - 300));
        s.Text("FONT_TEXTOS", "LAVADORA", (hot2.U - 600, hot2.V - 210));
        var mc = P(0.8, 0, 2300); s.Text("FONT_TEXTOS", "AFS Ø25", (mc.U - 60, mc.V - 90));
        var mh = P(0.8, 0.15, 2300); s.Text("FONT_TEXTOS", "ACS Ø25", (mh.U - 60, mh.V + 60));
        // Válvulas: general en la fría (con su caja) y una pareja de cocina (fría y caliente), con sus rótulos y directrices.
        void Valve(string layer, double x, double y, double z)
        {
            var c = P(x, y, z);
            var a = P(x + 0.05, y, z);
            double ux = a.U - c.U, uy = a.V - c.V, l = Math.Sqrt(ux * ux + uy * uy);
            ux /= l; uy /= l;
            double nx = -uy, ny = ux;
            foreach (int sign in new[] { 1, -1 })
            {
                var b1 = (c.U + sign * ux * 32 + nx * 28, c.V + sign * uy * 32 + ny * 28);
                var b2 = (c.U + sign * ux * 32 - nx * 28, c.V + sign * uy * 32 - ny * 28);
                s.Doc.Entities.Add(new Solid { Layer = s.L(layer), FirstCorner = new XYZ(c.U, c.V, 0), SecondCorner = new XYZ(b1.Item1, b1.Item2, 0),
                                               ThirdCorner = new XYZ(b2.Item1, b2.Item2, 0), FourthCorner = new XYZ(b2.Item1, b2.Item2, 0) });
                s.Line("FONT_VALVULAS", c, b1); s.Line("FONT_VALVULAS", b1, b2); s.Line("FONT_VALVULAS", b2, c);
            }
        }
        Valve("FONTANERIA AFS", 0.4, 0, 2300);
        var g = P(0.4, 0, 2300);
        s.Line("FONT_VALVULAS", (g.U - 95, g.V - 95), (g.U + 95, g.V - 95)); s.Line("FONT_VALVULAS", (g.U + 95, g.V - 95), (g.U + 95, g.V + 95));
        s.Line("FONT_VALVULAS", (g.U + 95, g.V + 95), (g.U - 95, g.V + 95)); s.Line("FONT_VALVULAS", (g.U - 95, g.V + 95), (g.U - 95, g.V - 95));
        s.Line("FONT_TEXTOS", (g.U - 95, g.V + 95), (g.U - 600, g.V + 600));
        s.Text("FONT_TEXTOS", "LLAVE DE CORTE GENERAL AFS", (g.U - 600, g.V + 600));
        s.Text("FONT_TEXTOS", "en caja empotrada (entrada)", (g.U - 600, g.V + 530));
        Valve("FONTANERIA AFS", 1.1, 0, 2300);
        Valve("FONTANERIA ACS", 1.1, 0.15, 2300);
        var kv = P(1.1, 0.15, 2300);
        s.Line("FONT_TEXTOS", kv, (kv.U + 300, kv.V + 700));
        s.Text("FONT_TEXTOS", "VÁLVULAS DE CORTE COCINA", (kv.U + 300, kv.V + 700));
        s.Text("FONT_TEXTOS", "AFS / ACS", (kv.U + 300, kv.V + 630));
        // Bomba de calor: cilindro de Ø600 y 1500 de alto con la base en el suelo, en la planta (2, -1,5).
        for (int i = 0; i < 36; i++)
            foreach (double z in new[] { 0.0, 1500 })
            {
                double a1 = i * Math.PI / 18, a2 = (i + 1) * Math.PI / 18;
                s.Line("FONT_EQUIPOS", P(2 + 0.3 * Math.Cos(a1), -1.5 + 0.3 * Math.Sin(a1), z), P(2 + 0.3 * Math.Cos(a2), -1.5 + 0.3 * Math.Sin(a2), z));
            }
        var left = P(2 - 0.212, -1.5 + 0.212, 0); var right = P(2 + 0.212, -1.5 - 0.212, 0);
        s.Line("FONT_EQUIPOS", left, (left.U, left.V + 1500)); s.Line("FONT_EQUIPOS", right, (right.U, right.V + 1500));
        s.Line("FONT_TEXTOS", (left.U, left.V + 700), (left.U - 700, left.V + 400));
        s.Text("FONT_TEXTOS", "BOMBA DE CALOR", (left.U - 700, left.V + 400));
        Grid(s, "FONT_COORDENADAS", at, 0, o, -1, 4, -3, 2, ticks: false);
        s.Text("FONT_TEXTOS", "ISOMÉTRICO DE FONTANERÍA - COCINA", (at.U - 1000, at.V - 2500), 100);
        var file = s.Save(folder, "isometrico_fontaneria.dxf");

        var views = IsometricReader.Read(CadReader.Read(file), k => k == MepKind.Tuberia);
        check(views.Count == 1, $"ISO-REV agua: un isométrico ({views.Count})");
        if (views.Count != 1) return;
        var v = views[0];
        var coldPipes = v.Pipes.Where(p => p.Layer == "FONTANERIA AFS").ToList();
        var hotPipes = v.Pipes.Where(p => p.Layer == "FONTANERIA ACS").ToList();
        check(v.SeveralServices && !v.Gravity && coldPipes.Count >= 2 && hotPipes.Count >= 4,
            $"ISO-REV agua: fría y caliente en dos redes, cada una en su capa ({coldPipes.Count} fría, {hotPipes.Count} caliente)");
        check(coldPipes.Where(p => !p.IsVertical).All(p => Math.Abs(p.Start.Z - 2300) < 1) && hotPipes.Where(p => !p.IsVertical).All(p => Math.Abs(p.Start.Z - 2400) < 1),
            "ISO-REV agua: dibujadas a la misma altura, la caliente queda 100 mm por encima de la fría (2300 / 2400)");
        var outlets = v.Fixtures.Where(f => f.Name == "LAVABO").ToList();
        check(outlets.Count == 2 && outlets.All(f => Math.Abs(f.Point.Z - 550) < 1) && outlets.Any(f => f.DiameterMm == 16) && outlets.Any(f => f.DiameterMm == 20),
            $"ISO-REV agua: el lavabo tiene sus dos tomas (fría Ø16, caliente Ø20) a h=0,55, al pie de cada bajada " +
            $"({string.Join(", ", outlets.Select(f => $"Ø{f.DiameterMm} {f.Point}"))})");
        var washer = v.Fixtures.FirstOrDefault(f => f.Name == "LAVADORA");
        check(washer is not null && Math.Abs(washer.Point.Z - 800) < 1 && washer.DiameterMm == 16,
            $"ISO-REV agua: la lavadora (solo caliente) a h=0,80 con Ø16 ({washer?.Point})");
        check(coldPipes.Where(p => !p.IsVertical).All(p => p.DiameterMm == 25) && hotPipes.Any(p => !p.IsVertical && p.DiameterMm == 25),
            "ISO-REV agua: «AFS Ø25» va a la fría y «ACS Ø25» a la caliente aunque estén juntas");
        check(v.Clashes.Count == 0, $"ISO-REV agua: el ramal de caliente que cruzaba la fría ya no choca ({v.Clashes.Count} choques)");
        var general = v.Valves.FirstOrDefault(x => x.Kind == "general");
        var kitchen = v.Valves.Where(x => x.Kind == "cocina").ToList();
        bool InPlan(P3 p, double x, double y) => v.PlanPoint(p.X, p.Y) is { } q && Math.Abs(q.X - x) < 5 && Math.Abs(q.Y - y) < 5;
        check(v.Valves.Count == 3 && general is { Layer: "FONTANERIA AFS", InBox: true } && InPlan(general.Point, 400, 0) && Math.Abs(general.Point.Z - 2300) < 1 &&
              general.BoxSideMm > 150 && general.BoxSideMm < 230,
            $"ISO-REV válvulas: la llave general de la fría, en su caja empotrada, en su punto del tubo ({string.Join("; ", v.Valves.Select(x => $"{x.Kind} {x.Layer} {x.Point} caja={x.InBox} {x.BoxSideMm}"))})");
        check(kitchen.Count == 2 && kitchen.Any(x => x.Layer == "FONTANERIA AFS" && Math.Abs(x.Point.Z - 2300) < 1) &&
              kitchen.Any(x => x.Layer == "FONTANERIA ACS" && Math.Abs(x.Point.Z - 2400) < 1 && InPlan(x.Point, 1100, 150)) &&
              kitchen.Any(x => x.Layer == "FONTANERIA AFS" && InPlan(x.Point, 1100, 0)) && kitchen.All(x => x.Label.Contains("COCINA")),
            "ISO-REV válvulas: la pareja de cocina, una en la fría y otra en la caliente (que sube con su tubo a 2400), con su rótulo");
        var pump = v.Equipment.FirstOrDefault();
        check(v.Equipment.Count == 1 && pump is not null && Math.Abs(pump.DiameterMm - 600) <= 20 && Math.Abs(pump.HeightMm - 1500) <= 20 &&
              v.PlanPoint(pump.Base.X, pump.Base.Y) is { } pb && Math.Abs(pb.X - 2000) < 30 && Math.Abs(pb.Y + 1500) < 30 && Math.Abs(pump.Base.Z) < 1,
            $"ISO-REV equipos: la bomba de calor de Ø600 y 1500 de alto en su sitio, sobre el suelo ({pump?.Base}, Ø{pump?.DiameterMm}, {pump?.HeightMm})");
        check(v.Fixtures.Where(f => f.Name == "LAVABO").Select(f => f.Layer).OrderBy(l => l).SequenceEqual(new[] { "FONTANERIA ACS", "FONTANERIA AFS" }),
            "ISO-REV agua: cada toma sabe de qué instalación es (para su llave de escuadra)");
        check(IsometricReader.DiametersByService("AFS Ø16 / ACS Ø20  h=0,55 m") is { Count: 2 } ds && ds[0] == (PipeService.Cold, 16) && ds[1] == (PipeService.Hot, 20),
            "ISO-REV agua: «AFS Ø16 / ACS Ø20» da el Ø de cada instalación");
    }

    // ---------------------------------------------------------------- electricidad

    private static void RunElectric(Action<bool, string> check, string folder)
    {
        check(IsoElectricReader.ParseHeight("TC SALÓN · C2 · h 0,30") == 300 && IsoElectricReader.ParseHeight("IGA 25 A · h=1,80 m") == 1800 &&
              IsoElectricReader.ParseCircuit("TC SALÓN · C2 · h 0,30") == "C2" && IsoElectricReader.ParseCircuit("C1 10 A · C2 16 A · C3 25 A") is null,
            "ISO-REV electricidad: «h 0,30», «h=1,80 m» y el circuito «C2» (los datos del cuadro «C1 10 A» no son un punto)");
        var c1 = IsoElectricReader.Classify("TC DORMITORIO TV · C2 · h 1,60");
        var c2 = IsoElectricReader.Classify("IC CABECERO · C1 · h 0,65");
        var c3 = IsoElectricReader.Classify("DL BAÑO · C1 · h 2,30");
        var c4 = IsoElectricReader.Classify("HORNO · C3 · h 0,60");
        var c5 = IsoElectricReader.Classify("AP TERRAZA · C1 · h 2,20");
        check(c1.Kind == IsoDeviceKind.Toma && c2.Kind == IsoDeviceKind.Interruptor && c3 is { Kind: IsoDeviceKind.Luminaria, Ceiling: true } &&
              c4 is { Kind: IsoDeviceKind.Toma, Special: "HORNO" } && c5 is { Kind: IsoDeviceKind.Luminaria, Ceiling: false },
            "ISO-REV electricidad: TC = toma, IC = mecanismo, DL = luminaria de techo, HORNO = toma de aparato, AP = aplique de pared");

        var s = new Sheet();
        var at = (U: 0.0, V: 0.0);
        var o = (X: 12.0, Y: 2.0);
        (double U, double V) P(double x, double y, double z) => Paper(at, x, y, z, 0, o);
        Grid(s, "ELEC_COORDENADAS", at, 0, o, 12, 17, 2, 8, ticks: true);
        void Point(double x, double y, double hMm, string label)
        {
            var bottom = P(x, y, 0); var top = P(x, y, hMm);
            s.Line("ELEC_REFERENCIA", bottom, top);
            s.Text("ELEC_TEXTOS", label, (top.U + 60, top.V + 40), 35);
        }
        Point(14.0, 3.0, 300, "TC SALÓN · C2 · h 0,30");
        Point(15.0, 2.35, 1100, "IC · C1 · h 1,10");
        Point(15.5, 6.0, 2500, "PL SALÓN · C1 · h 2,50");
        Point(16.2, 2.1, 600, "HORNO · C3 · h 0,60");
        Point(13.0, 7.5, 650, "IX CABECERO · C1 · h 0,65");
        // Cuadro: nombre, y debajo su altura; la directriz llega al cuadro (a 1,80 m).
        var box = P(13.7, 2.35, 1800);
        s.Line("ELEC_TEXTOS", (box.U - 900, box.V - 700), box);
        s.Text("ELEC_TEXTOS", "CUADRO GENERAL DE MANDO Y PROTECCIÓN", (box.U - 900, box.V - 700), 35);
        s.Text("ELEC_TEXTOS", "IGA 25 A · ID 40 A/30 mA · h=1,80 m", (box.U - 900, box.V - 760), 35);
        s.Text("ELEC_REFERENCIA", "SALÓN-COMEDOR", P(14.5, 4.5, 0), 80);
        s.Text("ELEC_REFERENCIA", "COCINA", P(16.5, 3.0, 0), 80);
        s.Text("ELEC_REFERENCIA", "DORMITORIO", P(13.5, 7.0, 0), 80);
        s.Text("ELEC_TEXTOS", "ISOMÉTRICO DE ELECTRICIDAD - VIVIENDA TIPO C", (at.U - 1000, at.V - 2500), 100);
        var file = s.Save(folder, "isometrico_electricidad.dxf");

        var views = IsoElectricReader.Read(CadReader.Read(file));
        check(views.Count == 1 && views[0].Grid is { } g && g.RangeX == (12, 17) && g.RangeY == (2, 8),
            $"ISO-REV electricidad: un isométrico con su rejilla de marcas «X=12…17», «Y=2…8» ({views.Count})");
        if (views.Count != 1) return;
        var v = views[0];
        bool Has(string code, double x, double y, double h, string? circuit) => v.Devices.Any(d => d.Code == code && d.Plan is { } p &&
            Math.Abs(p.X - x * 1000) < 5 && Math.Abs(p.Y - y * 1000) < 5 && Math.Abs(d.HeightMm - h) < 1 && d.Circuit == circuit);
        check(v.Devices.Count == 6 && Has("TC", 14.0, 3.0, 300, "C2") && Has("IC", 15.0, 2.35, 1100, "C1") && Has("PL", 15.5, 6.0, 2500, "C1") &&
              Has("IX", 13.0, 7.5, 650, "C1"),
            $"ISO-REV electricidad: cada punto en sus coordenadas, a su altura y con su circuito " +
            $"({string.Join("; ", v.Devices.Select(d => $"{d.Code} {d.Plan} h{d.HeightMm} {d.Circuit}"))})");
        var oven = v.Devices.FirstOrDefault(d => d.Special == "HORNO");
        var panel = v.Devices.FirstOrDefault(d => d.Kind == IsoDeviceKind.Cuadro);
        check(oven is { Kind: IsoDeviceKind.Toma, Circuit: "C3" } && panel is { Plan: { } pp } && Math.Abs(pp.X - 13700) < 5 && Math.Abs(pp.Y - 2350) < 5 &&
              Math.Abs(panel.HeightMm - 1800) < 1 && v.PanelData.Any(t => t.Contains("IGA")),
            $"ISO-REV electricidad: la toma del horno (C3) y el cuadro en X=13,7, Y=2,35 a 1,80 m con sus datos ({panel?.Plan})");
        check(v.Rooms.Count == 3 && v.Devices.First(d => d.Special == "HORNO").RoomName == "COCINA" &&
              v.Devices.First(d => d.Code == "TC").RoomName == "SALÓN-COMEDOR" && v.Devices.First(d => d.Code == "IX").RoomName == "DORMITORIO" &&
              v.Rooms.First(r => r.Name == "COCINA").Plan is { } kp && Math.Abs(kp.X - 16500) < 600 && Math.Abs(kp.Y - 3000) < 600,
            $"ISO-REV electricidad: estancias rotuladas en el suelo y la de cada punto (horno → cocina, «TC SALÓN» → salón, cabecero → dormitorio) " +
            $"({string.Join("; ", v.Devices.Select(d => $"{d.Code} {d.RoomName}"))})");
        check(v.Devices.First(d => d.Code == "PL").OnCeiling && !v.Devices.First(d => d.Code == "TC").OnCeiling,
            "ISO-REV electricidad: el punto de luz va en el techo y la toma en la pared");
    }
}
