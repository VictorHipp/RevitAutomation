using ACadSharp;
using ACadSharp.Entities;
using ACadSharp.IO;
using ACadSharp.Tables;
using CadMepRevit.Core;
using CSMath;

/// <summary>
/// «Desde isométrico»: escribe un isométrico de saneamiento sintético (dibujado proyectando una red 3D conocida a 30°)
/// y comprueba que <see cref="IsometricReader"/> la recupera: ejes, bajante, aparatos, diámetros, pendientes y cotas
/// (los textos mandan), uniones en T, y que una planta a 0°/90° del mismo dibujo no se toma por isométrico.
/// Escribe «isometrico_saneamiento.dxf» (en ejemplos/isometrico, para probarlo en Revit).
/// </summary>
public static class IsometricTests
{
    // Red de la vivienda A (mm, XY respecto a la bajante, Z respecto al suelo) tal como se dibuja: horizontales planas.
    private static readonly (double X, double Y)[] CollectorA = { (0, 0), (-1500, 0), (-3000, 0) };

    public static string Write(string folder)
    {
        Directory.CreateDirectory(folder);
        var doc = new CadDocument();
        doc.Header.InsUnits = ACadSharp.Types.Units.UnitsType.Millimeters;
        var pipes = new Layer("SANEAMIENTO RESIDUALES"); var stack = new Layer("VERTICALES SANEAMIENTO"); var labels = new Layer("ROTULOS-ISO");
        foreach (var l in new[] { pipes, stack, labels }) doc.Layers.Add(l);

        void Iso(Layer layer, (double X, double Y, double Z) a, (double X, double Y, double Z) b, (double U, double V) at)
        {
            var (u1, v1) = IsometricReader.Project(new P3(a.X, a.Y, a.Z));
            var (u2, v2) = IsometricReader.Project(new P3(b.X, b.Y, b.Z));
            doc.Entities.Add(new Line { Layer = layer, StartPoint = new XYZ(at.U + u1, at.V + v1, 0), EndPoint = new XYZ(at.U + u2, at.V + v2, 0) });
        }
        void Text(string value, (double U, double V) at, double u, double v, double rotation = 0) =>
            doc.Entities.Add(new TextEntity { Layer = labels, Value = value, InsertPoint = new XYZ(at.U + u, at.V + v, 0), Height = 60, Rotation = rotation });
        (double U, double V) P((double U, double V) at, double x, double y, double z)
        {
            var (u, v) = IsometricReader.Project(new P3(x, y, z));
            return (at.U + u, at.V + v);
        }
        void Leader((double U, double V) from, (double U, double V) to) =>
            doc.Entities.Add(new Line { Layer = labels, StartPoint = new XYZ(from.U, from.V, 0), EndPoint = new XYZ(to.U, to.V, 0) });

        // ---- Vivienda A: bajante BF-1, colector Ø110 de 3 m por el eje X, ramal del inodoro por el eje Y, lavabo en T.
        var a = (U: 20000.0, V: 0.0);
        Iso(stack, (0, 0, -1000), (0, 0, 1500), a);
        Iso(pipes, (0, 0, -450), (-1500, 0, -450), a);            // tramo 1 del colector (hasta la te del lavabo)
        Iso(pipes, (-1500, 0, -450), (-3000, 0, -450), a);        // tramo 2
        Iso(pipes, (-3000, 0, -450), (-3000, 1500, -450), a);     // ramal del inodoro (sin rótulo de pendiente)
        Iso(pipes, (-3000, 1500, -450), (-3000, 1500, 0), a);     // bajada del inodoro
        Iso(pipes, (-1500, 0, -450), (-1500, 800, -450), a);      // ramal del lavabo (acaba en la te: extremo libre)
        Iso(pipes, (-1500, 800, -450), (-1500, 800, 400), a);     // bajada del lavabo
        doc.Entities.Add(new Circle { Layer = pipes, Center = new XYZ(P(a, -3000, 1500, 0).U, P(a, -3000, 1500, 0).V, 0), Radius = 30 });
        doc.Entities.Add(new Circle { Layer = pipes, Center = new XYZ(P(a, -1500, 800, 400).U, P(a, -1500, 800, 400).V, 0), Radius = 30 });
        var wcTop = P(a, -3000, 1500, 0);
        Leader(wcTop, (wcTop.U - 500, wcTop.V + 400));
        Text("Desagüe Ø110  h=0,00 m", a, wcTop.U - 500 - a.U, wcTop.V + 400 - a.V);
        Text("INODORO", a, wcTop.U - 500 - a.U, wcTop.V + 400 - a.V + 90);
        var lavTop = P(a, -1500, 800, 400);
        Leader(lavTop, (lavTop.U - 400, lavTop.V + 300));
        Text("Desagüe Ø40  h=0,45 m", a, lavTop.U - 400 - a.U, lavTop.V + 300 - a.V);
        Text("LAVABO", a, lavTop.U - 400 - a.U, lavTop.V + 300 - a.V + 90);
        var mid1 = P(a, -750, 0, -450);
        Text("PVC Ø110 · 2 %", a, mid1.U - a.U - 200, mid1.V - a.V + 40, 30);
        var mid2 = P(a, -2250, 0, -450);
        Text("PVC Ø110 · 2 %", a, mid2.U - a.U - 200, mid2.V - a.V + 40, 30);
        var mid3 = P(a, -1500, 400, -450);
        Text("PVC Ø40 · 1 %", a, mid3.U - a.U + 40, mid3.V - a.V + 40, 150);
        Text("z=-0,45", a, 80, -520);
        Text("BF-1  Ø110 PVC", a, 150, 1200);
        Text("ISOMÉTRICO DE SANEAMIENTO - VIVIENDA A", a, -3000, -2500);

        // ---- Vivienda B, al lado: solo una bajante y un fregadero, sin cota «z=» (la altura sale de su «h=»).
        var b = (U: 32000.0, V: 0.0);
        Iso(stack, (0, 0, -1000), (0, 0, 1500), b);
        Iso(pipes, (0, 0, -400), (0, 2000, -400), b);
        Iso(pipes, (0, 2000, -400), (0, 2000, 500), b);
        var fTop = P(b, 0, 2000, 500);
        Leader(fTop, (fTop.U - 300, fTop.V + 300));
        Text("Desagüe Ø50  h=0,50 m", b, fTop.U - 300 - b.U, fTop.V + 300 - b.V);
        Text("FREGADERO", b, fTop.U - 300 - b.U, fTop.V + 300 - b.V + 90);
        Text("BF-2  Ø90", b, 150, 1200);
        Text("ISOMÉTRICO DE SANEAMIENTO - VIVIENDA B", b, -2000, -2500);

        // ---- Una planta en el mismo plano (líneas a 0° y 90° en una capa de tuberías): no es un isométrico.
        foreach (var (x1, y1, x2, y2) in new[] { (0.0, 0.0, 4000.0, 0.0), (4000.0, 0.0, 4000.0, 3000.0), (2000.0, 0.0, 2000.0, 1500.0) })
            doc.Entities.Add(new Line { Layer = pipes, StartPoint = new XYZ(x1, y1, 0), EndPoint = new XYZ(x2, y2, 0) });

        string file = Path.Combine(folder, "isometrico_saneamiento.dxf");
        using (var w = new DxfWriter(file, doc, false)) w.Write();
        return file;
    }

    public static void Run(Action<bool, string> check, string folder)
    {
        Console.WriteLine("2w) Desde isométrico: red 3D a partir de un isométrico de saneamiento");
        // Proyección e inversa.
        var p = new P3(1234, -567, 890);
        var (u, v) = IsometricReader.Project(p);
        check(IsometricReader.Lift(u, v, 890).DistanceTo(p) < 1e-6, "Isométrico: proyectar y volver a 3D con la cota conocida da el mismo punto");
        var x = IsometricReader.Vector(Math.Cos(Math.PI / 6) * 1000, Math.Sin(Math.PI / 6) * 1000);
        var y = IsometricReader.Vector(-Math.Cos(31 * Math.PI / 180) * 1000, Math.Sin(31 * Math.PI / 180) * 1000);
        var z = IsometricReader.Vector(0, -700);
        var d = IsometricReader.Vector(1000, 0);
        check(x.Direction == "eje X" && Math.Abs(x.Vector.X - 1000) < 1e-6 && y.Direction == "eje Y" && Math.Abs(y.Vector.Y - 1000) < 1e-6 &&
              z.Direction == "vertical" && Math.Abs(z.Vector.Z + 700) < 1e-6,
            "Isométrico: 30° = eje X, 150° (dibujado a 149°) = eje Y con su longitud, 90° = vertical");
        check(d.Direction == "diagonal" && Math.Abs(d.Vector.X + d.Vector.Y) < 1e-6 && Math.Abs(d.Vector.Z) < 1e-9,
            "Isométrico: una horizontal del papel es un tubo a 45° en planta");
        check(IsometricReader.ParseLevel("z=-0,45", false) == -450 && IsometricReader.ParseLevel("Desagüe Ø40 h=0,45 m", true) == 450 &&
              IsometricReader.ParseLevel("h=450 mm", true) == 450 && IsometricReader.ParseSlope("PVC Ø50 · 2 %") == 0.02 &&
              IsometricReader.ParseSlope("i = 15 ‰") == 0.015 && IsometricReader.ParseDiameter("PVC Ø110 · 2 %") == 110,
            "Isométrico: rótulos «z=-0,45», «h=0,45 m», «h=450 mm», «2 %», «15 ‰» y «Ø110»");

        check(MepKinds.Suggest("ROTULOS-ISO") == MepKind.NoImportar && MepKinds.Suggest("VERTICALES SANEAMIENTO") == MepKind.Tuberia,
            "Isométrico: la capa de rótulos no es tubería y la de la bajante sí");
        var file = Write(folder);
        var views = IsometricReader.Read(CadReader.Read(file));
        check(views.Count == 2 && views.Any(w => w.Title.EndsWith("VIVIENDA A")) && views.Any(w => w.Title.EndsWith("VIVIENDA B")),
            $"Isométrico: dos isométricos con su título; la planta a 0°/90° se ignora ({views.Count}: {string.Join(" | ", views.Select(w => w.Title))})");
        var va = views.FirstOrDefault(w => w.Title.EndsWith("VIVIENDA A"));
        var vb = views.FirstOrDefault(w => w.Title.EndsWith("VIVIENDA B"));
        if (va is null || vb is null) return;

        check(va.Stacks.Count == 1 && va.Stacks[0].Name == "BF-1" && va.Stacks[0].DiameterMm == 110 && Math.Abs(va.Stacks[0].Point.Z + 450) < 1,
            $"Vivienda A: bajante BF-1 Ø110 con la llegada a -450 mm («z=-0,45») ({string.Join(", ", va.Stacks)})");
        check(va.Gravity && va.Material == "PVC" && va.Layer == "SANEAMIENTO RESIDUALES", "Vivienda A: red por gravedad, PVC, en la capa de saneamiento");
        var wc = va.Fixtures.FirstOrDefault(f => f.Name == "INODORO");
        var lav = va.Fixtures.FirstOrDefault(f => f.Name == "LAVABO");
        check(wc is not null && Near(wc.Point, -3000, 1500, 0) && wc.DiameterMm == 110 && lav is not null && Near(lav.Point, -1500, 800, 450),
            $"Vivienda A: inodoro a (-3000, 1500) con su desagüe a h=0 y lavabo a (-1500, 800) a h=450 (el texto manda sobre los 400 dibujados) " +
            $"({wc?.Point}, {lav?.Point})");
        // Pendientes desde la bajante: 2 % en el colector (rótulo), 2 % en el ramal sin rótulo (la más repetida), 1 % en el del lavabo.
        bool Has(double x1, double y1, double z1, double x2, double y2, double z2, double? dia) => va.Pipes.Any(q =>
            (Near(q.Start, x1, y1, z1) && Near(q.End, x2, y2, z2) || Near(q.End, x1, y1, z1) && Near(q.Start, x2, y2, z2)) && (dia is null || q.DiameterMm == dia));
        check(Has(0, 0, -450, -1500, 0, -420, 110) && Has(-1500, 0, -420, -3000, 0, -390, 110),
            "Vivienda A: colector Ø110 subiendo al 2 % desde la bajante (-450 → -420 → -390)");
        check(Has(-3000, 0, -390, -3000, 1500, -360, 110) && Has(-3000, 1500, -360, -3000, 1500, 0, 110),
            "Vivienda A: ramal del inodoro al 2 % (sigue el rótulo del colector: mismo recorrido hasta la te) y Ø110 de su desagüe; bajada hasta h=0");
        check(Has(-1500, 0, -420, -1500, 800, -412, 40) && Has(-1500, 800, -412, -1500, 800, 450, 40),
            "Vivienda A: ramal del lavabo Ø40 al 1 % desde la te del colector y bajada hasta h=0,45");
        var pieces = va.StackPieces(3000);
        check(pieces.Count == 1 && Math.Abs(pieces[0].Start.Z + 750) < 1 && Math.Abs(pieces[0].End.Z - 2250) < 1 && pieces[0].DiameterMm == 110,
            "Vivienda A: trozo de bajante de la planta desde 300 mm bajo la llegada y con la altura de la planta (-750 → 2250)");

        var net = NetworkBuilder.Build(va.Pipes.Concat(pieces).Select((q, i) => new CadSegment { Layer = va.Layer, Start = q.Start, End = q.End, EntityIndex = i }),
            new NetworkBuilder.Settings { UnitToMm = 1, ToleranceMm = PlanDefaults.ToleranceMm, MinLengthMm = PlanDefaults.MinLengthMm, FlattenZ = false });
        check(net.Count(JunctionKind.Te) == 2 && net.Count(JunctionKind.Codo) == 3 && net.Count(JunctionKind.NoAdmitida) == 0,
            $"Vivienda A: el motor de uniones ve 2 tes (lavabo y llegada a la bajante) y 3 codos (esquina y dos bajadas) " +
            $"(tes {net.Count(JunctionKind.Te)}, codos {net.Count(JunctionKind.Codo)}, no admitidas {net.Count(JunctionKind.NoAdmitida)})");

        var sink = vb.Fixtures.FirstOrDefault();
        check(vb.Stacks.Count == 1 && vb.Stacks[0].Name == "BF-2" && vb.Stacks[0].DiameterMm == 90 && sink is not null && sink.Name == "FREGADERO" &&
              Near(sink.Point, 0, 2000, 500) && Math.Abs(vb.Stacks[0].Point.Z - (500 - 900 - 40)) < 1,
            $"Vivienda B sin «z=»: la altura sale del «h=0,50» del fregadero y el dibujo (llegada a -440 con el 2 %) ({vb.Stacks.FirstOrDefault()}, {sink?.Point})");
        check(vb.Assumed.Any(s => s.Contains("z=")) && vb.Assumed.Any(s => s.Contains("2 % SUPUESTO")),
            "Vivienda B: el informe dice que no hay cota «z=», de dónde sale la altura y que la pendiente (sin rótulo) es un 2 % SUPUESTO");
        RunDucts(check, folder);
        RunPaperAnchor(check, va);
        RunDiameterChange(check);
        IsoCoordinatesTests.Run(check, folder);
    }

    /// <summary>
    /// Isométrico de conductos (montante M-1, conducto 400x300, ramal Ø250 y bajada a un difusor) en el mismo plano que un
    /// isométrico de saneamiento: cada botón de ISO-REV lee solo lo suyo. Escribe «isometrico_conductos.dxf».
    /// </summary>
    public static string WriteDucts(string folder)
    {
        Directory.CreateDirectory(folder);
        var doc = new CadDocument();
        doc.Header.InsUnits = ACadSharp.Types.Units.UnitsType.Millimeters;
        var ducts = new Layer("CONDUCTOS IMPULSION"); var riser = new Layer("CONDUCTOS MONTANTE"); var pipes = new Layer("SANEAMIENTO RESIDUALES");
        var labels = new Layer("ROTULOS-ISO");
        foreach (var l in new[] { ducts, riser, pipes, labels }) doc.Layers.Add(l);
        (double U, double V) P((double U, double V) at, double x, double y, double z)
        {
            var (u, v) = IsometricReader.Project(new P3(x, y, z));
            return (at.U + u, at.V + v);
        }
        void Iso(Layer layer, (double U, double V) at, (double X, double Y, double Z) a, (double X, double Y, double Z) b)
        {
            var p = P(at, a.X, a.Y, a.Z); var q = P(at, b.X, b.Y, b.Z);
            doc.Entities.Add(new Line { Layer = layer, StartPoint = new XYZ(p.U, p.V, 0), EndPoint = new XYZ(q.U, q.V, 0) });
        }
        void Text(string value, (double U, double V) at, double rotation = 0) =>
            doc.Entities.Add(new TextEntity { Layer = labels, Value = value, InsertPoint = new XYZ(at.U, at.V, 0), Height = 60, Rotation = rotation });

        var c = (U: 0.0, V: 0.0);
        Iso(riser, c, (0, 0, 0), (0, 0, 3000));
        Iso(ducts, c, (0, 0, 2800), (2000, 0, 2800));
        Iso(ducts, c, (2000, 0, 2800), (4000, 0, 2800));
        Iso(ducts, c, (2000, 0, 2800), (2000, 2000, 2800));
        Iso(ducts, c, (2000, 2000, 2800), (2000, 2000, 2500));
        var m1 = P(c, 1000, 0, 2800); Text("400x300", (m1.U - 100, m1.V + 60), 30);
        var m3 = P(c, 3000, 0, 2800); Text("400x300", (m3.U - 100, m3.V + 60), 30);
        var m2 = P(c, 2000, 1000, 2800); Text("Ø250", (m2.U + 40, m2.V + 60), 150);
        var top = P(c, 2000, 2000, 2500);
        doc.Entities.Add(new Line { Layer = labels, StartPoint = new XYZ(top.U, top.V, 0), EndPoint = new XYZ(top.U - 400, top.V - 300, 0) });
        Text("h=2,50 m", (top.U - 400, top.V - 300));
        Text("DIFUSOR", (top.U - 400, top.V - 300 + 90));
        var arrival = P(c, 0, 0, 2800); Text("z=2,80", (arrival.U + 80, arrival.V - 80));
        Text("M-1  600x400", (arrival.U + 150, arrival.V + 500));
        Text("ISOMÉTRICO DE CLIMATIZACIÓN - ZONA 1", (c.U - 2000, c.V - 1500));

        // Saneamiento en el mismo plano (el botón Conductos no debe leerlo).
        var s = (U: 15000.0, V: 0.0);
        Iso(pipes, s, (0, 0, -400), (-2000, 0, -400));
        Iso(pipes, s, (-2000, 0, -400), (-2000, 0, 0));
        Text("ISOMÉTRICO DE SANEAMIENTO - ASEO", (s.U - 2000, s.V - 1500));

        string file = Path.Combine(folder, "isometrico_conductos.dxf");
        using (var w = new DxfWriter(file, doc, false)) w.Write();
        return file;
    }

    public static void RunDucts(Action<bool, string> check, string folder)
    {
        check(IsometricReader.ParseRect("400x300") == (400, 300) && IsometricReader.ParseRect("CONDUCTO 1200 × 400 mm") == (1200, 400) &&
              IsometricReader.ParseRect("h=2,50 m") is null && IsometricReader.ParseRect("Ø250") is null,
            "ISO-REV: medidas de conducto «400x300» y «1200 × 400»; «h=» y «Ø» no son ancho x alto");
        var drawing = CadReader.Read(WriteDucts(folder));
        var ductViews = IsometricReader.Read(drawing, k => k == MepKind.Conducto);
        var pipeViews = IsometricReader.Read(drawing, k => k == MepKind.Tuberia);
        check(ductViews.Count == 1 && ductViews[0].Title.EndsWith("ZONA 1") && pipeViews.Count == 1 && pipeViews[0].Title.EndsWith("ASEO"),
            $"ISO-REV: el botón Conductos solo ve el isométrico de clima y Tuberías solo el de saneamiento " +
            $"({string.Join(" | ", ductViews.Select(v => v.Title))} / {string.Join(" | ", pipeViews.Select(v => v.Title))})");
        if (ductViews.Count != 1) return;
        var v = ductViews[0];
        check(v.Kind == MepKind.Conducto && !v.Gravity && v.Pipes.All(p => p.SlopeRatio == 0) && v.Stacks.Count == 1 && v.Stacks[0].Name == "M-1"
              && Math.Abs(v.Stacks[0].Point.Z - 2800) < 1,
            $"ISO-REV conductos: sin pendiente; montante M-1 con la llegada a 2800 mm («z=2,80») ({string.Join(", ", v.Stacks)})");
        bool Has(double x1, double y1, double z1, double x2, double y2, double z2, double w, double? h) => v.Pipes.Any(q =>
            (Near(q.Start, x1, y1, z1) && Near(q.End, x2, y2, z2) || Near(q.End, x1, y1, z1) && Near(q.Start, x2, y2, z2)) && q.DiameterMm == w && q.HeightMm == h);
        check(Has(0, 0, 2800, 2000, 0, 2800, 400, 300) && Has(2000, 0, 2800, 4000, 0, 2800, 400, 300),
            "ISO-REV conductos: el principal 400x300, horizontal a 2800 mm");
        check(Has(2000, 0, 2800, 2000, 2000, 2800, 250, null) && Has(2000, 2000, 2800, 2000, 2000, 2500, 250, null),
            "ISO-REV conductos: el ramal Ø250 (redondo) y su bajada hasta el difusor a h=2,50");
        var diffuser = v.Fixtures.FirstOrDefault();
        check(diffuser is not null && diffuser.Name == "DIFUSOR" && Near(diffuser.Point, 2000, 2000, 2500),
            $"ISO-REV conductos: difusor al final de la bajada (extremo de abajo) a 2500 mm ({diffuser?.Point})");
        var pieces = v.StackPieces(3000);
        check(pieces.Count == 1 && pieces[0].IsStack, "ISO-REV conductos: el montante se modela en la planta");
    }

    /// <summary>
    /// Colocación con clic: da igual en qué punto de la bajante dibujada se haga clic, la red va a la llegada de la bajante
    /// tal como está en el papel; un clic lejos del isométrico se usa tal cual.
    /// </summary>
    private static void RunPaperAnchor(Action<bool, string> check, IsoView va)
    {
        var stack = va.PaperStacks.FirstOrDefault();
        check(va.PaperStacks.Count > 0 && stack.MaxY - stack.MinY > 100, $"ISO-REV clic: la bajante dibujada se guarda en el papel ({va.PaperStacks.Count})");
        var top = va.PaperAnchor((stack.X + 80, stack.MaxY - 10), 1);
        var middle = va.PaperAnchor((stack.X - 120, (stack.MinY + stack.MaxY) / 2), 1);
        check(top == va.PaperOrigin && middle == va.PaperOrigin,
            $"ISO-REV clic: arriba o en medio de la bajante, la red va a su llegada dibujada ({va.PaperOrigin})");
        var b = va.DrawingBox;
        check(va.PaperAnchor((b.MaxX + 50000, b.MaxY + 50000), 1) is null, "ISO-REV clic: un clic fuera del isométrico se usa tal cual");
    }

    /// <summary>
    /// Diámetros: dos tramos en línea del isométrico con distinto Ø (Ø110 y Ø90) siguen siendo dos, con una transición entre
    /// ellos; antes se fundían en uno y se perdía un diámetro (ISO-REV pasa el Ø de cada tramo como su ancho).
    /// </summary>
    private static void RunDiameterChange(Action<bool, string> check)
    {
        var segs = new[]
        {
            new CadSegment { Layer = "SANEAMIENTO", Start = new P3(0, 0, -450), End = new P3(1500, 0, -420), WidthMm = 110, EntityIndex = 0 },
            new CadSegment { Layer = "SANEAMIENTO", Start = new P3(1500, 0, -420), End = new P3(3000, 0, -390), WidthMm = 90, EntityIndex = 1 },
        };
        var net = NetworkBuilder.Build(segs, new NetworkBuilder.Settings { UnitToMm = 1, ToleranceMm = PlanDefaults.ToleranceMm, MinLengthMm = PlanDefaults.MinLengthMm, FlattenZ = false });
        check(net.Segments.Count == 2 && net.Junctions.Count(j => j.Kind == JunctionKind.Transicion) == 1,
            $"ISO-REV diámetros: Ø110 y Ø90 en línea quedan como dos tramos con su reducción ({net.Segments.Count} tramos, " +
            $"{string.Join(", ", net.Junctions.Select(j => j.Kind))})");
    }

    private static bool Near(P3 p, double x, double y, double z) => Math.Abs(p.X - x) < 2 && Math.Abs(p.Y - y) < 2 && Math.Abs(p.Z - z) < 2;
}
