using ACadSharp;
using ACadSharp.Entities;
using ACadSharp.IO;
using ACadSharp.Tables;
using CadMepRevit.Core;
using CSMath;

/// <summary>
/// Plano sintético de conductos A DOBLE LÍNEA, como en los planos de climatización: cada tramo con sus dos bordes, esquinas
/// a inglete y reducciones dibujadas como trapecio (concéntricas o excéntricas, con un lado recto). Rótulos «600x300» y
/// «Ø300». Escribe «conductos_dificiles.dxf» (copia en ejemplos/conductos para probarlo dentro de Revit con el botón
/// Conductos). Coordenadas en mm; cada caso en su columna de 8 m.
/// </summary>
public static class DuctCaseTests
{
    private const string Rect = "CLIMA_IMPULSION";
    private const string Round = "CLIMA_REDONDO";
    private const string Notes = "CLIMA_TEXTOS";

    /// <summary>Un vértice del eje y el ancho del tramo que SALE de él (el último no se usa).</summary>
    private readonly record struct Node(double X, double Y, double Width, double EndWidth = double.NaN);

    public static string Write(string folder)
    {
        Directory.CreateDirectory(folder);
        var doc = new CadDocument();
        doc.Header.InsUnits = ACadSharp.Types.Units.UnitsType.Millimeters;
        var rect = new Layer(Rect); var round = new Layer(Round); var notes = new Layer(Notes);
        doc.Layers.Add(rect); doc.Layers.Add(round); doc.Layers.Add(notes);

        void Line(Layer layer, (double X, double Y) a, (double X, double Y) b) =>
            doc.Entities.Add(new Line(new XYZ(a.X, a.Y, 0), new XYZ(b.X, b.Y, 0)) { Layer = layer });
        void Label(string text, double x, double y) =>
            doc.Entities.Add(new MText { Value = text, InsertPoint = new XYZ(x, y, 0), Height = 120, Layer = notes, AlignmentPoint = new XYZ(1, 0, 0) });

        // Dibuja los dos bordes de un recorrido. Tramo i: de nodes[i] a nodes[i+1], ancho nodes[i].Width al empezar y
        // nodes[i].EndWidth (o el mismo) al acabar; así una reducción es un tramo corto de ancho variable. En cada vértice
        // los bordes se cortan (inglete). Devuelve el eje para poner los rótulos.
        void Duct(Layer layer, params Node[] nodes)
        {
            int n = nodes.Length - 1;
            var left = new List<((double X, double Y) A, (double X, double Y) B)>();
            var right = new List<((double X, double Y) A, (double X, double Y) B)>();
            for (int i = 0; i < n; i++)
            {
                var (a, b) = (nodes[i], nodes[i + 1]);
                double dx = b.X - a.X, dy = b.Y - a.Y, len = Math.Sqrt(dx * dx + dy * dy);
                double nx = -dy / len, ny = dx / len;
                double w0 = a.Width / 2, w1 = (double.IsNaN(a.EndWidth) ? a.Width : a.EndWidth) / 2;
                left.Add(((a.X + nx * w0, a.Y + ny * w0), (b.X + nx * w1, b.Y + ny * w1)));
                right.Add(((a.X - nx * w0, a.Y - ny * w0), (b.X - nx * w1, b.Y - ny * w1)));
            }
            foreach (var edge in new[] { left, right })
            {
                var pts = new List<(double X, double Y)> { edge[0].A };
                for (int i = 0; i + 1 < edge.Count; i++) pts.Add(Cross(edge[i], edge[i + 1]));
                pts.Add(edge[^1].B);
                for (int i = 0; i + 1 < pts.Count; i++) Line(layer, pts[i], pts[i + 1]);
            }
        }
        static (double X, double Y) Cross(((double X, double Y) A, (double X, double Y) B) p, ((double X, double Y) A, (double X, double Y) B) q)
        {
            double d1x = p.B.X - p.A.X, d1y = p.B.Y - p.A.Y, d2x = q.B.X - q.A.X, d2y = q.B.Y - q.A.Y;
            double den = d1x * d2y - d1y * d2x;
            if (Math.Abs(den) < 1e-9) return p.B;                   // en línea: el mismo punto
            double t = ((q.A.X - p.A.X) * d2y - (q.A.Y - p.A.Y) * d2x) / den;
            return (p.A.X + t * d1x, p.A.Y + t * d1y);
        }
        double Sin(double deg) => Math.Sin(deg * Math.PI / 180);
        double Cos(double deg) => Math.Cos(deg * Math.PI / 180);

        // 1) Control: codo de 90° de 600x300.
        Duct(rect, new(0, 0, 600), new(0, 3000, 600), new(3000, 3000, 600)); Label("600x300", 450, 1500);
        // 2) Reducción concéntrica en línea: 600x300 → 400x300 (trapecio de 300 mm).
        Duct(rect, new(8000, 0, 600), new(8000, 3000, 600, 400), new(8000, 3300, 400), new(8000, 6300, 400));
        Label("600x300", 8450, 1500); Label("400x300", 8350, 4800);
        // 3) Reducción EXCÉNTRICA (lado izquierdo recto): 600x300 → 400x300; el eje se desplaza 100 mm.
        Duct(rect, new(16000, 0, 600), new(16000, 3000, 600, 400), new(15900, 3300, 400), new(15900, 6300, 400));
        Label("600x300", 16450, 1500); Label("400x300", 16250, 4800);
        // 4) Cambio solo de alto (mismo ancho en planta, lo dicen los rótulos): 400x300 → 400x200.
        Duct(rect, new(24000, 0, 400), new(24000, 3000, 400)); Duct(rect, new(24000, 3000, 400), new(24000, 6000, 400));
        Label("400x300", 24350, 1500); Label("400x200", 24350, 4500);
        // 5) Rectangular → redondo: 400x300 → Ø300 (cambio de forma).
        Duct(rect, new(32000, 0, 400), new(32000, 3000, 400, 300), new(32000, 3300, 300), new(32000, 6300, 300));
        Label("400x300", 32350, 1500); Label("Ø300", 32300, 4800);
        // 6) Codo con cambio de tamaño en la esquina: 600x300 → 400x300.
        Duct(rect, new(40000, 0, 600), new(40000, 3000, 400), new(43000, 3000, 400)); Label("600x300", 40450, 1500); Label("400x300", 41500, 3350);
        // 7) Te con reducción del principal: 800x300 → derivación 300x200 → sigue 500x300.
        Duct(rect, new(48000, 0, 800), new(48000, 3000, 800, 500), new(48000, 3300, 500), new(48000, 6300, 500));
        Duct(rect, new(48400, 1500, 300), new(51000, 1500, 300));
        Label("800x300", 47100, 800); Label("500x300", 48400, 4800); Label("300x200", 49500, 1800);
        // 8) Reducción pegada a un codo (250 mm entre ellos).
        Duct(rect, new(56000, 0, 600), new(56000, 3000, 600, 400), new(56000, 3300, 400), new(56000, 3550, 400), new(59000, 3550, 400));
        Label("600x300", 56450, 1500); Label("400x300", 57500, 3900);
        // 9) Codo de 45°.
        Duct(rect, new(64000, 0, 400), new(64000, 3000, 400), new(64000 + 3000 * Sin(45), 3000 + 3000 * Cos(45), 400)); Label("400x300", 64350, 1500);
        // 10) Giro de 135°.
        Duct(rect, new(72000, 0, 400), new(72000, 3000, 400), new(72000 + 3000 * Sin(135), 3000 + 3000 * Cos(135), 400)); Label("400x300", 72350, 1500);
        // 11) Redondo: reducción Ø300 → Ø200 y codo de 90°.
        Duct(round, new(80000, 0, 300), new(80000, 3000, 300, 200), new(80000, 3300, 200), new(80000, 5300, 200), new(82500, 5300, 200));
        Label("Ø300", 80300, 1500); Label("Ø200", 80250, 4300);

        string path = Path.Combine(folder, "conductos_dificiles.dxf");
        DxfWriter.Write(path, doc, false);
        return path;
    }

    public static void Run(Action<bool, string> check, string folder)
    {
        Console.WriteLine("2v) Conductos difíciles (plano sintético conductos_dificiles.dxf, doble línea)");
        var drawing = CadReader.Read(Write(folder));
        check(drawing.Segments.Count(s => s.Layer == Rect) >= 50 && drawing.Segments.Count(s => s.Layer == Round) >= 8,
            $"Conductos difíciles: plano escrito con sus bordes ({drawing.Segments.Count} líneas)");

        // Ejes desde la doble línea y red, como el planificador (sin Revit).
        var input = LayerPlanning.NetworkInput(LayerPlanning.ByLayer(drawing),
            new[] { (Rect, MepKind.Conducto, true), (Round, MepKind.Conducto, true) }, 1, PlanDefaults.ToleranceMm, null);
        var net = NetworkBuilder.Build(input, new NetworkBuilder.Settings());
        bool Near(P3 p, double x, double y, double d = 30) => p.DistanceTo(new P3(x, y, 0)) <= d;
        var concentric = net.Junctions.SingleOrDefault(j => j.Kind == JunctionKind.Transicion && Near(j.Point, 8000, 3150, 120));
        check(concentric != null && concentric.Ends.All(e => (e.AtStart ? net.Segments[e.Segment].Start : net.Segments[e.Segment].End).X is > 7999 and < 8001),
            "Reducción concéntrica a doble línea: una transición con los dos ejes en línea");
        var small = net.Segments.Where(s => s.WidthMm is > 390 and < 410 && Math.Abs(s.Start.X - 15900) < 1 && Math.Abs(s.End.X - 15900) < 1).ToList();
        var eccentric = net.Junctions.SingleOrDefault(j => j.Kind == JunctionKind.Transicion && Math.Abs(j.Point.X - 15950) < 20);
        check(small.Count == 1 && eccentric is { Ends.Count: 2 } && eccentric.Ends.Any(e => e.Segment == small[0].Index),
            "Reducción EXCÉNTRICA: el tramo pequeño sigue recto (x = 15900) y una transición lo une al grande, desplazado 100 mm");

        // Partir un tramo (cambio de medida que solo dicen los rótulos): encuentro en línea y lo que llegaba al final pasa al trozo nuevo.
        var run = NetworkBuilder.Build([new CadSegment { Layer = "C", Start = new(0, 0, 0), End = new(4000, 0, 0) },
                                         new CadSegment { Layer = "C", Start = new(4000, 0, 0), End = new(4000, 3000, 0) }], new());
        int first = run.Segments.Single(s => s.End.X > 3999 && s.Start.X < 1).Index;
        int piece = NetworkBuilder.SplitSegment(run, first, new P3(2000, 5, 0));
        check(run.Segments.Count == 3 && run.Segments[first].End == new P3(2000, 0, 0) && run.Segments[piece].End == new P3(4000, 0, 0) &&
              run.Junctions.Any(j => j.Kind == JunctionKind.EnLinea && j.Ends.Contains((first, false)) && j.Ends.Contains((piece, true))) &&
              run.Junctions.Any(j => j.Kind == JunctionKind.Codo && j.Ends.Contains((piece, false))),
            "Partir un tramo: queda un encuentro en línea y el codo del final pasa al trozo nuevo");
    }
}
