namespace CadMepRevit.Core;

/// <summary>
/// Dónde va un isométrico sobre la planta del mismo dibujo: giro (0/90/180/270°, con o sin simetría), traslado y, para
/// cada parte suelta, su desplazamiento. Las coordenadas de la planta son las del dibujo en mm.
/// </summary>
public sealed class IsoPlacement
{
    public double RotationDeg { get; init; }
    public bool Mirrored { get; init; }
    /// <summary>Punto de la planta (mm del dibujo) donde cae el origen del isométrico (su bajante principal).</summary>
    public P3 Origin { get; init; }
    /// <summary>Desplazamiento de cada parte suelta en el sistema local del isométrico (mm), si se ha podido encajar.</summary>
    public Dictionary<int, P3> PartShifts { get; } = new();
    /// <summary>Aparatos de la parte principal emparejados: nombre en el isométrico, aparato de la planta y distancia que queda (mm).</summary>
    public List<(string Iso, string Plan, double DistanceMm)> Pairs { get; } = new();
    /// <summary>Aparatos de las partes sueltas que han servido para encajarlas.</summary>
    public List<(string Iso, string Plan)> PartPairs { get; } = new();
    /// <summary>Por qué parte de la planta se ha buscado: «TIPO 1A» si los aparatos de la planta llevan el tipo de la vivienda.</summary>
    public string ByName { get; set; } = "";
    public double RmsMm => Pairs.Count == 0 ? double.NaN : Math.Sqrt(Pairs.Average(p => p.DistanceMm * p.DistanceMm));
    /// <summary>Notas para el informe (aparatos sin pareja, partes sin encajar).</summary>
    public List<string> Notes { get; } = new();

    /// <summary>Punto local del isométrico (mm) → planta (mm del dibujo). La Z no cambia.</summary>
    public P3 ToPlan(P3 local, int part = 0)
    {
        if (PartShifts.TryGetValue(part, out var shift)) local = local + shift;
        double x = Mirrored ? -local.X : local.X, y = local.Y;
        double a = RotationDeg * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
        return new P3(Origin.X + x * c - y * s, Origin.Y + x * s + y * c, local.Z);
    }
}

/// <summary>
/// Encaja un isométrico sobre la planta que viene en el mismo dibujo (por ejemplo, las viviendas exportadas de Revit
/// con sus aparatos sanitarios), emparejando sus aparatos por clase (inodoro, lavabo, ducha o bañera, fregadero, bidé…):
/// prueba cada pareja posible como ancla con los cuatro giros (y en simetría), cuenta cuántos aparatos caen cerca de uno
/// de su clase y se queda con el que más empareja con menos desvío. El isométrico está dibujado a mano: el desvío
/// medio que queda va al informe. Sin Revit: se prueba con CadMepRevit.Tests.
/// </summary>
public static class IsoPlanMatcher
{
    /// <summary>Un aparato de la isométrica a más de esto del de su clase en la planta no se empareja (mm).</summary>
    public const double MaxPairMm = 1500;
    /// <summary>Desvío medio máximo para aceptar el encaje (mm).</summary>
    public const double MaxRmsMm = 900;

    /// <summary>Clase de aparato para emparejar: la ducha y la bañera son la misma (el isométrico dice una y la planta otra).</summary>
    public static SanitaryKind Family(string name)
    {
        var kind = WaterInlets.KindOf(name);
        return kind == SanitaryKind.Ducha ? SanitaryKind.Banera : kind;
    }

    /// <summary>
    /// Todos los sitios de la planta donde encaja el isométrico (una vivienda tipo puede repetirse), mejor primero. Cada
    /// aparato de la planta se usa en un solo encaje. Lista vacía si no encaja en ninguno.
    /// </summary>
    public static List<IsoPlacement> FindAll(IsoView view, IReadOnlyList<SanitaryFixture> plan, double unitToMm = 1, int max = 20)
    {
        var result = new List<IsoPlacement>();
        var free = plan.Where(p => Family(p.Name) != SanitaryKind.Otro)
            .Select(p => (Name: p.Name, Family: Family(p.Name), X: p.Position.X * unitToMm, Y: p.Position.Y * unitToMm)).ToList();
        // Si la planta dice de qué vivienda es cada aparato (exportada de Revit: «… VIV TIPO 1A») y el título del
        // isométrico dice su tipo, solo se buscan los de ese tipo: dos viviendas con el mismo baño no se confunden.
        string byName = "";
        if (TypeOf(view.Title) is string type)
        {
            var named = free.Where(p => System.Text.RegularExpressions.Regex.IsMatch(DrawingFloors.Normalize(p.Name), @"(?<![A-Z0-9])" + type + @"(?![A-Z0-9])")).ToList();
            if (named.Count >= 2) { free = named; byName = type; }
        }
        int main = view.Parts.FirstOrDefault(p => !p.Estimated)?.Index ?? 0;
        var iso = view.Fixtures.Where(f => Family(f.Name) != SanitaryKind.Otro).ToList();
        var mainFixtures = iso.Where(f => f.Part == main).ToList();
        if (mainFixtures.Count < 2) mainFixtures = iso;   // la parte principal sin aparatos: se usan todos
        while (result.Count < max)
        {
            var best = Best(mainFixtures, free);
            if (best is null) break;
            var placement = best.Value.Placement;
            // Partes sueltas: mismo giro; su traslado sale de sus propios aparatos.
            foreach (var part in view.Parts.Where(p => p.Index != main))
            {
                var own = iso.Where(f => f.Part == part.Index).ToList();
                var shifts = new List<(double X, double Y)>();
                foreach (var f in own)
                {
                    var at = placement.ToPlan(f.Point);
                    var near = free.Where(p => p.Family == Family(f.Name) && !best.Value.Used.Contains(p.Name + p.X + p.Y))
                        .OrderBy(p => Dist(p.X, p.Y, at.X, at.Y)).FirstOrDefault();
                    if (near.Name is null || Dist(near.X, near.Y, at.X, at.Y) > 3 * MaxPairMm) continue;
                    shifts.Add((near.X - at.X, near.Y - at.Y));
                    placement.PartPairs.Add((f.Name, near.Name));
                }
                if (shifts.Count == 0)
                {
                    placement.Notes.Add($"La parte de {part.AnchorName} no tiene aparatos que encajen en la planta: queda donde la estima el isométrico.");
                    continue;
                }
                // De planta a local: el inverso del giro (y la simetría) aplicado al desplazamiento medio.
                double dx = shifts.Average(s => s.X), dy = shifts.Average(s => s.Y);
                double a = -placement.RotationDeg * Math.PI / 180;
                double lx = dx * Math.Cos(a) - dy * Math.Sin(a), ly = dx * Math.Sin(a) + dy * Math.Cos(a);
                if (placement.Mirrored) lx = -lx;
                placement.PartShifts[part.Index] = new P3(lx, ly, 0);
                placement.Notes.Add($"La parte de {part.AnchorName} se ha encajado por {shifts.Count} aparato(s) propio(s) (desplazada {Math.Sqrt(dx * dx + dy * dy):0} mm de lo que estimaba el isométrico).");
            }
            foreach (var f in iso.Where(f => !placement.Pairs.Any(p => p.Iso == f.Name) && !placement.PartPairs.Any(p => p.Iso == f.Name)))
                placement.Notes.Add($"{f.Name}: no hay un aparato de su clase en la planta cerca de donde cae (no cuenta para el encaje).");
            placement.ByName = byName;
            // Otra vivienda igual solo si encaja tan bien como la primera (mismos aparatos y desvío parecido).
            if (result.Count > 0 && (placement.Pairs.Count < result[0].Pairs.Count ||
                                     placement.RmsMm > Math.Max(1.5 * result[0].RmsMm, result[0].RmsMm + 200)))
                break;
            result.Add(placement);
            free.RemoveAll(p => best.Value.Used.Contains(p.Name + p.X + p.Y));
        }
        return result;
    }

    /// <summary>Tipo de la vivienda en el título: «… VIVIENDA TIPO 1A» → «TIPO 1A»; null si no lo dice.</summary>
    public static string? TypeOf(string title)
    {
        var m = System.Text.RegularExpressions.Regex.Match(DrawingFloors.Normalize(title ?? ""), @"\bTIPO\s+([A-Z0-9]+(?:-[A-Z0-9]+)?)\b");
        return m.Success ? "TIPO " + m.Groups[1].Value : null;
    }

    private static (IsoPlacement Placement, HashSet<string> Used)? Best(List<IsoFixture> iso,
        List<(string Name, SanitaryKind Family, double X, double Y)> plan)
    {
        (IsoPlacement P, HashSet<string> Used, int Count, double Rms)? best = null;
        var families = iso.Select(f => Family(f.Name)).ToList();
        int matchable = families.Count(f => plan.Any(p => p.Family == f));
        if (matchable < 2) return null;
        foreach (bool mirrored in new[] { false, true })
            foreach (double rot in new[] { 0.0, 90, 180, 270 })
                for (int i = 0; i < iso.Count; i++)
                    foreach (var anchor in plan.Where(p => p.Family == families[i]))
                    {
                        // Origen tal que el aparato i cae sobre el ancla; después, ajuste por el centro de las parejas.
                        var trial = new IsoPlacement { RotationDeg = rot, Mirrored = mirrored, Origin = new P3(0, 0, 0) };
                        var at = trial.ToPlan(iso[i].Point);
                        trial = new IsoPlacement { RotationDeg = rot, Mirrored = mirrored, Origin = new P3(anchor.X - at.X, anchor.Y - at.Y, 0) };
                        var pairs = Pair(trial, iso, families, plan);
                        if (pairs.Count < 2) continue;
                        double mx = pairs.Average(p => p.PlanX - p.AtX), my = pairs.Average(p => p.PlanY - p.AtY);
                        trial = new IsoPlacement { RotationDeg = rot, Mirrored = mirrored, Origin = new P3(trial.Origin.X + mx, trial.Origin.Y + my, 0) };
                        pairs = Pair(trial, iso, families, plan);
                        if (pairs.Count < 2) continue;
                        double rms = Math.Sqrt(pairs.Average(p => p.D * p.D)) + (mirrored ? 150 : 0);   // la simetría solo si es claramente mejor
                        if (best is null || pairs.Count > best.Value.Count || pairs.Count == best.Value.Count && rms < best.Value.Rms - 1e-6)
                        {
                            var placement = new IsoPlacement { RotationDeg = rot, Mirrored = mirrored, Origin = trial.Origin };
                            foreach (var p in pairs) placement.Pairs.Add((iso[p.Iso].Name, plan[p.Plan].Name, p.D));
                            best = (placement, new HashSet<string>(pairs.Select(p => plan[p.Plan].Name + plan[p.Plan].X + plan[p.Plan].Y)), pairs.Count, rms);
                        }
                    }
        if (best is null) return null;
        // Aceptar solo un encaje claro: al menos 2 aparatos y la mayoría de los que tienen pareja posible, con poco desvío.
        if (best.Value.Count < Math.Max(2, (int)Math.Ceiling(0.6 * matchable)) || best.Value.P.RmsMm > MaxRmsMm) return null;
        return (best.Value.P, best.Value.Used);
    }

    /// <summary>Cada aparato del isométrico con el de su clase más cercano de la planta (sin repetir), si está cerca.</summary>
    private static List<(int Iso, int Plan, double D, double AtX, double AtY, double PlanX, double PlanY)> Pair(IsoPlacement t, List<IsoFixture> iso,
        List<SanitaryKind> families, List<(string Name, SanitaryKind Family, double X, double Y)> plan)
    {
        var candidates = new List<(int Iso, int Plan, double D, double AtX, double AtY, double PlanX, double PlanY)>();
        for (int i = 0; i < iso.Count; i++)
        {
            var at = t.ToPlan(iso[i].Point);
            for (int j = 0; j < plan.Count; j++)
                if (plan[j].Family == families[i] && Dist(plan[j].X, plan[j].Y, at.X, at.Y) is var d && d <= MaxPairMm)
                    candidates.Add((i, j, d, at.X, at.Y, plan[j].X, plan[j].Y));
        }
        var usedIso = new HashSet<int>(); var usedPlan = new HashSet<int>();
        var pairs = new List<(int, int, double, double, double, double, double)>();
        foreach (var c in candidates.OrderBy(c => c.D))
        {
            if (usedIso.Contains(c.Iso) || usedPlan.Contains(c.Plan)) continue;
            usedIso.Add(c.Iso);
            usedPlan.Add(c.Plan);
            pairs.Add(c);
        }
        return pairs;
    }

    private static double Dist(double ax, double ay, double bx, double by) => Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));
}
