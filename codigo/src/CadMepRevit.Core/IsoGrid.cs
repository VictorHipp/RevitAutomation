using System.Globalization;
using System.Text.RegularExpressions;

namespace CadMepRevit.Core;

/// <summary>
/// Rejilla de coordenadas dibujada en un isométrico: líneas rotuladas «X=-25», «Y=40» (o «x=12») a intervalos regulares,
/// en el plano del suelo de la planta. Dice qué coordenadas del plano de planta (normalmente metros) tiene cada punto
/// del suelo del isométrico, y desde qué lado está dibujado (hacia dónde va +X y +Y en el papel). Con ella la red se
/// coloca sola, en su sitio y girada, sin clic.
/// </summary>
public sealed class IsoGrid
{
    /// <summary>Punto del papel (unidades del dibujo) de la coordenada (0, 0).</summary>
    public (double X, double Y) Origin { get; init; }
    /// <summary>Vector del papel por cada unidad de coordenada en X (+1 en «X=») y en Y.</summary>
    public (double X, double Y) Ex { get; init; }
    public (double X, double Y) Ey { get; init; }
    /// <summary>Milímetros reales por unidad de coordenada (1000: las coordenadas están en metros).</summary>
    public double UnitMm { get; init; }
    public (double MinX, double MinY, double MaxX, double MaxY) Box { get; init; }
    public (double Min, double Max) RangeX { get; init; }
    public (double Min, double Max) RangeY { get; init; }
    public int Labels { get; init; }
    /// <summary>Mayor error del ajuste en los cruces de la rejilla (mm reales).</summary>
    public double ResidualMm { get; init; }
    public string Layer { get; init; } = "";
    /// <summary>Segmentos (índices en <see cref="CadDrawing.Segments"/>) que son líneas de la rejilla.</summary>
    public HashSet<int> GridSegments { get; } = new();

    /// <summary>Coordenadas (en unidades de la rejilla) de un punto del papel que está en el suelo.</summary>
    public (double X, double Y) ToCoords((double X, double Y) paper)
    {
        double det = Ex.X * Ey.Y - Ey.X * Ex.Y;
        double dx = paper.X - Origin.X, dy = paper.Y - Origin.Y;
        return ((dx * Ey.Y - Ey.X * dy) / det, (Ex.X * dy - Ex.Y * dx) / det);
    }

    public (double X, double Y) ToPaper(double x, double y) => (Origin.X + x * Ex.X + y * Ey.X, Origin.Y + x * Ex.Y + y * Ey.Y);

    /// <summary>Hacia dónde apunta +X en el papel (grados): dice desde qué lado se ha dibujado el isométrico.</summary>
    public double AngleXDeg => (Math.Atan2(Ex.Y, Ex.X) * 180 / Math.PI + 360) % 360;
    public bool Mirrored => Ex.X * Ey.Y - Ey.X * Ex.Y < 0;

    public string Describe() =>
        $"rejilla de coordenadas X {RangeX.Min:0.##}…{RangeX.Max:0.##}, Y {RangeY.Min:0.##}…{RangeY.Max:0.##} " +
        $"({Labels} rótulos, 1 unidad = {UnitMm:0.###} mm, +X hacia {AngleXDeg:0}° en el papel{(Mirrored ? ", en simetría" : "")}, ajuste ±{ResidualMm:0.#} mm)";
}

/// <summary>Busca las rejillas de coordenadas de un dibujo (ver <see cref="IsoGrid"/>).</summary>
public static class IsoGrids
{
    private static readonly Regex Label = new(@"^\s*([XY])\s*=\s*(-?\d+(?:[.,]\d+)?)\s*(m|mm)?\s*$", RegexOptions.IgnoreCase);

    private sealed record Labelled(char Axis, double Value, int Segment, (double X, double Y) A, (double X, double Y) B, CadText Text);

    /// <summary>
    /// Rejillas del dibujo: cada rótulo «X=…»/«Y=…» se asocia a la línea larga que acaba junto a él (o tras una marca
    /// corta en su prolongación); las líneas X y las Y que se cruzan forman una rejilla, que se ajusta por mínimos
    /// cuadrados. Se descarta si no es regular (error mayor de 20 mm).
    /// </summary>
    public static List<IsoGrid> Find(CadDrawing drawing)
    {
        double k = DrawingUnits.ToMillimeters(drawing.HeaderUnit ?? DrawingUnit.Milimetros);
        var texts = drawing.Texts.Where(t => Label.IsMatch(t.Value ?? "")).ToList();
        if (texts.Count < 4) return new List<IsoGrid>();
        var segments = drawing.Segments;
        var longOnes = Enumerable.Range(0, segments.Count).Where(i => Length(segments[i]) * k >= 900).ToList();
        var labelled = new List<Labelled>();
        foreach (var t in texts)
        {
            var m = Label.Match(t.Value);
            double value = double.Parse(m.Groups[2].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
            double h = t.Height > 0 ? t.Height : 50 / k;
            var c = (t.Center.X, t.Center.Y);
            double reach = Math.Max(12 * h, 700 / k), side = Math.Max(5 * h, 250 / k);
            int best = -1;
            double bestScore = double.MaxValue;
            foreach (int i in longOnes)
            {
                var s = segments[i];
                var a = (s.Start.X, s.Start.Y);
                var b = (s.End.X, s.End.Y);
                // El rótulo está pasado un extremo de la línea, en su prolongación (con un pequeño desvío lateral).
                double len = Dist(a, b);
                double ux = (b.Item1 - a.Item1) / len, uy = (b.Item2 - a.Item2) / len;
                double along = (c.Item1 - a.Item1) * ux + (c.Item2 - a.Item2) * uy;
                double across = Math.Abs(-(c.Item1 - a.Item1) * uy + (c.Item2 - a.Item2) * ux);
                double beyond = along < 0 ? -along : along > len ? along - len : 0;
                if (beyond <= 0 && Math.Min(Dist(c, a), Dist(c, b)) > side) continue;
                if (beyond > reach || across > side) continue;
                // Mejor la línea que sigue más allá del rótulo y la de su misma capa (una directriz o un tubo que pasan
                // cerca no son la línea de la rejilla).
                double score = across + 0.3 * beyond + (beyond <= 0 ? side : 0) +
                               (string.Equals(s.Layer, t.Layer, StringComparison.OrdinalIgnoreCase) ? 0 : 0.5 * side);
                if (score < bestScore) { bestScore = score; best = i; }
            }
            if (best < 0) continue;
            var seg = segments[best];
            labelled.Add(new Labelled(char.ToUpperInvariant(m.Groups[1].Value[0]), value, best, (seg.Start.X, seg.Start.Y), (seg.End.X, seg.End.Y), t));
        }

        // Una línea con dos rótulos del mismo eje (uno en cada extremo) cuenta una vez.
        labelled = labelled.GroupBy(l => (l.Axis, l.Segment)).Select(g => g.First()).ToList();
        // Rejillas: las líneas X y las Y que se cruzan dentro de ambas.
        int n = labelled.Count;
        var parent = Enumerable.Range(0, n).ToArray();
        int Root(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
        var crossings = new List<(int X, int Y, (double X, double Y) P)>();
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                if (labelled[i].Axis != 'X' || labelled[j].Axis != 'Y') continue;
                if (Intersect(labelled[i].A, labelled[i].B, labelled[j].A, labelled[j].B, 0.03) is not { } p) continue;
                crossings.Add((i, j, p));
                parent[Root(i)] = Root(j);
            }
        var grids = new List<IsoGrid>();
        foreach (var group in Enumerable.Range(0, n).GroupBy(Root))
        {
            var members = group.ToHashSet();
            var cross = crossings.Where(c => members.Contains(c.X)).ToList();
            int xs = members.Count(i => labelled[i].Axis == 'X'), ys = members.Count(i => labelled[i].Axis == 'Y');
            if (xs < 2 || ys < 2 || cross.Count < 4) continue;
            // paper = O + X·Ex + Y·Ey, por mínimos cuadrados.
            var rows = cross.Select(c => (X: labelled[c.X].Value, Y: labelled[c.Y].Value, P: c.P)).ToList();
            if (Fit(rows.Select(r => (r.X, r.Y, r.P.X)).ToList()) is not { } fx || Fit(rows.Select(r => (r.X, r.Y, r.P.Y)).ToList()) is not { } fy) continue;
            var grid = new IsoGrid
            {
                Ex = (fx.A, fy.A), Ey = (fx.B, fy.B), Origin = (fx.C, fy.C),
                UnitMm = Math.Sqrt(fx.A * fx.A + fy.A * fy.A) * k,
                Labels = members.Count,
                ResidualMm = rows.Max(r => Dist(r.P, (fx.A * r.X + fx.B * r.Y + fx.C, fy.A * r.X + fy.B * r.Y + fy.C))) * k,
                RangeX = (members.Where(i => labelled[i].Axis == 'X').Min(i => labelled[i].Value), members.Where(i => labelled[i].Axis == 'X').Max(i => labelled[i].Value)),
                RangeY = (members.Where(i => labelled[i].Axis == 'Y').Min(i => labelled[i].Value), members.Where(i => labelled[i].Axis == 'Y').Max(i => labelled[i].Value)),
                Layer = segments[labelled[members.First()].Segment].Layer,
                Box = (members.Min(i => Math.Min(labelled[i].A.X, labelled[i].B.X)), members.Min(i => Math.Min(labelled[i].A.Y, labelled[i].B.Y)),
                       members.Max(i => Math.Max(labelled[i].A.X, labelled[i].B.X)), members.Max(i => Math.Max(labelled[i].A.Y, labelled[i].B.Y)))
            };
            double ex = Math.Sqrt(grid.Ex.X * grid.Ex.X + grid.Ex.Y * grid.Ex.Y), ey = Math.Sqrt(grid.Ey.X * grid.Ey.X + grid.Ey.Y * grid.Ey.Y);
            // Una rejilla de verdad: los dos ejes con el mismo paso y un ajuste fino.
            if (ex <= 0 || Math.Abs(ex - ey) / ex > 0.02 || grid.ResidualMm > 20) continue;
            foreach (int i in members) grid.GridSegments.Add(labelled[i].Segment);
            grids.Add(grid);
        }
        return grids;
    }

    private static (double A, double B, double C)? Fit(List<(double X, double Y, double V)> rows)
    {
        // Ecuaciones normales de V = A·X + B·Y + C.
        double sxx = 0, sxy = 0, sx = 0, syy = 0, sy = 0, s1 = 0, sxv = 0, syv = 0, sv = 0;
        foreach (var (x, y, v) in rows)
        {
            sxx += x * x; sxy += x * y; sx += x; syy += y * y; sy += y; s1 += 1; sxv += x * v; syv += y * v; sv += v;
        }
        var m = new[,] { { sxx, sxy, sx }, { sxy, syy, sy }, { sx, sy, s1 } };
        var r = new[] { sxv, syv, sv };
        double Det(double[,] a) => a[0, 0] * (a[1, 1] * a[2, 2] - a[1, 2] * a[2, 1]) - a[0, 1] * (a[1, 0] * a[2, 2] - a[1, 2] * a[2, 0]) + a[0, 2] * (a[1, 0] * a[2, 1] - a[1, 1] * a[2, 0]);
        double d = Det(m);
        if (Math.Abs(d) < 1e-12) return null;
        double[] sol = new double[3];
        for (int c = 0; c < 3; c++)
        {
            var mc = (double[,])m.Clone();
            for (int row = 0; row < 3; row++) mc[row, c] = r[row];
            sol[c] = Det(mc) / d;
        }
        return (sol[0], sol[1], sol[2]);
    }

    private static (double X, double Y)? Intersect((double X, double Y) a, (double X, double Y) b, (double X, double Y) c, (double X, double Y) d, double margin)
    {
        double rx = b.X - a.X, ry = b.Y - a.Y, sx = d.X - c.X, sy = d.Y - c.Y;
        double den = rx * sy - ry * sx;
        if (Math.Abs(den) < 1e-12 * (rx * rx + ry * ry + sx * sx + sy * sy)) return null;
        double t = ((c.X - a.X) * sy - (c.Y - a.Y) * sx) / den;
        double u = ((c.X - a.X) * ry - (c.Y - a.Y) * rx) / den;
        if (t < -margin || t > 1 + margin || u < -margin || u > 1 + margin) return null;
        return (a.X + t * rx, a.Y + t * ry);
    }

    private static double Length(CadSegment s) => Dist((s.Start.X, s.Start.Y), (s.End.X, s.End.Y));
    private static double Dist((double X, double Y) a, (double X, double Y) b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
