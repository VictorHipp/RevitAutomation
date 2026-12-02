using System.Globalization;
using System.Text.RegularExpressions;

namespace CadMepRevit.Core;

public enum SanitaryKind { Lavabo, Fregadero, Bide, Inodoro, Ducha, Banera, Lavadora, Lavavajillas, Otro }

/// <summary>Bajada vertical desde la tubería del techo hasta la toma de un aparato (coordenadas en mm, como la red).</summary>
/// <param name="Segment">Tramo de la red del que baja.</param>
/// <param name="PointMm">Punto del tramo (en planta) donde baja.</param>
/// <param name="AtEnd">En un extremo libre del tramo (codo); si no, en medio (te).</param>
/// <param name="InletMm">Altura del eje de la toma sobre el nivel.</param>
/// <param name="Assumed">La altura es la estándar del aparato (SUPUESTA), no la del plano.</param>
public sealed record WaterDrop(int Segment, P3 PointMm, bool AtEnd, bool AtStart, double InletMm, bool Assumed,
                               string Fixture, PipeService Service, string How);

/// <summary>
/// Agua fría y caliente en viviendas: tomas de los aparatos sanitarios (bajadas desde el techo), llaves de corte
/// dibujadas sobre la tubería y separación de la caliente. Ver docs/ESPEC_AGUA_FRIA_CALIENTE_BAJADAS_2026-12-02.md.
/// </summary>
public static class WaterInlets
{
    /// <summary>La red de ACS (y retorno) va esta altura por encima de la de AF.</summary>
    public const double HotAboveColdMm = 100;
    /// <summary>Una toma se une a la tubería de agua más cercana a menos de esto.</summary>
    public const double MaxInletDistanceMm = 600;
    /// <summary>Si la tubería termina a menos de esto de su punto más cercano a la toma, la bajada va en el extremo.</summary>
    public const double EndSnapMm = 200;
    /// <summary>Un lazo (toma o llave) mide entre esto y lo otro de punta a punta.</summary>
    public const double MinBowtieMm = 20, MaxBowtieMm = 400;

    public static SanitaryKind KindOf(string blockName)
    {
        string n = DrawingFloors.Normalize(blockName);
        if (n.Contains("LAVAVAJILLAS")) return SanitaryKind.Lavavajillas;
        if (n.Contains("LAVADORA")) return SanitaryKind.Lavadora;
        if (n.Contains("LAVABO")) return SanitaryKind.Lavabo;
        if (Regex.IsMatch(n, @"FREGADERO|LAVADERO|\bPILA\b|VERTEDERO")) return SanitaryKind.Fregadero;
        if (n.Contains("BIDE")) return SanitaryKind.Bide;
        if (Regex.IsMatch(n, @"INODORO|\bWC\b|URINARIO")) return SanitaryKind.Inodoro;
        if (n.Contains("DUCHA")) return SanitaryKind.Ducha;
        if (n.Contains("BANERA")) return SanitaryKind.Banera;
        return SanitaryKind.Otro;
    }

    /// <summary>Altura estándar del eje de la toma sobre el nivel (mm), SUPUESTA, para que el técnico la ajuste.</summary>
    public static double StandardHeightMm(SanitaryKind kind) => kind switch
    {
        SanitaryKind.Lavabo or SanitaryKind.Fregadero => 550,
        SanitaryKind.Bide => 250,
        SanitaryKind.Inodoro => 200,
        SanitaryKind.Ducha => 1000,
        SanitaryKind.Banera => 700,
        SanitaryKind.Lavadora => 800,
        SanitaryKind.Lavavajillas => 500,
        _ => 600
    };

    /// <summary>Aparatos que solo llevan agua fría.</summary>
    public static bool ColdOnly(SanitaryKind kind) => kind is SanitaryKind.Inodoro or SanitaryKind.Lavadora or SanitaryKind.Lavavajillas;

    private static bool IsWater(PipeService s) => s is PipeService.Cold or PipeService.Hot or PipeService.Recirculation;
    private static bool IsHot(PipeService s) => s is PipeService.Hot or PipeService.Recirculation;

    /// <summary>
    /// Lazos (dos triángulos opuestos por el vértice): un punto donde acaban al menos cuatro líneas, dos a cada lado, y
    /// las de cada lado están unidas por su base. Devuelve el vértice, la dirección del eje (de un triángulo al otro) y
    /// el tamaño de punta a punta, en las unidades de las líneas.
    /// </summary>
    public static List<(P3 Center, P3 Axis, double Size)> FindBowties(IReadOnlyList<(P3 A, P3 B)> lines, double minSize, double maxSize)
    {
        var found = new List<(P3 Center, P3 Axis, double Size)>();
        if (lines.Count < 6) return found;
        double tol = Math.Max(minSize * 0.08, 1e-6);
        var ends = new Dictionary<(long, long), List<(int Line, bool AtA)>>();
        (long, long) Key(P3 p) => ((long)Math.Floor(p.X / tol), (long)Math.Floor(p.Y / tol));
        for (int i = 0; i < lines.Count; i++)
            foreach (bool atA in new[] { true, false })
            {
                var k = Key(atA ? lines[i].A : lines[i].B);
                if (!ends.TryGetValue(k, out var l)) ends[k] = l = new();
                l.Add((i, atA));
            }
        IEnumerable<(int Line, bool AtA)> Near(P3 p)
        {
            var (kx, ky) = Key(p);
            for (long dx = -1; dx <= 1; dx++)
                for (long dy = -1; dy <= 1; dy++)
                    if (ends.TryGetValue((kx + dx, ky + dy), out var l))
                        foreach (var e in l)
                            if ((e.AtA ? lines[e.Line].A : lines[e.Line].B).DistanceTo(p) <= tol) yield return e;
        }
        bool Joined(P3 p, P3 q) => Near(p).Any(e => (e.AtA ? lines[e.Line].B : lines[e.Line].A).DistanceTo(q) <= tol);

        var done = new HashSet<(long, long)>();
        for (int i = 0; i < lines.Count; i++)
            foreach (var apex in new[] { lines[i].A, lines[i].B })
            {
                if (!done.Add(Key(apex))) continue;
                var spokes = Near(apex).Select(e => e.AtA ? lines[e.Line].B : lines[e.Line].A)
                    .Where(q => q.DistanceTo(apex) >= minSize * 0.25 && q.DistanceTo(apex) <= maxSize).ToList();
                if (spokes.Count < 4) continue;
                var triangles = new List<(P3 Mid, double Height)>();
                for (int a = 0; a < spokes.Count; a++)
                    for (int b = a + 1; b < spokes.Count; b++)
                        if (spokes[a].DistanceTo(spokes[b]) > tol && Joined(spokes[a], spokes[b]))
                        {
                            var mid = (spokes[a] + spokes[b]) * 0.5;
                            triangles.Add((mid, mid.DistanceTo(apex)));
                        }
                foreach (var t1 in triangles)
                    foreach (var t2 in triangles)
                    {
                        if (t1.Height <= 0 || t2.Height <= 0) continue;
                        var u1 = (t1.Mid - apex).Normalized(); var u2 = (t2.Mid - apex).Normalized();
                        double ratio = t1.Height / t2.Height;
                        double size = t1.Height + t2.Height;
                        if (u1.Dot(u2) > -0.95 || ratio < 0.7 || ratio > 1.43 || size < minSize || size > maxSize) continue;
                        if (found.Any(f => f.Center.DistanceTo(apex) <= tol)) continue;
                        found.Add((apex, (t1.Mid - t2.Mid).Normalized(), size));
                    }
            }
        return found;
    }

    /// <summary>
    /// Llaves de corte dibujadas como dos triángulos rellenos unidos por la punta, en la capa de una tubería y sobre
    /// ella. Las convierte en bloques equivalentes «VÁLVULA DE CORTE» (los coloca la lógica de accesorios en línea).
    /// Devuelve cuántas añade.
    /// </summary>
    public static int AddValveBlocks(CadDrawing d, double unitToMm, Func<string, bool> isPipeLayer)
    {
        double k = unitToMm <= 0 ? 1 : unitToMm;
        int added = 0;
        foreach (var group in d.SolidTriangles.Where(t => isPipeLayer(t.Layer)).GroupBy(t => t.Layer, StringComparer.OrdinalIgnoreCase))
        {
            var lines = group.SelectMany(t => new[] { (t.A, t.B), (t.B, t.C), (t.C, t.A) })
                .Where(l => l.Item1.DistanceTo(l.Item2) > 1e-9).ToList();
            var raw = d.Segments.Where(s => s.Layer.Equals(group.Key, StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var (center, axis, size) in FindBowties(lines, MinBowtieMm / k, MaxBowtieMm / k))
            {
                // Sobre la tubería: alguna línea de la capa pasa por el vértice o acaba en él.
                bool onPipe = raw.Any(s => NetworkBuilder.ProjectToSegment(center, s.Start, s.End).Dist <= size * 0.25);
                if (!onPipe) continue;
                if (d.Blocks.Any(b => b.BlockName == ValveBlockName && b.Position.DistanceTo(center) <= size * 0.5)) continue;
                int entity = group.OrderBy(t => Math.Min(t.A.DistanceTo(center), Math.Min(t.B.DistanceTo(center), t.C.DistanceTo(center)))).First().EntityIndex;
                d.Blocks.Add(new CadBlockRef
                {
                    Layer = group.Key, BlockName = ValveBlockName, Position = center,
                    RotationRadians = Math.Atan2(axis.Y, axis.X), EntityIndex = entity
                });
                added++;
            }
        }
        return added;
    }

    public const string ValveBlockName = "VALVULA DE CORTE";

    private static readonly Regex HeightText = new(
        @"(?:\bh\b|\bH\b|altura|cota|\bZ\b)\s*[:=]?\s*\+?\s*(\d+(?:[.,]\d+)?)\s*(mm|cm|m)?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Bajadas a las tomas de los aparatos. Cada toma (lazo en las líneas del aparato) se une a la tubería de agua más
    /// cercana sin repetir servicio en el mismo aparato; si la tubería acaba junto a ella, la bajada va en el extremo;
    /// si pasa, con te. Además, un extremo libre de tubería de agua dentro de un aparato sin tomas dibujadas también baja.
    /// </summary>
    public static (List<WaterDrop> Drops, List<string> Notes) Plan(CadDrawing d, IReadOnlyList<NetSegment> pipes,
        IReadOnlyList<Junction> junctions, IReadOnlyDictionary<int, PipeService> services, ISet<int> excluded, double unitToMm, P3 offsetMm)
    {
        double k = unitToMm <= 0 ? 1 : unitToMm;
        var drops = new List<WaterDrop>();
        var notes = new List<string>();
        P3 Mm(P3 p) => new(p.X * k + offsetMm.X, p.Y * k + offsetMm.Y, 0);
        var water = pipes.Where(p => !excluded.Contains(p.Index) && services.TryGetValue(p.Index, out var s) && IsWater(s)).ToList();
        if (water.Count == 0 || d.SanitaryFixtures.Count == 0) return (drops, notes);
        var joined = new HashSet<(int, bool)>(junctions.Where(j => j.Ends.Count >= 2).SelectMany(j => j.Ends));
        bool Free(int seg, bool atStart) => !joined.Contains((seg, atStart));

        double? WrittenHeight(P3 atMm)
        {
            var near = d.Texts.Select(t => (t, D: Mm(t.Center).DistanceTo(atMm))).Where(x => x.D <= MaxInletDistanceMm)
                .OrderBy(x => x.D).Select(x => HeightText.Match(x.t.Value)).FirstOrDefault(m => m.Success);
            if (near is null) return null;
            double v = double.Parse(near.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
            string u = near.Groups[2].Value.ToLowerInvariant();
            double mm = u == "m" || (u == "" && v < 10) ? v * 1000 : u == "cm" ? v * 10 : v;
            return mm is > 0 and < 3000 ? mm : null;
        }

        void Add(SanitaryFixture f, SanitaryKind kind, NetSegment seg, P3 toward, string how)
        {
            var (dist, t) = NetworkBuilder.ProjectToSegment(PipeNetworks.InPlan(toward), PipeNetworks.InPlan(seg.Start), PipeNetworks.InPlan(seg.End));
            double along = t * seg.Length;
            bool atStart = along <= EndSnapMm && Free(seg.Index, true);
            bool atEnd = seg.Length - along <= EndSnapMm && Free(seg.Index, false);
            P3 point;
            bool end;
            if (atStart || atEnd) { point = atStart ? seg.Start : seg.End; end = true; }
            else
            {
                // En medio, lejos de las uniones del tramo (una te encima de otra unión no se puede hacer).
                double clamp = Math.Clamp(along, Math.Min(EndSnapMm, seg.Length / 2), Math.Max(seg.Length - EndSnapMm, seg.Length / 2));
                point = seg.Start + seg.Direction * clamp;
                end = false;
            }
            if (drops.Any(x => x.Segment == seg.Index && PipeNetworks.InPlan(x.PointMm).DistanceTo(PipeNetworks.InPlan(point)) < 50)) return;
            double? written = WrittenHeight(toward);
            var service = services[seg.Index];
            drops.Add(new WaterDrop(seg.Index, point, end, end && atStart, written ?? StandardHeightMm(kind), written is null,
                ShortName(f.Name), service, how + $" (a {dist:0} mm de la toma)"));
        }

        foreach (var f in d.SanitaryFixtures)
        {
            var kind = KindOf(f.Name);
            var inlets = FindBowties(f.Lines, MinBowtieMm / k, MaxBowtieMm / k).Select(b => Mm(b.Center)).ToList();
            var served = new HashSet<PipeService>();
            // Cada toma con la tubería de agua más cercana; primero las parejas más cercanas.
            var pairs = (from inlet in inlets
                         from seg in water
                         let s = services[seg.Index]
                         where !ColdOnly(kind) || s == PipeService.Cold
                         let dist = NetworkBuilder.ProjectToSegment(inlet, PipeNetworks.InPlan(seg.Start), PipeNetworks.InPlan(seg.End)).Dist
                         where dist <= MaxInletDistanceMm
                         orderby dist
                         select (inlet, seg, s, dist)).ToList();
            var usedInlets = new HashSet<P3>();
            foreach (var (inlet, seg, s, _) in pairs)
            {
                var group = IsHot(s) ? PipeService.Hot : PipeService.Cold;
                if (usedInlets.Contains(inlet) || served.Contains(group)) continue;
                usedInlets.Add(inlet);
                served.Add(group);
                Add(f, kind, seg, inlet, "toma dibujada en el aparato");
            }
            foreach (var inlet in inlets.Where(i => !usedInlets.Contains(i)))
                notes.Add($"'{ShortName(f.Name)}': toma en {inlet} sin tubería de agua libre a menos de {MaxInletDistanceMm:0} mm; no se pone bajada (revise).");
            // Extremos libres de tubería dentro del aparato (aparatos sin tomas dibujadas, como fregaderos de cocina).
            if (f.Lines.Count == 0) continue;
            double m = 150 / k;
            double x0 = f.Lines.Min(l => Math.Min(l.A.X, l.B.X)) - m, x1 = f.Lines.Max(l => Math.Max(l.A.X, l.B.X)) + m;
            double y0 = f.Lines.Min(l => Math.Min(l.A.Y, l.B.Y)) - m, y1 = f.Lines.Max(l => Math.Max(l.A.Y, l.B.Y)) + m;
            var (lo, hi) = (Mm(new P3(x0, y0, 0)), Mm(new P3(x1, y1, 0)));
            foreach (var seg in water)
                foreach (bool start in new[] { true, false })
                {
                    var p = start ? seg.Start : seg.End;
                    var s = services[seg.Index];
                    var group = IsHot(s) ? PipeService.Hot : PipeService.Cold;
                    if (!Free(seg.Index, start) || served.Contains(group) || (ColdOnly(kind) && s != PipeService.Cold)) continue;
                    if (p.X < lo.X || p.X > hi.X || p.Y < lo.Y || p.Y > hi.Y) continue;
                    served.Add(group);
                    Add(f, kind, seg, p, "extremo de la tubería dentro del aparato");
                }
        }
        return (drops, notes);
    }

    /// <summary>Nombre del aparato sin el sufijo de exportación de Revit.</summary>
    public static string ShortName(string blockName)
    {
        string clean = BlockNames.Clean(blockName);
        return clean.Length > 60 ? clean[..60] : clean;
    }

    /// <summary>
    /// Sube las redes de ACS y retorno con altura supuesta (y el arranque de sus bajantes) para que no se solapen con
    /// las de AF. Devuelve cuántos tramos se han subido.
    /// </summary>
    public static int LiftHotNetworks(SlopeSolution slopes, IReadOnlyDictionary<int, PipeService> services,
        IEnumerable<int> riserSegments, double liftMm = HotAboveColdMm)
    {
        var hotNets = slopes.Networks.Where(n => n.AssumedSuspended && n.Segments.Any(s => services.TryGetValue(s, out var sv) && IsHot(sv)))
            .Select(n => n.Id).ToHashSet();
        if (hotNets.Count == 0 || !services.Values.Any(s => s == PipeService.Cold)) return 0;
        int lifted = 0;
        var risers = riserSegments.ToHashSet();
        foreach (var net in slopes.Networks.Where(n => hotNets.Contains(n.Id)))
            foreach (int i in net.Segments.Where(slopes.Pipes.ContainsKey))
            {
                var sp = slopes.Pipes[i];
                slopes.Pipes[i] = sp with { Start = sp.Start with { Z = sp.Start.Z + liftMm }, End = sp.End with { Z = sp.End.Z + liftMm } };
                lifted++;
            }
        foreach (int i in risers.Where(slopes.Pipes.ContainsKey))
        {
            var sp = slopes.Pipes[i];
            if (!hotNets.Contains(sp.Network)) continue;
            slopes.Pipes[i] = sp with { Start = sp.Start with { Z = sp.Start.Z + liftMm } };
        }
        return lifted;
    }
}
