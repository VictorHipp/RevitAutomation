using ACadSharp;
using ACadSharp.Entities;
using ACadSharp.IO;
using ACadSharp.Tables;
using CadMepRevit.Core;
using CSMath;

/// <summary>
/// Plano sintético con los codos de tubería que suelen dar problemas en Revit (ángulos no habituales, casi rectos, de más
/// de 90°, tramos cortos, cambio de diámetro en el codo, extremos que no coinciden, curva dibujada y saneamiento con
/// pendiente). Escribe «codos_dificiles.dxf» (copia en ejemplos/codos para probarlo dentro de Revit) y comprueba cómo lo
/// clasifica el núcleo. Coordenadas en mm; cada caso va en su columna de 5 m.
/// </summary>
public static class ElbowCaseTests
{
    private const string Water = "FONTANERIA_AF";
    private const string Sewer = "SANEAMIENTO_COLGADO";
    private const string Notes = "FONTANERIA_TEXTOS";

    public static string Write(string folder)
    {
        Directory.CreateDirectory(folder);
        var doc = new CadDocument();
        doc.Header.InsUnits = ACadSharp.Types.Units.UnitsType.Millimeters;
        var water = new Layer(Water);
        var sewer = new Layer(Sewer);
        var notes = new Layer(Notes);
        doc.Layers.Add(water); doc.Layers.Add(sewer); doc.Layers.Add(notes);
        static XYZ P(double x, double y) => new(x, y, 0);
        void Pipe(Layer layer, params (double X, double Y)[] points)
        {
            for (int i = 1; i < points.Length; i++)
                doc.Entities.Add(new Line(P(points[i - 1].X, points[i - 1].Y), P(points[i].X, points[i].Y)) { Layer = layer });
        }
        void Label(string text, double x, double y) =>
            doc.Entities.Add(new MText { Value = text, InsertPoint = P(x, y), Height = 100, Layer = notes, AlignmentPoint = new XYZ(1, 0, 0) });
        double Sin(double deg) => Math.Sin(deg * Math.PI / 180);
        double Cos(double deg) => Math.Cos(deg * Math.PI / 180);

        // 1) Control: esquina de 90° con tramos largos.
        Pipe(water, (0, 0), (0, 2000), (2000, 2000)); Label("DN32", 150, 1000);
        // 2) Dos codos seguidos con 120 mm entre ellos (Ø50): no cabe la pieza.
        Pipe(water, (5000, 0), (5000, 2000), (5120, 2000), (5120, 4000)); Label("DN50", 5150, 1000);
        // 3) Codo de 45°.
        Pipe(water, (10000, 0), (10000, 2000), (10000 + 2000 * Sin(45), 2000 + 2000 * Cos(45))); Label("DN32", 10150, 1000);
        // 4) Codo de 30°.
        Pipe(water, (15000, 0), (15000, 2000), (15000 + 2000 * Sin(30), 2000 + 2000 * Cos(30))); Label("DN32", 15150, 1000);
        // 5) Línea algo torcida: «codo» de 3°.
        Pipe(water, (20000, 0), (20000, 2000), (20000 + 2000 * Sin(3), 2000 + 2000 * Cos(3))); Label("DN32", 20150, 1000);
        // 6) Giro de 135° (vuelta casi atrás).
        Pipe(water, (25000, 0), (25000, 2000), (25000 + 2000 * Sin(135), 2000 + 2000 * Cos(135))); Label("DN32", 25150, 1000);
        // 7) Cambio de diámetro en el codo: Ø50 → Ø32.
        Pipe(water, (30000, 0), (30000, 2000)); Pipe(water, (30000, 2000), (32000, 2000));
        Label("DN50", 30150, 1000); Label("DN32", 31000, 2150);
        // 8) Ø160 en U con el tramo del medio de 400 mm (menos de 3 × Ø).
        Pipe(water, (35000, 0), (35000, 2000), (35400, 2000), (35400, 0)); Label("DN160", 34500, 1000);
        // 9) Esquina cuyos extremos no coinciden (8 mm, dentro de la tolerancia).
        Pipe(water, (40000, 0), (40000, 2000)); Pipe(water, (40008, 2000), (42000, 2000)); Label("DN32", 40150, 1000);
        // 10) Saneamiento colgado con pendiente del 2 % y un codo (flecha hacia la esquina).
        Pipe(sewer, (45000, 0), (45000, 3000), (48000, 3000)); Label("DN110", 47000, 3150);
        Label("i=2 %", 46500, 3500);
        foreach (var (a, b) in new[] { ((47500.0, 3300.0), (46500.0, 3300.0)), ((46500.0, 3300.0), (46750.0, 3400.0)), ((46500.0, 3300.0), (46750.0, 3200.0)) })
            doc.Entities.Add(new Line(P(a.Item1, a.Item2), P(b.Item1, b.Item2)) { Layer = notes });
        // 11) Codo dibujado como curva (radio 500 mm) entre dos rectas.
        Pipe(water, (50000, 0), (50000, 2000)); Pipe(water, (50500, 2500), (52500, 2500)); Label("DN32", 50150, 1000);
        doc.Entities.Add(new Arc { Center = P(50500, 2000), Radius = 500, StartAngle = Math.PI / 2, EndAngle = Math.PI, Layer = water });

        string path = Path.Combine(folder, "codos_dificiles.dxf");
        DxfWriter.Write(path, doc, false);
        return path;
    }

    public static void Run(Action<bool, string> check, string folder)
    {
        Console.WriteLine("2u) Codos difíciles (plano sintético codos_dificiles.dxf)");
        var drawing = CadReader.Read(Write(folder));
        var net = NetworkBuilder.Build(drawing.Segments, new NetworkBuilder.Settings());
        var elbows = net.Junctions.Where(j => j.Kind == JunctionKind.Codo).ToList();
        Junction? At(double x, double y) => elbows.FirstOrDefault(j => j.Point.DistanceTo(new P3(x, y, 0)) <= PlanDefaults.ToleranceMm);
        double Angle(double x, double y) => At(x, y) is { } j ? NetworkBuilder.BendAngleDeg(j, net) : double.NaN;
        List<string> Risks(double x, double y, double diameter) => At(x, y) is { } j
            ? ElbowRisks.Of(NetworkBuilder.BendAngleDeg(j, net), j.Ends.Select(e => (net.Segments[e.Segment].Length, diameter)))
            : new List<string> { "sin codo" };

        // 13 esquinas dibujadas: la de 3° se une sin codo (−1) y la de 135° se hace con dos codos (+1).
        check(elbows.Count == 13, $"Codos difíciles: 13 codos planificados ({elbows.Count})");
        check(Math.Abs(Angle(0, 2000) - 90) < 0.01 && Risks(0, 2000, 32).Count == 0, "Esquina de control: 90° sin riesgo");
        check(Risks(5000, 2000, 50).Contains("tramo corto para la pieza") && Risks(5120, 2000, 50).Contains("tramo corto para la pieza"),
            "Dos codos a 120 mm con Ø50: los dos con tramo corto");
        check(Math.Abs(Angle(10000, 2000) - 45) < 0.01 && Math.Abs(Angle(15000, 2000) - 30) < 0.01, "Codos de 45° y 30°");
        check(At(20000, 2000) is null && net.Junctions.Any(j => j.Kind == JunctionKind.EnLinea && j.Note == NetworkBuilder.NearlyStraightNote &&
            j.Point.DistanceTo(new P3(20000, 2000, 0)) <= PlanDefaults.ToleranceMm), "Línea torcida 3°: unión directa, sin codo");
        var sharp = elbows.Where(j => j.Point.DistanceTo(new P3(25000, 2000, 0)) < 1000).ToList();
        check(At(25000, 2000) is null && net.SharpTurnsSplit == 1 && sharp.Count == 2 &&
            sharp.All(j => Math.Abs(NetworkBuilder.BendAngleDeg(j, net) - 67.5) < 0.01) &&
            Math.Abs(sharp[0].Point.DistanceTo(sharp[1].Point) - NetworkBuilder.SplitTurnMinMm) < 0.01,
            "Giro de 135°: dos codos de 67,5° a 300 mm");
        check(At(30000, 2000) != null, "Cambio de diámetro en la esquina: sigue siendo un codo");
        check(Risks(35000, 2000, 160).Contains("tramo corto para la pieza"), "U de Ø160 con 400 mm en medio: tramo corto");
        check(At(40000, 2000) != null, "Extremos a 8 mm: se unen en un codo");
        check(net.Junctions.Count(j => j.Layer == Sewer && j.Kind == JunctionKind.Codo) == 1, "Saneamiento: un codo en su capa");
        check(net.FilletsCollapsed >= 1 && Math.Abs(Angle(50000, 2500) - 90) < 0.5, "Curva de radio 500: un codo de 90° en la esquina");
    }
}
