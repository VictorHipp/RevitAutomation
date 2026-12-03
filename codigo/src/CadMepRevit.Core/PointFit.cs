namespace CadMepRevit.Core;

/// <summary>Giro y desplazamiento que llevan unos puntos sobre otros: q = R(ángulo)·p + (Dx, Dy).</summary>
public sealed record RigidFit(double AngleDeg, double Dx, double Dy, int Hits, int Tried, double MedianError)
{
    public (double X, double Y) Apply((double X, double Y) p)
    {
        double a = AngleDeg * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
        return (c * p.X - s * p.Y + Dx, s * p.X + c * p.Y + Dy);
    }
}

/// <summary>
/// Encaje de puntos sueltos (los mecanismos de un isométrico) sobre los de un plano (sus bloques) cuando las coordenadas
/// de uno y otro no son las mismas: giro a cualquier ángulo y desplazamiento, sin escala ni simetría.
/// <list type="number">
/// <item>Búsqueda gruesa: cada grado, el desplazamiento con más puntos casados (<see cref="CadRegistration.FindOffset"/>,
/// con una tolerancia amplia porque el isométrico y el plano no coinciden al centímetro).</item>
/// <item>Ajuste fino (ICP): se emparejan los puntos con su bloque más cercano y se calcula el giro y desplazamiento de
/// mínimos cuadrados, cada vez con una tolerancia más estrecha.</item>
/// </list>
/// Las unidades son las de los puntos (pies en Revit, mm o m fuera); <paramref name="tolerance"/> en esas unidades.
/// </summary>
public static class PointFit
{
    public static RigidFit? Rigid(IReadOnlyList<(double X, double Y)> source, IReadOnlyList<(double X, double Y)> targets, double tolerance,
        double coarseStepDeg = 1)
    {
        if (source.Count < 3 || targets.Count < 3) return null;
        // 1 · Grueso: tolerancia el doble de la final.
        var reg = new CadRegistration(targets, 2 * tolerance);
        (int Hits, double Deg, double Dx, double Dy)? best = null;
        for (double deg = 0; deg < 360; deg += coarseStepDeg)
        {
            double a = deg * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
            var rotated = source.Select(p => (c * p.X - s * p.Y, s * p.X + c * p.Y)).ToList();
            if (reg.FindOffset(rotated) is { } off && (best is null || off.Hits > best.Value.Hits))
                best = (off.Hits, deg, off.Dx, off.Dy);
        }
        if (best is not { } b) return null;

        // 2 · Fino: emparejar con el más cercano y ajustar por mínimos cuadrados, estrechando la tolerancia.
        var fit = new RigidFit(b.Deg, b.Dx, b.Dy, 0, source.Count, double.MaxValue);
        foreach (double factor in new[] { 4.0, 3, 2, 1.5, 1, 1, 1 })
        {
            var pairs = Pairs(source, targets, fit, factor * tolerance);
            if (pairs.Count < 3) break;
            fit = Solve(pairs) with { Tried = source.Count };
        }
        var final = Pairs(source, targets, fit, tolerance);
        var errors = source.Select(p => Nearest(targets, fit.Apply(p)).Distance).OrderBy(d => d).ToList();
        return fit with { Hits = final.Count, MedianError = errors[errors.Count / 2] };
    }

    private static List<((double X, double Y) P, (double X, double Y) T)> Pairs(IReadOnlyList<(double X, double Y)> source,
        IReadOnlyList<(double X, double Y)> targets, RigidFit fit, double limit)
    {
        var list = new List<((double, double), (double, double))>();
        foreach (var p in source)
        {
            var (t, d) = Nearest(targets, fit.Apply(p));
            if (d <= limit) list.Add((p, t));
        }
        return list;
    }

    private static ((double X, double Y) Point, double Distance) Nearest(IReadOnlyList<(double X, double Y)> targets, (double X, double Y) q)
    {
        var best = targets[0];
        double bd = double.MaxValue;
        foreach (var t in targets)
        {
            double d = (t.X - q.X) * (t.X - q.X) + (t.Y - q.Y) * (t.Y - q.Y);
            if (d < bd) { bd = d; best = t; }
        }
        return (best, Math.Sqrt(bd));
    }

    /// <summary>Giro y desplazamiento de mínimos cuadrados entre parejas (Kabsch en 2D).</summary>
    private static RigidFit Solve(List<((double X, double Y) P, (double X, double Y) T)> pairs)
    {
        double px = pairs.Average(x => x.P.X), py = pairs.Average(x => x.P.Y);
        double tx = pairs.Average(x => x.T.X), ty = pairs.Average(x => x.T.Y);
        double sCross = 0, sDot = 0;
        foreach (var (p, t) in pairs)
        {
            double ax = p.X - px, ay = p.Y - py, bx = t.X - tx, by = t.Y - ty;
            sCross += ax * by - ay * bx;
            sDot += ax * bx + ay * by;
        }
        double angle = Math.Atan2(sCross, sDot), c = Math.Cos(angle), s = Math.Sin(angle);
        return new RigidFit(angle * 180 / Math.PI, tx - (c * px - s * py), ty - (s * px + c * py), pairs.Count, pairs.Count, 0);
    }
}
