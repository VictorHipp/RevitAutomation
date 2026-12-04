using System.Globalization;
using System.Text.RegularExpressions;

namespace CadMepRevit.Core;

/// <summary>Qué es un punto eléctrico del isométrico (decide la categoría y la familia de Revit).</summary>
public enum IsoDeviceKind { Luminaria, Interruptor, Toma, Datos, Cuadro, Otro }

/// <summary>
/// Un mecanismo, toma, luminaria o cuadro del isométrico de electricidad: su punto en el suelo (mm locales y, con
/// rejilla, coordenadas de la planta en mm), su altura «h», su circuito «C2» y lo que dice su rótulo.
/// </summary>
/// <param name="Code">Abreviatura del rótulo («TC», «PL», «IC») o el nombre del aparato («HORNO», «TERMO»).</param>
/// <param name="Room">Estancia o uso del rótulo («SALON TV», «CABECERO»).</param>
/// <param name="OnCeiling">Va en el techo (punto de luz, downlight); si no, en la pared más cercana.</param>
/// <param name="Special">Toma de un aparato concreto (horno, placa, lavadora…): se busca su familia; si no, toma genérica.</param>
public sealed record IsoDevice(string Code, string Room, string? Circuit, double HeightMm, IsoDeviceKind Kind, bool OnCeiling, string? Special,
    P3 Local, (double X, double Y)? Plan, string Text, bool HeightFromDrawing, string? RoomName = null, P3? RoomLocal = null,
    (double X, double Y)? RoomPlan = null)
{
    public string Label => (Code + " " + Room).Trim();
}

/// <summary>Un isométrico de electricidad (una vivienda, una zona…).</summary>
public sealed class IsoElectricView
{
    public string Title { get; internal set; } = "";
    public IsoGrid? Grid { get; internal set; }
    public List<IsoDevice> Devices { get; } = new();
    /// <summary>Datos del cuadro que da el plano (IGA, diferencial, circuitos), para el informe.</summary>
    public List<string> PanelData { get; } = new();
    public List<string> Notes { get; } = new();
    public List<string> Assumed { get; } = new();
    public (double MinX, double MinY, double MaxX, double MaxY) DrawingBox { get; internal set; }
    /// <summary>Punto del papel (suelo) del (0, 0) local: el cuadro, o el primer punto si no hay cuadro.</summary>
    public (double X, double Y) PaperOrigin { get; internal set; }
    public double UnitToMm { get; internal set; } = 1;
    public string AnchorName { get; internal set; } = "";
    /// <summary>
    /// Estancias rotuladas en el suelo del isométrico («COCINA», «SALÓN-COMEDOR»…): su punto local (mm) y, con rejilla, sus
    /// coordenadas de la planta (mm). Dicen hacia qué lado del muro mira cada toma o mecanismo.
    /// </summary>
    public List<(string Name, P3 Local, (double X, double Y)? Plan)> Rooms { get; } = new();
    /// <summary>Pie de cada punto en el papel (mismo orden que <see cref="Devices"/>).</summary>
    internal List<(double X, double Y)> FloorPaper { get; } = new();
}

/// <summary>
/// Lee isométricos de electricidad: cada punto (toma, interruptor, luminaria) es una vertical dibujada desde el suelo
/// hasta su altura, con un rótulo «TC SALÓN · C2 · h 0,30» junto a su extremo de arriba. El pie de la vertical es su
/// sitio en planta (en la rejilla de coordenadas, si la hay); el rótulo da qué es, su circuito y su altura. El cuadro
/// se rotula «CUADRO …» con su altura «h=1,80 m». No hace falta que los aparatos sean bloques ni estén en una capa
/// concreta: se reconocen por la vertical y su rótulo.
/// </summary>
public static class IsoElectricReader
{
    private static readonly Regex Height = new(@"(?<![A-Za-zÁÉÍÓÚáéíóú])h\s*[=:]?\s*(\d+(?:[.,]\d+)?)\s*(mm|cm|m)?(?![\d])", RegexOptions.IgnoreCase);
    private static readonly Regex Circuit = new(@"(?<![A-Za-z0-9])C\s*-?\s*(\d{1,2})(?![\d])(?!\s*(?:A\b|mA))", RegexOptions.IgnoreCase);
    private static readonly Regex Title = new(@"ISOM[EÉ]TRIC", RegexOptions.IgnoreCase);
    private static readonly Regex Panel = new(@"CUADRO|CGMP|CGP|\bPANEL\b", RegexOptions.IgnoreCase);

    /// <summary>Abreviaturas habituales de los planos de electricidad de vivienda.</summary>
    private static readonly (string Code, IsoDeviceKind Kind, bool Ceiling)[] Codes =
    {
        ("PL", IsoDeviceKind.Luminaria, true), ("DL", IsoDeviceKind.Luminaria, true), ("PLAFON", IsoDeviceKind.Luminaria, true),
        ("AP", IsoDeviceKind.Luminaria, false), ("APLIQUE", IsoDeviceKind.Luminaria, false), ("EM", IsoDeviceKind.Luminaria, false),
        ("I", IsoDeviceKind.Interruptor, false), ("IC", IsoDeviceKind.Interruptor, false), ("IX", IsoDeviceKind.Interruptor, false),
        ("IB", IsoDeviceKind.Interruptor, false), ("P", IsoDeviceKind.Interruptor, false), ("PU", IsoDeviceKind.Interruptor, false),
        ("TC", IsoDeviceKind.Toma, false), ("TE", IsoDeviceKind.Toma, false), ("BE", IsoDeviceKind.Toma, false),
        ("TV", IsoDeviceKind.Datos, false), ("RJ45", IsoDeviceKind.Datos, false), ("TT", IsoDeviceKind.Datos, false), ("TD", IsoDeviceKind.Datos, false),
    };

    /// <summary>Tomas de aparatos con nombre (se busca una familia con ese nombre; si no, una toma genérica).</summary>
    private static readonly string[] Appliances =
    {
        "ENCIMERA", "FRIGORIFICO", "HORNO", "PLACA", "VITROCERAMICA", "CAMPANA", "LAVADORA", "LAVAVAJILLAS", "SECADORA", "TERMO",
        "CALDERA", "BOMBA DE CALOR", "AIRE ACONDICIONADO", "CLIMATIZACION", "MICROONDAS", "EXTRACTOR", "RECUPERADOR", "TOALLERO", "RADIADOR"
    };

    public static (string Code, IsoDeviceKind Kind, bool Ceiling, string? Special) Classify(string label)
    {
        string first = Clean(label.Split('·', '|')[0]);
        string plain = PipeNetworks.Normalize(first);
        string code = plain.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        if (Panel.IsMatch(plain)) return ("CUADRO", IsoDeviceKind.Cuadro, false, null);
        foreach (var a in Appliances)
            if (plain.Contains(a)) return (first.Split(' ')[0], IsoDeviceKind.Toma, false, a);
        foreach (var (c, kind, ceiling) in Codes)
            if (code == c) return (c, kind, ceiling, null);
        // Palabras completas en lugar de abreviaturas.
        if (Regex.IsMatch(plain, "DOWNLIGHT|PUNTO DE LUZ|LUMINARIA|FOCO|PANTALLA|LED")) return (code, IsoDeviceKind.Luminaria, !plain.Contains("APLIQUE"), null);
        if (Regex.IsMatch(plain, "INTERRUPTOR|CONMUTADO|CRUZAMIENTO|PULSADOR|DETECTOR")) return (code, IsoDeviceKind.Interruptor, false, null);
        if (Regex.IsMatch(plain, "TOMA|ENCHUFE|BASE")) return (code, IsoDeviceKind.Toma, false, null);
        if (Regex.IsMatch(plain, "DATOS|TELEF|RJ|ANTENA|FIBRA|TV")) return (code, IsoDeviceKind.Datos, false, null);
        return (code, IsoDeviceKind.Otro, false, null);
    }

    public static double? ParseHeight(string text)
    {
        var m = Height.Match(text ?? "");
        if (!m.Success) return null;
        double v = double.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
        return m.Groups[2].Value.ToLowerInvariant() switch { "mm" => v, "cm" => v * 10, "m" => v * 1000, _ => v < 30 ? v * 1000 : v };
    }

    public static string? ParseCircuit(string text)
    {
        // El circuito va en su propio trozo del rótulo («· C2 ·»); en «C1 10 A · C2 16 A» (datos del cuadro) no es un punto.
        foreach (var part in (text ?? "").Split('·', '|'))
        {
            var m = Circuit.Match(part.Trim());
            if (m.Success && Regex.IsMatch(part.Trim(), @"^C\s*-?\s*\d{1,2}$", RegexOptions.IgnoreCase)) return "C" + m.Groups[1].Value;
        }
        return null;
    }

    private sealed record Pole((double X, double Y) Bottom, (double X, double Y) Top, double LengthMm, string Layer);

    /// <summary>Isométricos de electricidad del dibujo (vacío si no hay rótulos de puntos eléctricos con su vertical).</summary>
    public static List<IsoElectricView> Read(CadDrawing drawing)
    {
        double k = DrawingUnits.ToMillimeters(drawing.HeaderUnit ?? DrawingUnit.Milimetros);
        var grids = IsoGrids.Find(drawing);
        var gridSegments = grids.SelectMany(g => g.GridSegments).ToHashSet();

        // Rótulos de puntos: con altura «h» y (circuito o abreviatura conocida o nombre de aparato).
        var labels = drawing.Texts.Where(t => ParseHeight(t.Value) is not null && !Title.IsMatch(t.Value) &&
                                              (ParseCircuit(t.Value) is not null || Classify(t.Value).Kind != IsoDeviceKind.Otro)).ToList();
        if (labels.Count == 0) return new List<IsoElectricView>();

        // Verticales del papel (cualquier capa salvo la rejilla): de suelo a punto.
        var poles = drawing.Segments.Select((s, i) => (s, i)).Where(x => !gridSegments.Contains(x.i))
            .Select(x => x.s).Where(s =>
            {
                double dx = s.End.X - s.Start.X, dy = s.End.Y - s.Start.Y;
                return Math.Abs(dy) * k >= 150 && Math.Abs(dx) <= Math.Abs(dy) * Math.Tan(2 * Math.PI / 180);
            })
            .Select(s => s.Start.Y < s.End.Y
                ? new Pole((s.Start.X, s.Start.Y), (s.End.X, s.End.Y), Math.Abs(s.End.Y - s.Start.Y) * k, s.Layer)
                : new Pole((s.End.X, s.End.Y), (s.Start.X, s.Start.Y), Math.Abs(s.End.Y - s.Start.Y) * k, s.Layer))
            .ToList();
        // Verticales partidas en dos trozos (símbolo en medio): se unen las que siguen en la misma X.
        poles = MergeCollinear(poles, 2 / k);

        // Emparejar rótulo y vertical: cerca de su extremo de arriba y, sobre todo, con la misma altura que dice el rótulo.
        var pairs = new List<(int L, int P, double Cost)>();
        for (int l = 0; l < labels.Count; l++)
        {
            var t = labels[l];
            double h = ParseHeight(t.Value)!.Value;
            var at = (t.Position.X, t.Position.Y);
            for (int p = 0; p < poles.Count; p++)
            {
                double d = Math.Min(Dist(at, poles[p].Top), Dist((t.Center.X, t.Center.Y), poles[p].Top)) * k;
                if (d > 1500) continue;
                double mismatch = Math.Abs(poles[p].LengthMm - h);
                pairs.Add((l, p, d + (mismatch <= 60 ? 0 : 3000 + mismatch)));
            }
        }
        var labelPole = new Dictionary<int, int>();
        var poleUsed = new HashSet<int>();
        foreach (var (l, p, _) in pairs.OrderBy(x => x.Cost))
        {
            if (labelPole.ContainsKey(l) || poleUsed.Contains(p)) continue;
            labelPole[l] = p;
            poleUsed.Add(p);
        }

        var titles = drawing.Texts.Where(t => Title.IsMatch(t.Value)).ToList();
        var byView = new Dictionary<string, IsoElectricView>(StringComparer.Ordinal);
        var order = new List<string>();
        IsoElectricView ViewFor((double X, double Y) p)
        {
            // La rejilla que contiene el punto manda; el título es el más cercano a ella (o al punto).
            var grid = grids.Where(g => p.X >= g.Box.MinX - 1000 / k && p.X <= g.Box.MaxX + 1000 / k && p.Y >= g.Box.MinY - 1000 / k && p.Y <= g.Box.MaxY + 3000 / k)
                .OrderBy(g => Dist(p, ((g.Box.MinX + g.Box.MaxX) / 2, (g.Box.MinY + g.Box.MaxY) / 2))).FirstOrDefault();
            var refPoint = grid is null ? p : ((grid.Box.MinX + grid.Box.MaxX) / 2, (grid.Box.MinY + grid.Box.MaxY) / 2);
            string key = titles.Count > 0 ? Clean(titles.OrderBy(t => Dist(refPoint, (t.Center.X, t.Center.Y))).First().Value) : "Isométrico de electricidad";
            if (!byView.TryGetValue(key, out var v))
            {
                byView[key] = v = new IsoElectricView { Title = key, Grid = grid, UnitToMm = k };
                order.Add(key);
            }
            return v;
        }

        for (int l = 0; l < labels.Count; l++)
        {
            var t = labels[l];
            double h = ParseHeight(t.Value)!.Value;
            var (code, kind, ceiling, special) = Classify(t.Value);
            string room = RoomOf(t.Value, code);
            (double X, double Y) floor;
            bool fromDrawing = false;
            if (labelPole.TryGetValue(l, out int pi))
            {
                floor = poles[pi].Bottom;
                fromDrawing = Math.Abs(poles[pi].LengthMm - h) > 60;
            }
            else if (kind == IsoDeviceKind.Cuadro && LeaderEnd(t, drawing, k) is { } end)
                floor = (end.X, end.Y - h / k);   // la directriz llega al cuadro, a su altura
            else
            {
                ViewFor((t.Center.X, t.Center.Y)).Notes.Add($"«{Clean(t.Value)}»: no tiene su vertical dibujada (de suelo a {h:0} mm); no se coloca.");
                continue;
            }
            var view = ViewFor(floor);
            var plan = PlanOf(view.Grid, floor);
            var device = new IsoDevice(code, room, ParseCircuit(t.Value), h, kind, ceiling, special,
                new P3(0, 0, h), plan, Clean(t.Value), fromDrawing);
            if (fromDrawing)
                view.Notes.Add($"«{Clean(t.Value)}»: la vertical dibujada mide {poles[pi].LengthMm:0} mm; manda el texto (h = {h:0} mm).");
            view.Devices.Add(device);
            view.FloorPaper.Add(floor);
            if (kind == IsoDeviceKind.Cuadro)
            {
                // Datos del cuadro: los textos justo debajo del rótulo (IGA, diferencial, circuitos).
                foreach (var o in drawing.Texts.Where(o => o != t && Math.Abs(o.Position.X - t.Position.X) < 20 * Math.Max(t.Height, 1e-9) &&
                                                           o.Position.Y < t.Position.Y + t.Height && t.Position.Y - o.Position.Y < 4 * Math.Max(t.Height, 1e-9)))
                    view.PanelData.Add(Clean(o.Value));
            }
        }
        // El cuadro suele llevar el nombre en un texto y la altura en el de debajo: si no se ha leído como punto, se busca así.
        foreach (var t in drawing.Texts.Where(t => Panel.IsMatch(t.Value) && ParseHeight(t.Value) is null && !Title.IsMatch(t.Value)))
        {
            var below = drawing.Texts.Where(o => o != t && ParseHeight(o.Value) is not null && Math.Abs(o.Position.X - t.Position.X) < 10 * Math.Max(t.Height, 1e-9) &&
                                                 o.Position.Y < t.Position.Y && t.Position.Y - o.Position.Y < 3 * Math.Max(t.Height, 1e-9))
                .OrderBy(o => t.Position.Y - o.Position.Y).FirstOrDefault();
            if (below is null || LeaderEnd(t, drawing, k) is not { } end) continue;
            double h = ParseHeight(below.Value)!.Value;
            var floor = (end.X, end.Y - h / k);
            var view = ViewFor(floor);
            if (view.Devices.Any(d => d.Kind == IsoDeviceKind.Cuadro)) continue;
            var plan = PlanOf(view.Grid, floor);
            var device = new IsoDevice("CUADRO", Clean(t.Value), null, h, IsoDeviceKind.Cuadro, false, null, new P3(0, 0, h), plan,
                Clean(t.Value) + " · " + Clean(below.Value), false);
            view.Devices.Add(device);
            view.FloorPaper.Add(floor);
            view.Assumed.Add($"Cuadro: su sitio es donde acaba la directriz de «{Clean(t.Value)}», tomada a {h:0} mm del suelo (SUPUESTO: la altura es la del rótulo).");
            foreach (var o in drawing.Texts.Where(o => o != t && Math.Abs(o.Position.X - t.Position.X) < 20 * Math.Max(t.Height, 1e-9) &&
                                                       o.Position.Y < t.Position.Y && t.Position.Y - o.Position.Y < 4 * Math.Max(t.Height, 1e-9)))
                view.PanelData.Add(Clean(o.Value));
        }

        var views = order.Select(key => byView[key]).ToList();
        foreach (var view in views)
        {
            if (view.Devices.Count == 0) continue;
            // Origen local: el cuadro (o el primer punto); XY de cada punto respecto a él, en mm (el pie de la vertical está en el suelo).
            var anchor = view.Devices.FirstOrDefault(d => d.Kind == IsoDeviceKind.Cuadro) ?? view.Devices[0];
            view.AnchorName = anchor.Kind == IsoDeviceKind.Cuadro ? "el cuadro" : $"«{anchor.Label}»";
            view.PaperOrigin = view.FloorPaper[view.Devices.IndexOf(anchor)];
            var o = IsometricReader.Lift(view.PaperOrigin.X, view.PaperOrigin.Y, 0);
            for (int i = 0; i < view.Devices.Count; i++)
            {
                var d = view.Devices[i];
                var f = view.FloorPaper[i];
                var lifted = IsometricReader.Lift(f.X, f.Y, 0);
                view.Devices[i] = d with { Local = new P3((lifted.X - o.X) * k, (lifted.Y - o.Y) * k, d.HeightMm) };
            }
            var pts = view.FloorPaper;
            view.DrawingBox = (pts.Min(p => p.X), pts.Min(p => p.Y), pts.Max(p => p.X), pts.Max(p => p.Y));
            // Estancias: textos de nombre de estancia escritos en el suelo, dentro del isométrico.
            double margin = 2000 / k;
            foreach (var t in drawing.Texts.Where(t => RoomWords.IsMatch(PipeNetworks.Normalize(t.Value)) && ParseHeight(t.Value) is null &&
                                                       !Title.IsMatch(t.Value) && !t.Value.Contains('·') &&
                                                       t.Center.X >= view.DrawingBox.MinX - margin && t.Center.X <= view.DrawingBox.MaxX + margin &&
                                                       t.Center.Y >= view.DrawingBox.MinY - margin && t.Center.Y <= view.DrawingBox.MaxY + margin))
            {
                var c = (t.Center.X, t.Center.Y);
                var lifted = IsometricReader.Lift(c.Item1, c.Item2, 0);
                view.Rooms.Add((Clean(t.Value), new P3((lifted.X - o.X) * k, (lifted.Y - o.Y) * k, 0), PlanOf(view.Grid, c)));
            }
            for (int i = 0; i < view.Devices.Count; i++)
                if (RoomOfDevice(view.Devices[i], view.Rooms) is { } room)
                    view.Devices[i] = view.Devices[i] with { RoomName = room.Name, RoomLocal = room.Local, RoomPlan = room.Plan };
            if (view.Rooms.Count > 0)
                view.Notes.Add($"Estancias rotuladas: {string.Join(", ", view.Rooms.Select(r => r.Name))}. Cada toma y mecanismo mira hacia la suya " +
                               $"({view.Devices.Count(d => d.RoomName is not null)} de {view.Devices.Count} con estancia por su rótulo).");
            if (view.Grid is not null)
                view.Notes.Add($"Situación por la {view.Grid.Describe()}.");
            int other = view.Devices.Count(d => d.Kind == IsoDeviceKind.Otro);
            if (other > 0) view.Notes.Add($"{other} puntos con un rótulo que no se reconoce como toma, mecanismo o luminaria: se colocan como caja genérica.");
            if (view.Devices.All(d => d.Circuit is null)) view.Notes.Add("Los rótulos no dan circuito («C1», «C2»…).");
        }
        return views.Where(v => v.Devices.Count > 0).ToList();
    }

    private static string RoomOf(string label, string code)
    {
        string first = Clean(label.Split('·', '|')[0]);
        if (string.Equals(first, code, StringComparison.OrdinalIgnoreCase)) return "";
        if (first.StartsWith(code + " ", StringComparison.OrdinalIgnoreCase)) first = first.Substring(code.Length);
        return Clean(Regex.Replace(first, @"\bh\s*[=:]?\s*\d+(?:[.,]\d+)?\s*(mm|cm|m)?", "", RegexOptions.IgnoreCase));
    }

    /// <summary>Extremo de la directriz que sale del texto (cadena de líneas que empieza junto a él), o null.</summary>
    private static (double X, double Y)? LeaderEnd(CadText text, CadDrawing drawing, double k)
    {
        double h = text.Height > 0 ? text.Height : 50 / k;
        var segs = drawing.Segments.Concat(drawing.AnnotationGeometry).ToList();
        var start = (text.Position.X, text.Position.Y);
        var first = segs.Where(s => Math.Min(Dist((s.Start.X, s.Start.Y), start), Dist((s.End.X, s.End.Y), start)) <= 3 * h)
            .OrderBy(s => Math.Min(Dist((s.Start.X, s.Start.Y), start), Dist((s.End.X, s.End.Y), start))).FirstOrDefault();
        if (first is null) return null;
        var at = Dist((first.Start.X, first.Start.Y), start) <= Dist((first.End.X, first.End.Y), start) ? (first.End.X, first.End.Y) : (first.Start.X, first.Start.Y);
        var visited = new HashSet<CadSegment> { first };
        for (int step = 0; step < 6; step++)
        {
            var next = segs.FirstOrDefault(s => !visited.Contains(s) && s.Layer == first.Layer &&
                                                (Dist((s.Start.X, s.Start.Y), at) <= 1 / k || Dist((s.End.X, s.End.Y), at) <= 1 / k));
            if (next is null) break;
            visited.Add(next);
            at = Dist((next.Start.X, next.Start.Y), at) <= Dist((next.End.X, next.End.Y), at) ? (next.End.X, next.End.Y) : (next.Start.X, next.Start.Y);
        }
        return at;
    }

    private static List<Pole> MergeCollinear(List<Pole> poles, double tol)
    {
        var list = poles.OrderBy(p => p.Bottom.X).ThenBy(p => p.Bottom.Y).ToList();
        var merged = new List<Pole>();
        foreach (var p in list)
        {
            int i = merged.FindIndex(m => Math.Abs(m.Bottom.X - p.Bottom.X) <= tol && Math.Abs(m.Top.Y - p.Bottom.Y) <= tol);
            if (i >= 0) merged[i] = merged[i] with { Top = p.Top, LengthMm = merged[i].LengthMm + p.LengthMm };
            else merged.Add(p);
        }
        return merged;
    }

    private static readonly Regex RoomWords = new(@"(?<![A-Z])(SALON|COMEDOR|COCINA|DORMITORIO|HABITACION|BANO|ASEO|VESTIBULO|RECIBIDOR|PASILLO|DISTRIBUIDOR|TERRAZA|" +
                                                  @"LAVADERO|TENDEDERO|ESTUDIO|DESPACHO|VESTIDOR|GALERIA|BALCON|ENTRADA|HALL|LIVING|KITCHEN|BEDROOM|BATHROOM)(?![A-Z])");

    /// <summary>
    /// Estancia de un punto por su rótulo: «TC SALÓN TV» → la que se llama SALÓN…; «DORMITORIO 1 TV» → DORMITORIO 1; las tomas de
    /// cocina (horno, placa, encimera, campana, frigorífico, lavavajillas, lavadora) → COCINA (la lavadora, al LAVADERO si lo hay).
    /// null si el rótulo no la dice (se usa el lado en que está dibujado o la estancia más cercana).
    /// </summary>
    public static (string Name, P3 Local, (double X, double Y)? Plan)? RoomOfDevice(IsoDevice d, IReadOnlyList<(string Name, P3 Local, (double X, double Y)? Plan)> rooms)
    {
        if (rooms.Count == 0) return null;
        string text = PipeNetworks.Normalize(d.Room + " " + (d.Special ?? ""));
        var named = rooms.Select(r => (Room: r, N: PipeNetworks.Normalize(r.Name))).ToList();
        if (d.Special is { } sp)
        {
            string target = sp is "LAVADORA" or "SECADORA" && named.Any(r => Regex.IsMatch(r.N, "LAVADERO|TENDEDERO|GALERIA")) ? "LAVADERO|TENDEDERO|GALERIA"
                : Regex.IsMatch(sp, "ENCIMERA|FRIGORIFICO|HORNO|PLACA|VITROCERAMICA|CAMPANA|LAVAVAJILLAS|LAVADORA|SECADORA|MICROONDAS|EXTRACTOR") ? "COCINA" : "";
            if (target.Length > 0 && named.FirstOrDefault(r => Regex.IsMatch(r.N, target)) is { Room.Name: not null } k) return k.Room;
        }
        // Cabecero o mesilla: el dormitorio más cercano.
        if (Regex.IsMatch(text, "CABECERO|MESILLA") &&
            named.Where(r => Regex.IsMatch(r.N, "DORMITORIO|HABITACION|BEDROOM")).OrderBy(r => r.Room.Local.DistanceTo(new P3(d.Local.X, d.Local.Y, 0)))
                .FirstOrDefault() is { Room.Name: not null } bed) return bed.Room;
        // El nombre de estancia más largo que aparece entero en el rótulo («DORMITORIO 1»), o una palabra del rótulo en él.
        var whole = named.Where(r => text.Contains(r.N)).OrderByDescending(r => r.N.Length).FirstOrDefault();
        if (whole.Room.Name is not null) return whole.Room;
        foreach (var word in text.Split(new[] { ' ', '-' }, StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 4))
            if (named.FirstOrDefault(r => Regex.IsMatch(r.N, $@"(?<![A-Z]){Regex.Escape(word)}(?![A-Z])")) is { Room.Name: not null } m) return m.Room;
        return null;
    }

    private static (double X, double Y)? PlanOf(IsoGrid? grid, (double X, double Y) floor)
    {
        if (grid is null) return null;
        var c = grid.ToCoords(floor);
        return (c.X * grid.UnitMm, c.Y * grid.UnitMm);
    }

    private static double Dist((double X, double Y) a, (double X, double Y) b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    private static string Clean(string s) => Regex.Replace(s ?? "", @"\s+", " ").Trim();
}
