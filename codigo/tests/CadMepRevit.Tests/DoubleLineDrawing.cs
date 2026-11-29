using ACadSharp;
using ACadSharp.Entities;
using ACadSharp.Tables;
using CSMath;

/// <summary>
/// Dibuja recorridos A DOBLE LÍNEA (los dos bordes) para los planos sintéticos de conductos y bandejas: bordes a inglete
/// en los vértices, tramos de ancho variable (reducciones dibujadas como trapecio) y curvas de 90° dibujadas con dos
/// arcos concéntricos, como se dibujan las curvas de bandeja. Coordenadas en mm.
/// </summary>
public static class DoubleLineDrawing
{
    /// <summary>Un vértice del eje y el ancho del tramo que SALE de él (EndWidth: ancho al acabar, si cambia).</summary>
    public readonly record struct Node(double X, double Y, double Width, double EndWidth = double.NaN);

    public static void Line(CadDocument doc, Layer layer, (double X, double Y) a, (double X, double Y) b) =>
        doc.Entities.Add(new Line(new XYZ(a.X, a.Y, 0), new XYZ(b.X, b.Y, 0)) { Layer = layer });

    public static void Label(CadDocument doc, Layer layer, string text, double x, double y, double height = 120) =>
        doc.Entities.Add(new MText { Value = text, InsertPoint = new XYZ(x, y, 0), Height = height, Layer = layer, AlignmentPoint = new XYZ(1, 0, 0) });

    /// <summary>Los dos bordes de un recorrido; en cada vértice los bordes se cortan (inglete).</summary>
    public static void Run(CadDocument doc, Layer layer, params Node[] nodes)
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
            for (int i = 0; i + 1 < pts.Count; i++) Line(doc, layer, pts[i], pts[i + 1]);
        }
    }

    /// <summary>
    /// Recorrido en L que sube desde (x, y0) y gira 90° a la derecha a la altura y1 con una CURVA de radio (en el eje)
    /// <paramref name="radius"/>, hasta x1: rectas hasta los puntos de tangencia y dos arcos concéntricos (interior y exterior).
    /// </summary>
    public static void CurvedElbow(CadDocument doc, Layer layer, double x, double y0, double y1, double x1, double width, double radius)
    {
        double h = width / 2, cx = x + radius, cy = y1 - radius;
        Line(doc, layer, (x - h, y0), (x - h, cy)); Line(doc, layer, (x + h, y0), (x + h, cy));
        Line(doc, layer, (cx, y1 + h), (x1, y1 + h)); Line(doc, layer, (cx, y1 - h), (x1, y1 - h));
        foreach (double r in new[] { radius + h, radius - h })
            doc.Entities.Add(new Arc { Center = new XYZ(cx, cy, 0), Radius = r, StartAngle = Math.PI / 2, EndAngle = Math.PI, Layer = layer });
    }

    private static (double X, double Y) Cross(((double X, double Y) A, (double X, double Y) B) p, ((double X, double Y) A, (double X, double Y) B) q)
    {
        double d1x = p.B.X - p.A.X, d1y = p.B.Y - p.A.Y, d2x = q.B.X - q.A.X, d2y = q.B.Y - q.A.Y;
        double den = d1x * d2y - d1y * d2x;
        if (Math.Abs(den) < 1e-9) return p.B;                   // en línea: el mismo punto
        double t = ((q.A.X - p.A.X) * d2y - (q.A.Y - p.A.Y) * d2x) / den;
        return (p.A.X + t * d1x, p.A.Y + t * d1y);
    }
}
