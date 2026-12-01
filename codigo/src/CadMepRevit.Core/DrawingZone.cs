namespace CadMepRevit.Core;

/// <summary>
/// «Modelar solo una zona»: deja en el dibujo solo lo que cae dentro de un rectángulo dibujado en la vista de Revit.
/// El rectángulo está en las coordenadas de la vista (ejes X e Y del proyecto); <c>toZone</c> lleva un punto del dibujo
/// a esas coordenadas (con la posición del CAD en el proyecto: desplazamiento, giro y unidades), así que el CAD puede
/// estar movido o girado.
/// - Tramos (líneas, polilíneas, arcos aproximados): se recortan en el borde; lo de fuera no se modela.
/// - Círculos (bajantes) y bloques: entran si su centro o su punto de inserción está dentro.
/// - Dibujo de luminarias con líneas: entra si el centro de su caja está dentro.
/// - Textos, cotas, flechas y directrices no se tocan: solo sirven para leer medidas y pendientes de lo que se modela.
/// Las entidades que se quedan enteras fuera se apuntan en <see cref="CadDrawing.OutsideZone"/> para el informe.
/// Ver docs/ESPEC_PROYECTOS_INICIADOS_2026-12-01.md, apartado 5.
/// </summary>
public static class DrawingZone
{
    public sealed record Result(int SegmentsKept, int SegmentsClipped, int SegmentsRemoved, int CirclesRemoved,
                                int BlocksRemoved, int FixtureShapesRemoved)
    {
        public bool Empty { get; init; }
        public string Summary =>
            $"Zona: se modela solo lo que cae dentro del rectángulo dibujado. Tramos: {SegmentsKept} dentro " +
            $"({SegmentsClipped} recortados en el borde), {SegmentsRemoved} fuera; fuera también {CirclesRemoved} círculos, " +
            $"{BlocksRemoved} bloques y {FixtureShapesRemoved} piezas de luminarias dibujadas con líneas. " +
            "Los textos y cotas de todo el plano se siguen usando para leer medidas.";
    }

    public static Result Crop(CadDrawing d, Func<double, double, (double X, double Y)> toZone,
                              double minX, double minY, double maxX, double maxY)
    {
        if (maxX < minX) (minX, maxX) = (maxX, minX);
        if (maxY < minY) (minY, maxY) = (maxY, minY);
        bool Inside(double x, double y)
        {
            var (zx, zy) = toZone(x, y);
            return zx >= minX && zx <= maxX && zy >= minY && zy <= maxY;
        }

        var touched = new HashSet<int>();
        var kept = new HashSet<int>();

        // Tramos: recorte de Liang–Barsky en las coordenadas de la zona; el parámetro t vale igual en el dibujo
        // porque el paso entre ambos es afín (desplazamiento, giro y escala).
        int segKept = 0, segClipped = 0, segRemoved = 0;
        var segments = new List<CadSegment>(d.Segments.Count);
        foreach (var s in d.Segments)
        {
            touched.Add(s.EntityIndex);
            var (ax, ay) = toZone(s.Start.X, s.Start.Y);
            var (bx, by) = toZone(s.End.X, s.End.Y);
            if (!Clip(ax, ay, bx, by, minX, minY, maxX, maxY, out double t0, out double t1))
            {
                segRemoved++;
                continue;
            }
            kept.Add(s.EntityIndex);
            segKept++;
            if (t0 <= 1e-9 && t1 >= 1 - 1e-9) { segments.Add(s); continue; }
            segClipped++;
            var dir = s.End - s.Start;
            segments.Add(new CadSegment
            {
                Layer = s.Layer,
                Start = s.Start + dir * t0,
                End = s.Start + dir * t1,
                Source = s.Source,
                WidthMm = s.WidthMm,
                // Un arco recortado ya no es la curva entera: su esquina de codo deja de valer.
                ArcId = s.ArcId,
                ArcCorner = t0 <= 1e-9 && t1 >= 1 - 1e-9 ? s.ArcCorner : null,
                EntityIndex = s.EntityIndex
            });
        }
        d.Segments.Clear();
        d.Segments.AddRange(segments);

        int circlesRemoved = 0;
        foreach (var c in d.Circles.ToList())
        {
            touched.Add(c.EntityIndex);
            if (Inside(c.Center.X, c.Center.Y)) { kept.Add(c.EntityIndex); continue; }
            d.Circles.Remove(c);
            circlesRemoved++;
        }

        int blocksRemoved = 0;
        foreach (var b in d.Blocks.ToList())
        {
            touched.Add(b.EntityIndex);
            if (Inside(b.Position.X, b.Position.Y)) { kept.Add(b.EntityIndex); continue; }
            d.Blocks.Remove(b);
            blocksRemoved++;
        }

        int shapesRemoved = 0;
        foreach (var f in d.FixtureShapes.ToList())
        {
            touched.Add(f.EntityIndex);
            if (Inside((f.MinX + f.MaxX) / 2, (f.MinY + f.MaxY) / 2)) { kept.Add(f.EntityIndex); continue; }
            d.FixtureShapes.Remove(f);
            shapesRemoved++;
        }

        foreach (var i in touched)
            if (i != 0 && !kept.Contains(i)) d.OutsideZone.Add(i);

        return new Result(segKept, segClipped, segRemoved, circlesRemoved, blocksRemoved, shapesRemoved)
        {
            Empty = segKept == 0 && d.Circles.Count == 0 && d.Blocks.Count == 0 && d.FixtureShapes.Count == 0
        };
    }

    /// <summary>Recorte de Liang–Barsky de un segmento con un rectángulo. t0..t1: la parte que queda dentro.</summary>
    internal static bool Clip(double ax, double ay, double bx, double by,
                              double minX, double minY, double maxX, double maxY, out double t0, out double t1)
    {
        t0 = 0; t1 = 1;
        double dx = bx - ax, dy = by - ay;
        double[] p = { -dx, dx, -dy, dy };
        double[] q = { ax - minX, maxX - ax, ay - minY, maxY - ay };
        for (int i = 0; i < 4; i++)
        {
            if (Math.Abs(p[i]) < 1e-12)
            {
                if (q[i] < 0) return false;
                continue;
            }
            double r = q[i] / p[i];
            if (p[i] < 0) { if (r > t1) return false; if (r > t0) t0 = r; }
            else { if (r < t0) return false; if (r < t1) t1 = r; }
        }
        return t1 - t0 > 1e-9;
    }
}
