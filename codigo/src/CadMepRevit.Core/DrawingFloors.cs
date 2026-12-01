using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CadMepRevit.Core;

/// <summary>Un dibujo aparte dentro del plano: una planta o un esquema, leyenda, cuadro…</summary>
public sealed class DrawingGroup
{
    /// <summary>Caja que ocupa, en unidades del dibujo.</summary>
    public double MinX { get; init; }
    public double MinY { get; init; }
    public double MaxX { get; init; }
    public double MaxY { get; init; }
    public int Segments { get; init; }
    public int Blocks { get; init; }
    public int Circles { get; init; }
    /// <summary>Planta (se elige una); si no, dibujo aparte (esquema, leyenda…) que no se modela.</summary>
    public bool IsFloor { get; set; }
    public string Name { get; set; } = "";
    /// <summary>De dónde sale el nombre («título del plano», «etiquetas de sala», «posición»).</summary>
    public string NameSource { get; set; } = "";
    /// <summary>Orden de la planta (sótano −1, baja 0, primera 1…, cubierta 1000), si el nombre lo dice.</summary>
    public double? Order { get; set; }
    /// <summary>Marco de la planta (líneas largas que la rodean), si lo tiene: sirve para alinear plantas entre sí.</summary>
    public (double MinX, double MinY, double MaxX, double MaxY)? Frame { get; init; }
    public double Width => MaxX - MinX;
    public double Height => MaxY - MinY;
    public double Area => Width * Height;
}

/// <summary>
/// Planos con VARIAS PLANTAS dibujadas en el mismo espacio modelo (apiladas, en fila o en cuadrícula), a menudo con
/// esquemas de principio, leyendas y cuadros al lado. Se separan por el espacio vacío que hay entre ellas:
/// - Plantas: los dibujos grandes (al menos 1/3 del mayor y 8 m de lado). Se elige una; las demás no se modelan.
/// - Dibujos aparte más pequeños (esquemas, leyendas, cuadros): nunca se modelan; el informe los lista.
/// El nombre de cada planta sale de su título («Baja», «Primera», «Planta 2», «Sótano», «Cubierta», «N01»…), de las
/// etiquetas de sala o, si no hay, de su posición. Para colocar una planta encima de otra (un solo vínculo del CAD para
/// todo el edificio) se alinean por los ejes de la rejilla (mismas etiquetas A, B, 1, 2…) o por su marco.
/// Ver docs/ESPEC_PROYECTOS_INICIADOS_2026-12-01.md, apartado 5.
/// </summary>
public static class DrawingFloors
{
    /// <summary>Dos dibujos separados por menos de esto son el mismo (mm).</summary>
    public const double JoinMm = 3000;
    /// <summary>Una planta mide al menos esto de lado (mm) y es al menos esta fracción del dibujo mayor.</summary>
    public const double MinFloorSideMm = 8000;
    public const double MinFloorShare = 0.35;
    /// <summary>
    /// Con UNA sola planta, los dibujos aparte solo se quitan si la planta mide al menos esto de lado (mm): en un plano
    /// pequeño (un ejemplo, un detalle) los trozos separados suelen ser parte de lo que hay que modelar.
    /// </summary>
    public const double MinPlanSideToDropApartMm = 20000;

    public static List<DrawingGroup> Detect(CadDrawing d, double unitToMm)
    {
        var pts = new List<(double X, double Y)>();
        foreach (var s in d.Segments) { pts.Add((s.Start.X, s.Start.Y)); pts.Add((s.End.X, s.End.Y)); }
        foreach (var c in d.Circles) pts.Add((c.Center.X, c.Center.Y));
        foreach (var b in d.Blocks) pts.Add((b.Position.X, b.Position.Y));
        foreach (var f in d.FixtureShapes) pts.Add(((f.MinX + f.MaxX) / 2, (f.MinY + f.MaxY) / 2));
        if (pts.Count == 0) return new List<DrawingGroup>();

        // Rejilla de ocupación (celdas de 1 m o más si el plano es enorme), sin los restos más lejanos.
        double Pct(IEnumerable<double> v, double q) { var a = v.OrderBy(x => x).ToList(); return a[(int)Math.Clamp(q * (a.Count - 1), 0, a.Count - 1)]; }
        double x0 = Pct(pts.Select(p => p.X), 0.001), x1 = Pct(pts.Select(p => p.X), 0.999);
        double y0 = Pct(pts.Select(p => p.Y), 0.001), y1 = Pct(pts.Select(p => p.Y), 0.999);
        double k = unitToMm <= 0 ? 1 : unitToMm;
        double cell = Math.Max(1000 / k, Math.Max(x1 - x0, y1 - y0) / 1500);
        if (cell <= 0) cell = 1;
        x0 -= cell; y0 -= cell; x1 += cell; y1 += cell;
        int nx = (int)Math.Ceiling((x1 - x0) / cell) + 1, ny = (int)Math.Ceiling((y1 - y0) / cell) + 1;
        var occ = new bool[nx, ny];
        bool Cell(double x, double y, out int i, out int j)
        {
            i = (int)Math.Floor((x - x0) / cell); j = (int)Math.Floor((y - y0) / cell);
            return i >= 0 && j >= 0 && i < nx && j < ny;
        }
        foreach (var (x, y) in pts) if (Cell(x, y, out int i, out int j)) occ[i, j] = true;
        foreach (var s in d.Segments)
        {
            double len = s.Start.DistanceTo(s.End);
            int n = (int)Math.Ceiling(len / cell);
            if (n > 4000) continue;
            for (int t = 1; t < n; t++)
                if (Cell(s.Start.X + (s.End.X - s.Start.X) * t / n, s.Start.Y + (s.End.Y - s.Start.Y) * t / n, out int i, out int j)) occ[i, j] = true;
        }

        // Grupos: celdas ocupadas a menos de JoinMm unas de otras.
        int reach = Math.Max(1, (int)Math.Ceiling(JoinMm / k / cell));
        var label = new int[nx, ny];
        int groups = 0;
        for (int i = 0; i < nx; i++)
            for (int j = 0; j < ny; j++)
            {
                if (!occ[i, j] || label[i, j] != 0) continue;
                groups++;
                var queue = new Queue<(int, int)>();
                queue.Enqueue((i, j)); label[i, j] = groups;
                while (queue.Count > 0)
                {
                    var (ci, cj) = queue.Dequeue();
                    for (int di = -reach; di <= reach; di++)
                        for (int dj = -reach; dj <= reach; dj++)
                        {
                            int ni = ci + di, nj = cj + dj;
                            if (ni < 0 || nj < 0 || ni >= nx || nj >= ny || !occ[ni, nj] || label[ni, nj] != 0) continue;
                            label[ni, nj] = groups;
                            queue.Enqueue((ni, nj));
                        }
                }
            }
        if (groups == 0) return new List<DrawingGroup>();

        // Caja exacta de cada grupo (por los puntos que caen en sus celdas) y lo que contiene.
        var box = new (double MinX, double MinY, double MaxX, double MaxY, int Seg, int Blk, int Cir)[groups + 1];
        for (int g = 1; g <= groups; g++) box[g] = (double.MaxValue, double.MaxValue, double.MinValue, double.MinValue, 0, 0, 0);
        int GroupOf(double x, double y) => Cell(x, y, out int i, out int j) ? label[i, j] : 0;
        void Grow(int g, double x, double y)
        {
            if (g == 0) return;
            var b = box[g];
            box[g] = (Math.Min(b.MinX, x), Math.Min(b.MinY, y), Math.Max(b.MaxX, x), Math.Max(b.MaxY, y), b.Seg, b.Blk, b.Cir);
        }
        foreach (var s in d.Segments)
        {
            int g = GroupOf((s.Start.X + s.End.X) / 2, (s.Start.Y + s.End.Y) / 2);
            if (g == 0) g = GroupOf(s.Start.X, s.Start.Y);
            if (g == 0) continue;
            Grow(g, s.Start.X, s.Start.Y); Grow(g, s.End.X, s.End.Y);
            box[g].Seg++;
        }
        foreach (var c in d.Circles) { int g = GroupOf(c.Center.X, c.Center.Y); Grow(g, c.Center.X, c.Center.Y); if (g > 0) box[g].Cir++; }
        foreach (var b in d.Blocks) { int g = GroupOf(b.Position.X, b.Position.Y); Grow(g, b.Position.X, b.Position.Y); if (g > 0) box[g].Blk++; }
        foreach (var f in d.FixtureShapes)
        {
            int g = GroupOf((f.MinX + f.MaxX) / 2, (f.MinY + f.MaxY) / 2);
            Grow(g, f.MinX, f.MinY); Grow(g, f.MaxX, f.MaxY);
        }

        // Grupos que se solapan (un dibujo dentro del marco de otro) son el mismo.
        var list = Enumerable.Range(1, groups).Where(g => box[g].MinX <= box[g].MaxX)
            .Select(g => box[g]).ToList();
        bool merged = true;
        while (merged)
        {
            merged = false;
            for (int a = 0; a < list.Count && !merged; a++)
                for (int b = a + 1; b < list.Count && !merged; b++)
                {
                    var p = list[a]; var q = list[b];
                    if (p.MinX > q.MaxX || q.MinX > p.MaxX || p.MinY > q.MaxY || q.MinY > p.MaxY) continue;
                    list[a] = (Math.Min(p.MinX, q.MinX), Math.Min(p.MinY, q.MinY), Math.Max(p.MaxX, q.MaxX), Math.Max(p.MaxY, q.MaxY),
                               p.Seg + q.Seg, p.Blk + q.Blk, p.Cir + q.Cir);
                    list.RemoveAt(b);
                    merged = true;
                }
        }

        var result = list.Select(b => new DrawingGroup
        {
            MinX = b.MinX, MinY = b.MinY, MaxX = b.MaxX, MaxY = b.MaxY, Segments = b.Seg, Blocks = b.Blk, Circles = b.Cir,
            Frame = FrameOf(d, b.MinX, b.MinY, b.MaxX, b.MaxY)
        }).ToList();
        double maxArea = result.Max(g => g.Area);
        double minSide = MinFloorSideMm / k;
        foreach (var g in result)
            g.IsFloor = g.Area >= MinFloorShare * maxArea && Math.Min(g.Width, g.Height) >= minSide && g.Segments + g.Blocks + g.Circles > 0;
        // Sin ninguna planta (dibujos pequeños, como los casos de prueba separados): no es un plano de plantas y no se toca.
        if (!result.Any(g => g.IsFloor)) return new List<DrawingGroup>();
        Name(d, result, k);
        // De arriba abajo y de izquierda a derecha, como se leen en el plano.
        return result.OrderByDescending(g => g.IsFloor).ThenByDescending(g => Math.Round(g.MaxY / (minSide * 2)))
                     .ThenBy(g => g.MinX).ToList();
    }

    /// <summary>Marco: caja de las líneas rectas largas (al menos 60 % del lado) que hay en el grupo, si la hay.</summary>
    private static (double, double, double, double)? FrameOf(CadDrawing d, double minX, double minY, double maxX, double maxY)
    {
        double w = maxX - minX, h = maxY - minY, tol = Math.Max(w, h) * 0.002;
        var longOnes = d.Segments.Where(s =>
            Math.Min(s.Start.X, s.End.X) >= minX - tol && Math.Max(s.Start.X, s.End.X) <= maxX + tol &&
            Math.Min(s.Start.Y, s.End.Y) >= minY - tol && Math.Max(s.Start.Y, s.End.Y) <= maxY + tol &&
            ((Math.Abs(s.Start.Y - s.End.Y) <= tol && Math.Abs(s.End.X - s.Start.X) >= 0.6 * w) ||
             (Math.Abs(s.Start.X - s.End.X) <= tol && Math.Abs(s.End.Y - s.Start.Y) >= 0.6 * h))).ToList();
        bool hasH = longOnes.Any(s => Math.Abs(s.Start.Y - s.End.Y) <= tol), hasV = longOnes.Any(s => Math.Abs(s.Start.X - s.End.X) <= tol);
        if (!hasH || !hasV) return null;
        return (longOnes.Min(s => Math.Min(s.Start.X, s.End.X)), longOnes.Min(s => Math.Min(s.Start.Y, s.End.Y)),
                longOnes.Max(s => Math.Max(s.Start.X, s.End.X)), longOnes.Max(s => Math.Max(s.Start.Y, s.End.Y)));
    }

    private static readonly Regex FloorWord = new(
        @"^(?:PLANTA|PL\.?|NIVEL|PISO|FLOOR|LEVEL)?\s*(?<w>SEMI\s*-?\s*SOTANO|SOTANO\s*-?\d*|BAJA|BAJO\s+CUBIERTA|ENTRESUELO|ENTREPLANTA|" +
        @"PRIMERA|SEGUNDA|TERCERA|CUARTA|QUINTA|SEXTA|SEPTIMA|OCTAVA|NOVENA|DECIMA|CUBIERTA|ATICO|SOBREATICO|" +
        @"[-+]?\d{1,2}\s*[ªºA]?|[PNS]\s*[-+]?\d{1,2})(?:\s*\(.*\))?$", RegexOptions.CultureInvariant);

    /// <summary>Texto en mayúsculas, sin acentos ni espacios dobles.</summary>
    public static string Normalize(string s)
    {
        var sb = new StringBuilder();
        foreach (var ch in (s ?? "").Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch);
        return Regex.Replace(sb.ToString().ToUpperInvariant().Replace('_', ' '), @"\s+", " ").Trim();
    }

    /// <summary>Orden de una planta por su nombre: sótano −1 (sótano 2 → −2), baja 0, primera 1…, cubierta 1000.</summary>
    public static double? Order(string name)
    {
        string n = Normalize(name);
        if (n.Length == 0) return null;
        var m = FloorWord.Match(n);
        string w = m.Success ? m.Groups["w"].Value : n;
        string[] ordinals = { "BAJA", "PRIMERA", "SEGUNDA", "TERCERA", "CUARTA", "QUINTA", "SEXTA", "SEPTIMA", "OCTAVA", "NOVENA", "DECIMA" };
        if (Regex.IsMatch(w, @"BAJO\s+CUBIERTA|SOBREATICO")) return 1001;
        if (w.Contains("CUBIERTA") || w == "ATICO") return 1000;
        if (w.StartsWith("SEMI", StringComparison.Ordinal)) return -0.5;
        var sot = Regex.Match(w, @"SOTANO\s*-?(\d*)");
        if (sot.Success) return -(sot.Groups[1].Value.Length > 0 ? int.Parse(sot.Groups[1].Value, CultureInfo.InvariantCulture) : 1);
        if (w is "ENTRESUELO" or "ENTREPLANTA") return 0.5;
        int idx = Array.IndexOf(ordinals, w);
        if (idx >= 0) return idx;
        var num = Regex.Match(w, @"^(?:[PN]\s*)?([-+]?\d{1,2})");
        if (num.Success) return int.Parse(num.Groups[1].Value, CultureInfo.InvariantCulture);
        var sn = Regex.Match(w, @"^S\s*(\d{1,2})$");
        if (sn.Success) return -int.Parse(sn.Groups[1].Value, CultureInfo.InvariantCulture);
        // Nombres de nivel de Revit: «Planta 1», «Nivel 2», «P01», «N-1», «Planta Baja», «Sótano 1»…
        foreach (var o in ordinals.Select((word, i) => (word, i)))
            if (Regex.IsMatch(n, $@"\b{o.word}\b")) return o.i;
        if (Regex.IsMatch(n, @"\bSOTANO\b")) { var d = Regex.Match(n, @"SOTANO\s*-?(\d+)"); return d.Success ? -int.Parse(d.Groups[1].Value, CultureInfo.InvariantCulture) : -1; }
        if (Regex.IsMatch(n, @"\bCUBIERTA\b")) return 1000;
        var any = Regex.Match(n, @"(?:PLANTA|NIVEL|PISO|LEVEL|FLOOR|\bP|\bN|\bL)\s*[-_ ]?\s*([-+]?\d{1,2})\b");
        if (any.Success) return int.Parse(any.Groups[1].Value, CultureInfo.InvariantCulture);
        return null;
    }

    /// <summary>Nombre de cada planta: su título, las etiquetas de sala o su posición.</summary>
    private static void Name(CadDrawing d, List<DrawingGroup> groups, double k)
    {
        var floors = groups.Where(g => g.IsFloor).ToList();
        foreach (var g in floors)
        {
            double m = Math.Min(10000 / k, 0.15 * Math.Max(g.Width, g.Height));
            bool Near(P3 p) => p.X >= g.MinX - m && p.X <= g.MaxX + m && p.Y >= g.MinY - m && p.Y <= g.MaxY + m;
            var title = d.Texts.Concat(d.FixtureTexts)
                .Where(t => Near(t.Center) && t.Value.Length <= 30)
                .Select(t => (t, n: Normalize(t.Value)))
                .Where(x => x.n.Length > 0 && FloorWord.IsMatch(x.n) && !Regex.IsMatch(x.n, @"^[-+]?\d{1,2}$"))
                .OrderByDescending(x => x.t.Height).ThenBy(x => x.n.Length).FirstOrDefault();
            if (title.t != null)
            {
                g.Name = Regex.Replace(title.t.Value, @"\s+", " ").Trim();
                g.NameSource = "título del plano";
                g.Order = Order(g.Name);
                continue;
            }
            var tag = d.Blocks.Where(b => b.Position.X >= g.MinX && b.Position.X <= g.MaxX && b.Position.Y >= g.MinY && b.Position.Y <= g.MaxY)
                .Select(b => Regex.Match(Normalize(b.BlockName), @"(?:PLANTA|NIVEL|LEVEL|FLOOR)\s*([A-Z]?\s*[-+]?\d{1,2})\b"))
                .Where(x => x.Success).GroupBy(x => x.Groups[1].Value.Replace(" ", "")).OrderByDescending(x => x.Count()).FirstOrDefault();
            if (tag != null)
            {
                g.Name = tag.Key;
                g.NameSource = "etiquetas de sala";
                g.Order = Order(tag.Key);
            }
        }
        // Sin título: por su posición (de arriba abajo; en fila, de izquierda a derecha).
        var unnamed = floors.Where(g => g.Name.Length == 0).ToList();
        bool stacked = floors.Count > 1 && (floors.Max(g => g.MaxY) - floors.Min(g => g.MinY)) > (floors.Max(g => g.MaxX) - floors.Min(g => g.MinX));
        int n = 0;
        foreach (var g in (stacked ? unnamed.OrderByDescending(g => g.MaxY) : unnamed.OrderBy(g => g.MinX)))
        {
            g.Name = $"Planta {++n} ({(stacked ? "de arriba abajo" : "de izquierda a derecha")})";
            g.NameSource = "posición";
        }
        int o = 0;
        foreach (var g in groups.Where(g => !g.IsFloor).OrderByDescending(g => g.MaxY).ThenBy(g => g.MinX))
            g.Name = $"Dibujo aparte {++o}";
    }

    /// <summary>La planta que corresponde a un nivel de Revit por su nombre (mismo orden o mismo nombre); null si ninguna.</summary>
    public static DrawingGroup? ForLevel(IReadOnlyList<DrawingGroup> floors, string levelName)
    {
        string ln = Normalize(levelName);
        var byName = floors.FirstOrDefault(f => f.Name.Length > 0 && (ln == Normalize(f.Name) || ln.EndsWith(" " + Normalize(f.Name), StringComparison.Ordinal)));
        if (byName != null) return byName;
        if (Order(levelName) is double lo)
        {
            var same = floors.Where(f => f.Order == lo).ToList();
            if (same.Count == 1) return same[0];
        }
        return null;
    }

    /// <summary>
    /// Desplazamiento (unidades del dibujo) que lleva la planta <paramref name="from"/> encima de <paramref name="to"/>:
    /// por las etiquetas de los ejes (mismos nombres A, B, 1, 2… en las dos) o, si no hay, por su marco del mismo
    /// tamaño. Null si no se puede saber.
    /// </summary>
    public static (double Dx, double Dy, string How)? Offset(CadDrawing d, DrawingGroup from, DrawingGroup to, double unitToMm)
    {
        if (ReferenceEquals(from, to)) return (0, 0, "es la misma planta");
        double k = unitToMm <= 0 ? 1 : unitToMm;
        double tol = 200 / k;
        Dictionary<string, List<P3>> Labels(DrawingGroup g) => d.Texts
            .Where(t => Regex.IsMatch(t.Layer, @"GRID|EJE|AXIS|REJILLA|RETICULA", RegexOptions.IgnoreCase))
            .Where(t => t.Center.X >= g.MinX && t.Center.X <= g.MaxX && t.Center.Y >= g.MinY && t.Center.Y <= g.MaxY)
            .Select(t => (v: Normalize(t.Value), p: t.Center)).Where(x => x.v.Length is > 0 and <= 4)
            .GroupBy(x => x.v).ToDictionary(x => x.Key,
                x => x.Select(y => y.p).Distinct().OrderBy(p => Math.Round(p.X / tol)).ThenBy(p => Math.Round(p.Y / tol)).ToList());
        var a = Labels(from); var b = Labels(to);
        var diffs = new List<(double X, double Y)>();
        foreach (var (v, pa) in a)
            if (b.TryGetValue(v, out var pb) && pa.Count == pb.Count)
                for (int i = 0; i < pa.Count; i++) diffs.Add((pb[i].X - pa[i].X, pb[i].Y - pa[i].Y));
        if (diffs.Count >= 3)
        {
            double mx = Median(diffs.Select(p => p.X)), my = Median(diffs.Select(p => p.Y));
            int agree = diffs.Count(p => Math.Abs(p.X - mx) <= tol && Math.Abs(p.Y - my) <= tol);
            if (agree >= 3 && agree >= 0.6 * diffs.Count)
                return (mx, my, $"por los ejes de la rejilla ({agree} etiquetas iguales en las dos plantas)");
        }
        if (from.Frame is { } fa && to.Frame is { } fb)
        {
            double wa = fa.MaxX - fa.MinX, ha = fa.MaxY - fa.MinY, wb = fb.MaxX - fb.MinX, hb = fb.MaxY - fb.MinY;
            if (Math.Abs(wa - wb) <= Math.Max(tol, 0.003 * wa) && Math.Abs(ha - hb) <= Math.Max(tol, 0.003 * ha))
                return (fb.MinX - fa.MinX, fb.MinY - fa.MinY, "por el marco de la planta (mismo tamaño en las dos)");
        }
        return null;
    }

    private static double Median(IEnumerable<double> v)
    {
        var a = v.OrderBy(x => x).ToList();
        return a.Count % 2 == 1 ? a[a.Count / 2] : (a[a.Count / 2 - 1] + a[a.Count / 2]) / 2;
    }

    /// <summary>Deja en el dibujo solo esos grupos (lo de fuera va al informe con su motivo).</summary>
    public static DrawingZone.Result Keep(CadDrawing d, IReadOnlyList<DrawingGroup> keep, string reason)
    {
        // Un rectángulo por grupo: se recorta con la caja que los contiene a todos si están juntos; si no, uno a uno.
        string why = d.OutsideZone.Count > 0 ? "Fuera de la zona dibujada o de la planta elegida" : reason;
        if (keep.Count == 1)
        {
            var g = keep[0];
            double m = Math.Max(g.Width, g.Height) * 0.002;
            var r = DrawingZone.Crop(d, (x, y) => (x, y), g.MinX - m, g.MinY - m, g.MaxX + m, g.MaxY + m);
            d.OutsideZoneReason = why;
            return r;
        }
        // Varias plantas: lo que no está en ninguna se quita.
        var segs = d.Segments.Where(s => keep.Any(g => In(g, (s.Start.X + s.End.X) / 2, (s.Start.Y + s.End.Y) / 2))).ToList();
        var removed = d.Segments.Count - segs.Count;
        var touched = new HashSet<int>(d.Segments.Select(s => s.EntityIndex));
        d.Segments.Clear(); d.Segments.AddRange(segs);
        int circles = d.Circles.RemoveAll(c => !keep.Any(g => In(g, c.Center.X, c.Center.Y)));
        int blocks = d.Blocks.RemoveAll(b => !keep.Any(g => In(g, b.Position.X, b.Position.Y)));
        int shapes = d.FixtureShapes.RemoveAll(f => !keep.Any(g => In(g, (f.MinX + f.MaxX) / 2, (f.MinY + f.MaxY) / 2)));
        var kept = new HashSet<int>(d.Segments.Select(s => s.EntityIndex).Concat(d.Circles.Select(c => c.EntityIndex))
            .Concat(d.Blocks.Select(b => b.EntityIndex)).Concat(d.FixtureShapes.Select(f => f.EntityIndex)));
        foreach (var i in touched) if (i != 0 && !kept.Contains(i)) d.OutsideZone.Add(i);
        d.OutsideZoneReason = why;
        return new DrawingZone.Result(segs.Count, 0, removed, circles, blocks, shapes) { Empty = segs.Count == 0 && d.Blocks.Count == 0 };
    }

    private static bool In(DrawingGroup g, double x, double y)
    {
        double m = Math.Max(g.Width, g.Height) * 0.002;
        return x >= g.MinX - m && x <= g.MaxX + m && y >= g.MinY - m && y <= g.MaxY + m;
    }

    /// <summary>Texto para el informe con los grupos encontrados.</summary>
    public static string Describe(IReadOnlyList<DrawingGroup> groups, double unitToMm)
    {
        double k = unitToMm <= 0 ? 1 : unitToMm;
        string Size(DrawingGroup g) => $"{g.Width * k / 1000:0.#} × {g.Height * k / 1000:0.#} m";
        var floors = groups.Where(g => g.IsFloor).ToList();
        var others = groups.Where(g => !g.IsFloor && g.Segments > 0).ToList();
        int loose = groups.Count(g => !g.IsFloor && g.Segments == 0);
        return $"Dibujos del plano: {floors.Count} planta(s) ({string.Join("; ", floors.Select(f => $"'{f.Name}' {Size(f)}, nombre por {f.NameSource}"))})" +
               (others.Count > 0 ? $"; {others.Count} dibujo(s) aparte que no se modelan (esquemas, leyendas, cuadros…: " +
                                   $"{string.Join("; ", others.Take(12).Select(o => $"{Size(o)}, {o.Segments} líneas"))}{(others.Count > 12 ? "; …" : "")})" : "") +
               (loose > 0 ? $"; {loose} bloque(s) o círculo(s) sueltos lejos de las plantas, que tampoco se modelan" : "") + ".";
    }
}
