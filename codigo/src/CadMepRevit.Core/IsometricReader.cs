using System.Globalization;
using System.Text.RegularExpressions;

namespace CadMepRevit.Core;

/// <summary>
/// Un tramo sacado del isométrico, ya en 3D (mm): XY respecto a la bajante principal y Z respecto al suelo del nivel.
/// <paramref name="Part"/>: trozo del isométrico al que pertenece (los trozos sin unir se pueden recolocar con un clic).
/// <paramref name="DiameterMm"/> es el diámetro o, en conductos rectangulares, el ancho; <paramref name="HeightMm"/> el alto
/// (null = redondo).
/// </summary>
public sealed record IsoPipe(string Layer, P3 Start, P3 End, double? DiameterMm, string SizeSource, double SlopeRatio, bool IsStack, int Part = 0,
    double? HeightMm = null)
{
    public double Length => Start.DistanceTo(End);
    public bool IsVertical => Math.Abs(End.Z - Start.Z) > 0.99 * Length && Length > 0;
}

/// <summary>Un aparato (o desagüe) rotulado en el isométrico: arriba de su bajada, con su Ø y su altura si las da el texto.</summary>
public sealed record IsoFixture(string Name, P3 Point, double? DiameterMm, double? HeightMm, string Text, int Part = 0, string Layer = "");

/// <summary>
/// Una válvula de corte dibujada sobre un tubo (dos triángulos unidos por la punta): su punto 3D local, la dirección del
/// tubo, el rótulo que la señala («VÁLVULAS DE CORTE BAÑO»), qué es (<paramref name="Kind"/>: general, baño, cocina,
/// bomba de calor o vacío) y si está dentro de una caja (el cuadrado dibujado a su alrededor, <paramref name="BoxSideMm"/>).
/// </summary>
public sealed record IsoValve(string Label, string Kind, string Layer, P3 Point, P3 Axis, double? DiameterMm, bool OnHorizontal,
    bool InBox = false, double BoxSideMm = 0);

/// <summary>
/// Un equipo dibujado en el isométrico (bomba de calor, termo…): su base (punto local en el suelo), su diámetro y su
/// altura medidos en el dibujo; <paramref name="BaseAssumed"/> = la base se supone en el suelo.
/// </summary>
public sealed record IsoEquipment(string Name, string Text, P3 Base, double DiameterMm, double HeightMm, bool BaseAssumed);

/// <summary>Una bajante (o montante) dibujada: XY local y, en Z, la llegada más baja de la red.</summary>
public sealed record IsoStack(string Name, int Part, P3 Point, double? DiameterMm, bool PositionEstimated, double? HeightMm = null);

/// <summary>
/// Un trozo del isométrico sin unir a los demás. <paramref name="Anchor"/> es su bajante (o su salida): la principal está
/// en 0,0; la de las demás sale del papel suponiendo la misma altura (<paramref name="Estimated"/>) y se puede fijar con un clic.
/// </summary>
public sealed record IsoPart(int Index, string AnchorName, P3 Anchor, bool Estimated);

/// <summary>Un isométrico (una vivienda, una zona…) leído y convertido a 3D.</summary>
public sealed class IsoView
{
    public string Title { get; internal set; } = "";
    /// <summary>Capa con la que se modela toda la red (la de más longitud): las uniones solo se hacen en una misma capa.</summary>
    public string Layer { get; internal set; } = "";
    public MepKind Kind { get; internal set; } = MepKind.Tuberia;
    /// <summary>Red por gravedad (saneamiento, pluviales): los tramos llevan pendiente hacia la salida.</summary>
    public bool Gravity { get; internal set; }
    public List<IsoPipe> Pipes { get; } = new();
    public List<IsoFixture> Fixtures { get; } = new();
    public List<IsoStack> Stacks { get; } = new();
    public List<IsoPart> Parts { get; } = new();
    /// <summary>Válvulas de corte dibujadas sobre la red, con su rótulo.</summary>
    public List<IsoValve> Valves { get; } = new();
    /// <summary>Equipos dibujados (bomba de calor…), para colocar su familia.</summary>
    public List<IsoEquipment> Equipment { get; } = new();
    public bool HasStack => Stacks.Count > 0;
    /// <summary>Material leído de los rótulos («PVC», «PP», «COBRE»…), el más repetido.</summary>
    public string Material { get; internal set; } = "";
    /// <summary>Lo que dicen los textos que no se modela (bote sifónico, «sube a cubierta»…) y avisos.</summary>
    public List<string> Notes { get; } = new();
    /// <summary>Valores que no da el plano y se han supuesto (van marcados SUPUESTO en el informe).</summary>
    public List<string> Assumed { get; } = new();
    /// <summary>
    /// Llegada de la bajante principal tal como está dibujada en el papel (unidades del dibujo): el punto (0, 0) local de
    /// la red. ISO-REV coloca la red ahí cuando se hace clic sobre la bajante dibujada, en cualquier punto de ella.
    /// </summary>
    public (double X, double Y) PaperOrigin { get; internal set; }
    /// <summary>Bajantes tal como están dibujadas en el papel (unidades del dibujo): su X y de qué Y a qué Y van.</summary>
    public List<(string Name, double X, double MinY, double MaxY)> PaperStacks { get; } = new();
    /// <summary>
    /// Dónde va el (0, 0) de la red si se ha hecho clic en <paramref name="click"/> (unidades del dibujo): si el clic cae
    /// sobre una bajante dibujada (a menos de <paramref name="toleranceMm"/>, en cualquier punto de su altura) o dentro del
    /// isométrico, la llegada de la bajante principal en el papel (<see cref="PaperOrigin"/>); si cae fuera, null (se usa
    /// el clic tal cual). Así da igual en qué punto de la bajante se haga clic.
    /// </summary>
    public (double X, double Y)? PaperAnchor((double X, double Y) click, double unitToMm, double toleranceMm = 500)
    {
        double tol = toleranceMm / Math.Max(unitToMm, 1e-9);
        bool onStack = PaperStacks.Any(s => Math.Abs(click.X - s.X) <= tol && click.Y >= s.MinY - tol && click.Y <= s.MaxY + tol);
        var b = DrawingBox;
        bool inside = b.MaxX > b.MinX && click.X >= b.MinX - tol && click.X <= b.MaxX + tol && click.Y >= b.MinY - tol && click.Y <= b.MaxY + tol;
        return onStack || inside ? PaperOrigin : null;
    }

    /// <summary>Rectángulo del isométrico en el dibujo (unidades del dibujo), para que el usuario lo identifique.</summary>
    public (double MinX, double MinY, double MaxX, double MaxY) DrawingBox { get; internal set; }

    /// <summary>
    /// Rejilla de coordenadas del isométrico («X=-25», «Y=40»…), si la tiene: con ella cada punto tiene sus coordenadas de
    /// la planta y la red se coloca sola. null = sin rejilla (se coloca con un clic).
    /// </summary>
    public IsoGrid? Grid { get; internal set; }
    /// <summary>Punto del papel bajo la llegada principal, en el suelo (la rejilla está en el suelo de la planta).</summary>
    public (double X, double Y) FloorOrigin { get; internal set; }
    /// <summary>Milímetros por unidad del dibujo.</summary>
    public double UnitToMm { get; internal set; } = 1;
    /// <summary>
    /// Varias instalaciones en el mismo isométrico (agua fría y caliente…): cada tramo conserva su capa y se modela en su
    /// sistema. Si no, toda la red va en <see cref="Layer"/>.
    /// </summary>
    public bool SeveralServices { get; internal set; }
    /// <summary>Choques que quedan entre instalaciones distintas (punto local en mm, holgura negativa, capas).</summary>
    public List<(P3 Point, double ClearanceMm, string LayerA, string LayerB)> Clashes { get; } = new();

    /// <summary>
    /// Coordenadas de la planta (mm, en el sistema de la rejilla: normalmente el del plano de planta de la instalación)
    /// de un punto local de la red (mm). null si el isométrico no tiene rejilla.
    /// </summary>
    public (double X, double Y)? PlanPoint(double xMm, double yMm)
    {
        if (Grid is null) return null;
        var (u, v) = IsometricReader.Project(new P3(xMm / UnitToMm, yMm / UnitToMm, 0));
        var c = Grid.ToCoords((FloorOrigin.X + u, FloorOrigin.Y + v));
        return (c.X * Grid.UnitMm, c.Y * Grid.UnitMm);
    }
    public double TotalLengthMm => Pipes.Sum(p => p.Length);
    /// <summary>Detalle de la lectura (cada tramo del papel con su dirección y los anillos que no cierran), para el informe.</summary>
    public List<string> Trace { get; } = new();

    /// <summary>
    /// Los trozos de bajante de esta planta: desde <see cref="IsometricReader.StackBelowArrivalMm"/> bajo la llegada más
    /// baja de la red (así la llegada queda en mitad de la bajante y se une con una te) y de la altura de la planta
    /// (<paramref name="storeyMm"/>), para que al repetir en todas las plantas queden continuas.
    /// </summary>
    public List<IsoPipe> StackPieces(double storeyMm)
    {
        double largest = Pipes.Select(p => p.DiameterMm ?? 0).DefaultIfEmpty(IsometricReader.DefaultDiameterMm).Max();
        double below = IsometricReader.StackBelowArrivalMm;
        return storeyMm <= 0 ? new List<IsoPipe>() : Stacks.Select(s => new IsoPipe(Layer, new P3(s.Point.X, s.Point.Y, s.Point.Z - below),
            new P3(s.Point.X, s.Point.Y, s.Point.Z - below + storeyMm),
            s.DiameterMm ?? largest, s.DiameterMm is null ? "SUPUESTO (el mayor de la red)" : "su rótulo", 0, true, s.Part,
            s.DiameterMm is null ? Pipes.Where(p => p.DiameterMm == largest).Select(p => p.HeightMm).FirstOrDefault() : s.HeightMm)).ToList();
    }
}

/// <summary>
/// Lee isométricos dibujados en CAD (proyección isométrica a 30°: los dos ejes horizontales a 30° y 150° del papel y las
/// verticales a 90°) y los convierte en tramos 3D a escala real:
/// <list type="number">
/// <item>Toma las líneas de las capas de instalaciones (tuberías, conductos…) y separa los isométricos de las plantas
/// por sus direcciones; cada isométrico se nombra por su título («ISOMÉTRICO … VIVIENDA TIPO 1A»).</item>
/// <item>Une los tramos que se tocan (también en T) y recorre la red: una línea vertical en el papel es vertical; una a
/// 30° o 150° es horizontal en ese eje; cualquier otra es horizontal en diagonal (una horizontal del papel es un tubo a
/// 45° en planta). Las longitudes son las del dibujo (escala real).</item>
/// <item>Los textos mandan sobre las alturas: «z=-0,45» fija la cota del punto rotulado; «2 %» la pendiente de su tramo
/// (subiendo desde la salida hacia los aparatos); «h=0,45 m» la altura del desagüe de cada aparato; «Ø50» el diámetro.</item>
/// </list>
/// No usa Revit: se prueba fuera con CadMepRevit.Tests.
/// </summary>
public static class IsometricReader
{
    private static readonly double Cos30 = Math.Sqrt(3) / 2;
    private const double Sin30 = 0.5;
    /// <summary>Tolerancia de ángulo (grados) para tomar una línea por vertical o por uno de los ejes isométricos.</summary>
    public const double AxisToleranceDeg = 4.0;
    /// <summary>Pendiente que se supone en redes por gravedad sin ningún rótulo de pendiente.</summary>
    public const double DefaultGravitySlope = 0.02;
    /// <summary>La bajante de cada planta empieza esto por debajo de la llegada más baja de la red (mm).</summary>
    public const double StackBelowArrivalMm = 300;
    /// <summary>Diámetro que se supone en tramos sin rótulo ni vecino rotulado (mm).</summary>
    public const double DefaultDiameterMm = 50;
    /// <summary>Agua caliente (y retorno) por encima de la fría: separación en altura entre ejes (mm).</summary>
    public const double ServiceSeparationMm = 100;

    private static readonly Regex Diameter = new(@"(?:Ø|∅|ø|DN|D\s*=)\s*(\d+(?:[.,]\d+)?)", RegexOptions.IgnoreCase);
    /// <summary>Medida de conducto rectangular «400x300», «400 × 300» (ancho x alto, mm).</summary>
    private static readonly Regex RectSize = new(@"(?<![\d.,])(\d{2,4})\s*[xX×]\s*(\d{2,4})(?!\d)");
    private static readonly Regex Slope = new(@"(\d+(?:[.,]\d+)?)\s*(%|‰)");
    private static readonly Regex HeightLabel = new(@"(?<![A-Za-z])h\s*=\s*(-?\d+(?:[.,]\d+)?)\s*(mm|cm|m)?", RegexOptions.IgnoreCase);
    private static readonly Regex Elevation = new(@"(?<![A-Za-z])z\s*=\s*(-?\d+(?:[.,]\d+)?)\s*(mm|cm|m)?", RegexOptions.IgnoreCase);
    private static readonly Regex Title = new(@"ISOM[EÉ]TRIC", RegexOptions.IgnoreCase);
    private static readonly Regex StackLayer = new(@"VERTICAL|BAJANTE|MONTANTE|STACK|RISER|COLUMNA", RegexOptions.IgnoreCase);
    /// <summary>Nombre de bajante o montante: «BF-1», «BP2», «M-1», «MT-3», «BAJANTE …», «MONTANTE …», «SHUNT …».</summary>
    private static readonly Regex StackName = new(@"(?<![A-Z0-9])(B[A-Z]{0,3}\s*-?\s*\d+|M[A-Z]{0,2}\s*-\s*\d+|BAJANTE[^Ø\d]*\d*|MONTANTE[^Ø\d]*\d*|SHUNT[^Ø\d]*\d*)", RegexOptions.IgnoreCase);
    private static readonly Regex Materials = new(@"(?<![A-Z])(PVC|PP|PPR|PE|PEX|PEAD|COBRE|CU|MULTICAPA|ACERO|FUNDICI[OÓ]N|HIERRO)(?![A-Z])", RegexOptions.IgnoreCase);
    private static readonly Regex ValveLayer = new(@"VALVUL|VÁLVUL|LLAVE|VALVE", RegexOptions.IgnoreCase);
    private static readonly Regex ValveText = new(@"V[AÁ]LVULA|LLAVE", RegexOptions.IgnoreCase);
    private static readonly Regex EquipmentLayer = new(@"EQUIP|MAQUIN", RegexOptions.IgnoreCase);
    private static readonly Regex EquipmentText = new(@"BOMBA\s+DE\s+CALOR|CALENTADOR|TERMO\b|ACUMULADOR|CALDERA|HEAT\s+PUMP|WATER\s+HEATER", RegexOptions.IgnoreCase);
    private static readonly Regex GravityWords = new(@"SANEAM|FECAL|PLUVIAL|RESIDUAL|DRENAJ|DESAG|BAJANTE|SEWER|DRAIN|SANITAR", RegexOptions.IgnoreCase);

    // ---------------------------------------------------------------- proyección

    /// <summary>Punto 3D (X por el eje de 30°, Y por el de 150°, Z arriba) en el papel.</summary>
    public static (double U, double V) Project(P3 p) => ((p.X - p.Y) * Cos30, (p.X + p.Y) * Sin30 + p.Z);

    /// <summary>Punto del papel con su cota conocida <paramref name="z"/>: su X e Y (inversa de <see cref="Project"/>).</summary>
    public static P3 Lift(double u, double v, double z)
    {
        double s = (v - z) / Sin30, d = u / Cos30;
        return new P3((s + d) / 2, (s - d) / 2, z);
    }

    /// <summary>
    /// Vector 3D de una línea del papel (du, dv): vertical si va a 90° (±4°); si no, horizontal, ajustada al eje
    /// isométrico de 30° o 150° si está a menos de 4° de él (los dibujos a mano no son exactos).
    /// </summary>
    public static (P3 Vector, string Direction) Vector(double du, double dv)
    {
        double length = Math.Sqrt(du * du + dv * dv);
        if (length < 1e-9) return (new P3(0, 0, 0), "nulo");
        double deg = (Math.Atan2(dv, du) * 180 / Math.PI + 360) % 360;
        bool Near(double target) => Math.Abs(((deg - target) % 360 + 540) % 360 - 180) <= AxisToleranceDeg;
        if (Near(90)) return (new P3(0, 0, length), "vertical");
        if (Near(270)) return (new P3(0, 0, -length), "vertical");
        if (Near(30)) return (new P3(length, 0, 0), "eje X");
        if (Near(210)) return (new P3(-length, 0, 0), "eje X");
        if (Near(150)) return (new P3(0, length, 0), "eje Y");
        if (Near(330)) return (new P3(0, -length, 0), "eje Y");
        var lifted = Lift(du, dv, 0);
        return (lifted, Near(0) || Near(180) ? "diagonal" : "otra");
    }

    /// <summary>Cota de un rótulo «z=-0,45» / «h=0,45 m» en mm (sin unidad: metros si lleva decimales y es pequeño).</summary>
    public static double? ParseLevel(string text, bool height)
    {
        var m = (height ? HeightLabel : Elevation).Match(text);
        if (!m.Success) return null;
        double value = double.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
        string unit = m.Groups[2].Value.ToLowerInvariant();
        return unit switch
        {
            "mm" => value,
            "cm" => value * 10,
            "m" => value * 1000,
            _ => Math.Abs(value) < 30 ? value * 1000 : value
        };
    }

    public static double? ParseDiameter(string text)
    {
        var m = Diameter.Match(text);
        return m.Success ? double.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture) : null;
    }

    /// <summary>Ancho y alto de un rótulo «400x300» (mm), o null.</summary>
    public static (double Width, double Height)? ParseRect(string text)
    {
        var m = RectSize.Match(text);
        return m.Success ? (double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)) : null;
    }

    public static double? ParseSlope(string text)
    {
        var m = Slope.Match(text);
        if (!m.Success) return null;
        double v = double.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
        return m.Groups[2].Value == "‰" ? v / 1000 : v / 100;
    }

    // ---------------------------------------------------------------- lectura

    private sealed class Edge
    {
        public int A, B;
        public string Layer = "";
        public P3 Vector;
        public string Direction = "";
        public bool Stack;
        public int Run = -1;
        public double? Diameter;
        /// <summary>Alto de un conducto rectangular (null = redondo o tubería).</summary>
        public double? Height;
        public string SizeSource = "";
        public double? Slope;
        public double Length2D;
    }

    /// <summary>
    /// Lee todos los isométricos del dibujo. Las plantas (líneas a 0° y 90°) se ignoran. <paramref name="accept"/> dice qué
    /// instalaciones se leen (el botón Tuberías solo las capas de tubería; Conductos solo las de conducto); null = todas.
    /// </summary>
    public static List<IsoView> Read(CadDrawing drawing, Func<MepKind, bool>? accept = null)
    {
        double k = DrawingUnits.ToMillimeters(drawing.HeaderUnit ?? DrawingUnit.Milimetros);
        double tol = Math.Max(2.0, 10.0 / k);   // 10 mm en unidades del dibujo
        // Rejillas de coordenadas: sitúan el isométrico en la planta; sus líneas no son tramos aunque estén en otra capa.
        var grids = IsoGrids.Find(drawing);
        var gridSegments = grids.SelectMany(g => g.GridSegments).ToHashSet();
        var runLayers = drawing.Segments.Where((s, i) => !gridSegments.Contains(i) && MepKinds.Suggest(s.Layer) is var kind &&
                                                         kind is not (MepKind.NoImportar or MepKind.Muro) && (accept is null || accept(kind))).ToList();

        // 1 · Tramos del papel partidos donde otro acaba en su interior (uniones en T) y nudos fusionados.
        var lines = runLayers.Select(s => new Line2((s.Start.X, s.Start.Y), (s.End.X, s.End.Y), s.Layer, s.EntityIndex)).Where(l => Dist(l.A, l.B) > tol)
            // Marcas cortas en direcciones que no son de isométrico (el corte de una bajante, flechas): no son tramos.
            .Where(l => Dist(l.A, l.B) * k >= 150 || Vector(l.B.X - l.A.X, l.B.Y - l.A.Y).Direction != "otra")
            .ToList();
        lines = RemoveDuplicates(lines, tol);
        lines = SplitAtTees(lines, Math.Max(1.0 / k, 1e-6), tol);
        lines = PruneStubs(lines, tol, 100 / k);
        var nodes = new List<(double X, double Y)>();
        // Agua fría, caliente y retorno no se unen entre sí aunque sus líneas se toquen en el papel.
        var nodeGroup = new List<int>();
        int Node((double X, double Y) p, int group)
        {
            for (int i = 0; i < nodes.Count; i++) if (nodeGroup[i] == group && Dist(nodes[i], p) <= tol) return i;
            nodes.Add(p);
            nodeGroup.Add(group);
            return nodes.Count - 1;
        }
        var edges = new List<Edge>();
        foreach (var l in lines)
        {
            int a = Node(l.A, ServiceGroup(l.Layer)), b = Node(l.B, ServiceGroup(l.Layer));
            if (a == b) continue;
            var (vec, dir) = Vector(nodes[b].X - nodes[a].X, nodes[b].Y - nodes[a].Y);
            edges.Add(new Edge { A = a, B = b, Layer = l.Layer, Vector = vec, Direction = dir, Length2D = Dist(nodes[a], nodes[b]) });
        }

        // 2 · Componentes conexas; solo las que tienen líneas en los ejes isométricos son isométricos.
        var adjacency = Enumerable.Range(0, nodes.Count).Select(_ => new List<int>()).ToList();
        for (int i = 0; i < edges.Count; i++) { adjacency[edges[i].A].Add(i); adjacency[edges[i].B].Add(i); }
        var component = Enumerable.Repeat(-1, nodes.Count).ToArray();
        var components = new List<List<int>>();
        for (int n = 0; n < nodes.Count; n++)
        {
            if (component[n] >= 0 || adjacency[n].Count == 0) continue;
            var list = new List<int>();
            var stack = new Stack<int>(new[] { n });
            component[n] = components.Count;
            while (stack.Count > 0)
            {
                int x = stack.Pop();
                list.Add(x);
                foreach (int e in adjacency[x])
                {
                    int y = edges[e].A == x ? edges[e].B : edges[e].A;
                    if (component[y] < 0) { component[y] = components.Count; stack.Push(y); }
                }
            }
            components.Add(list);
        }
        var componentEdges = components.Select((_, c) => Enumerable.Range(0, edges.Count).Where(e => component[edges[e].A] == c).ToList()).ToList();
        bool IsIsometric(int c)
        {
            double axis = componentEdges[c].Where(e => edges[e].Direction is "eje X" or "eje Y").Sum(e => edges[e].Length2D);
            double total = componentEdges[c].Sum(e => edges[e].Length2D);
            return total > 0 && axis >= 0.15 * total;
        }
        // Trocitos sueltos (marcas de corte de una bajante, símbolos) no son tramos.
        bool Tiny(int c) => componentEdges[c].Sum(e => edges[e].Length2D) * k < 200;
        var isoComponents = Enumerable.Range(0, components.Count).Where(c => !Tiny(c) && IsIsometric(c)).ToList();
        // Componentes verticales sueltas (una bajante dibujada aparte, sin tramos en los ejes) se unen a su isométrico.
        var verticalOnly = Enumerable.Range(0, components.Count)
            .Where(c => !Tiny(c) && !isoComponents.Contains(c) && componentEdges[c].All(e => edges[e].Direction == "vertical")).ToList();
        if (isoComponents.Count == 0) return new List<IsoView>();

        // 3 · Agrupar por título («ISOMÉTRICO …»): cada componente va con el título más cercano.
        var titles = drawing.Texts.Where(t => Title.IsMatch(t.Value)).ToList();
        (double, double, double, double) Box(int c)
        {
            var pts = components[c].Select(i => nodes[i]).ToList();
            return (pts.Min(p => p.X), pts.Min(p => p.Y), pts.Max(p => p.X), pts.Max(p => p.Y));
        }
        double BoxDistance((double MinX, double MinY, double MaxX, double MaxY) b, (double X, double Y) p)
        {
            double dx = Math.Max(0, Math.Max(b.MinX - p.X, p.X - b.MaxX)), dy = Math.Max(0, Math.Max(b.MinY - p.Y, p.Y - b.MaxY));
            return Math.Sqrt(dx * dx + dy * dy);
        }
        var groups = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        var groupOrder = new List<string>();
        foreach (int c in isoComponents.OrderBy(c => Box(c).Item1))
        {
            string key;
            if (titles.Count > 0)
            {
                var t = titles.OrderBy(t => BoxDistance(Box(c), (t.Center.X, t.Center.Y))).First();
                key = Clean(t.Value);
            }
            else key = $"Isométrico {groups.Count + 1}";
            if (!groups.TryGetValue(key, out var g)) { groups[key] = g = new List<int>(); groupOrder.Add(key); }
            g.Add(c);
        }
        foreach (int c in verticalOnly)
        {
            var b = Box(c);
            var near = groups.OrderBy(g => g.Value.Min(o => BoxDistance(Box(o), (b.Item1, b.Item2)))).First();
            if (near.Value.Min(o => BoxDistance(Box(o), (b.Item1, b.Item2))) * k < 1500) near.Value.Add(c);
        }

        var labelSegments = drawing.Segments.Concat(drawing.AnnotationGeometry)
            .Where(s => MepKinds.Suggest(s.Layer) == MepKind.NoImportar).ToList();
        var views = new List<IsoView>();
        foreach (string key in groupOrder)
            views.Add(BuildView(key, groups[key], components, componentEdges, edges, nodes, drawing, labelSegments, k, tol, grids));
        return views;
    }

    // ---------------------------------------------------------------- un isométrico

    private static IsoView BuildView(string title, List<int> comps, List<List<int>> components, List<List<int>> componentEdges, List<Edge> edges,
        List<(double X, double Y)> nodes, CadDrawing drawing, List<CadSegment> labelSegments, double k, double tol, List<IsoGrid> grids)
    {
        var view = new IsoView { Title = title, UnitToMm = k };
        var nodeSet = comps.SelectMany(c => components[c]).ToHashSet();
        var edgeIds = comps.SelectMany(c => componentEdges[c]).ToList();
        foreach (int e in edgeIds)
            view.Trace.Add($"Tramo del papel ({nodes[edges[e].A].X:0}, {nodes[edges[e].A].Y:0}) → ({nodes[edges[e].B].X:0}, {nodes[edges[e].B].Y:0}): {edges[e].Direction}, capa {edges[e].Layer}.");
        var minX = nodeSet.Min(n => nodes[n].X); var maxX = nodeSet.Max(n => nodes[n].X);
        var minY = nodeSet.Min(n => nodes[n].Y); var maxY = nodeSet.Max(n => nodes[n].Y);
        view.DrawingBox = (minX, minY, maxX, maxY);
        var layerLength = edgeIds.GroupBy(e => edges[e].Layer).ToDictionary(g => g.Key, g => g.Sum(e => edges[e].Length2D));
        view.Layer = layerLength.Where(kv => !StackLayer.IsMatch(kv.Key)).OrderByDescending(kv => kv.Value).Select(kv => kv.Key).FirstOrDefault()
                     ?? layerLength.OrderByDescending(kv => kv.Value).First().Key;
        view.Kind = MepKinds.Suggest(view.Layer);
        // Rejilla de coordenadas: la que cae sobre el isométrico (o la más cercana, a menos de 3 m).
        double GridDistance(IsoGrid g) => Math.Sqrt(Math.Pow(Math.Max(0, Math.Max(g.Box.MinX - maxX, minX - g.Box.MaxX)), 2) +
                                                    Math.Pow(Math.Max(0, Math.Max(g.Box.MinY - maxY, minY - g.Box.MaxY)), 2));
        view.Grid = grids.Where(g => GridDistance(g) * k <= 3000).OrderBy(GridDistance)
            .ThenByDescending(g => Math.Max(0, Math.Min(g.Box.MaxX, maxX) - Math.Max(g.Box.MinX, minX)) * Math.Max(0, Math.Min(g.Box.MaxY, maxY) - Math.Max(g.Box.MinY, minY)))
            .FirstOrDefault();
        // Varias instalaciones a presión (agua fría, caliente, retorno…) en el mismo isométrico: cada una en su capa y sistema.
        var serviceOf = layerLength.Keys.ToDictionary(l => l, l => PipeNetworks.Recognize(l));
        var services = layerLength.Keys.Where(l => !StackLayer.IsMatch(l)).Select(l => serviceOf[l]).Where(s => s != PipeService.Unknown).Distinct().ToList();
        view.SeveralServices = view.Kind == MepKind.Tuberia && services.Count >= 2 && !services.Any(PipeNetworks.IsDrainage);
        PipeService ServiceOf(int e) => serviceOf.GetValueOrDefault(edges[e].Layer);

        // Textos del isométrico: los que caen en su rectángulo ampliado.
        double margin = 2500 / k;
        var texts = drawing.Texts.Where(t => t.Center.X >= minX - margin && t.Center.X <= maxX + margin &&
                                             t.Center.Y >= minY - margin && t.Center.Y <= maxY + margin).ToList();
        double textH = texts.Where(t => t.Height > 0).Select(t => t.Height).DefaultIfEmpty(50 / k).Average();
        // Solo las tuberías van por gravedad (saneamiento, pluviales); los conductos no llevan pendiente.
        view.Gravity = view.Kind == MepKind.Tuberia && (GravityWords.IsMatch(view.Layer) || texts.Any(t => Slope.IsMatch(t.Value) && Diameter.IsMatch(t.Value)));

        var adjacency = nodeSet.ToDictionary(n => n, _ => new List<int>());
        foreach (int e in edgeIds) { adjacency[edges[e].A].Add(e); adjacency[edges[e].B].Add(e); }
        int Other(int e, int n) => edges[e].A == n ? edges[e].B : edges[e].A;
        P3 VectorFrom(int e, int from) => edges[e].A == from ? edges[e].Vector : edges[e].Vector * -1;

        // ---- Bajantes: verticales de una capa de bajantes, o verticales largas rotuladas «BF-1»/«BAJANTE» cerca.
        var stackTexts = texts.Where(t => StackName.IsMatch(t.Value) && !HeightLabel.IsMatch(t.Value)).ToList();
        double StackTextDistance(CadText t, int e) => SegmentDistance((t.Center.X, t.Center.Y), nodes[edges[e].A], nodes[edges[e].B]);
        foreach (int e in edgeIds.Where(e => edges[e].Direction == "vertical"))
            if (StackLayer.IsMatch(edges[e].Layer) || edges[e].Length2D * k >= 1000 && stackTexts.Any(t => StackTextDistance(t, e) < 12 * textH))
                edges[e].Stack = true;
        // Un tramo vertical en línea con la bajante (partida por una llegada en T) también es bajante.
        for (bool grew = true; grew;)
        {
            grew = false;
            foreach (int e in edgeIds.Where(e => !edges[e].Stack && edges[e].Direction == "vertical"))
                if (new[] { edges[e].A, edges[e].B }.SelectMany(n => adjacency[n]).Any(o => edges[o].Stack && Math.Abs(nodes[edges[o].A].X - nodes[edges[e].A].X) < tol))
                { edges[e].Stack = true; grew = true; }
        }

        // ---- Partes (trozos del isométrico sin unir entre sí): cada una con su bajante, si la tiene.
        var partOf = new Dictionary<int, int>();
        for (int p = 0; p < comps.Count; p++) foreach (int n in components[comps[p]]) partOf[n] = p;
        var partEdges = comps.Select(c => componentEdges[c]).ToList();
        var stacks = new List<(int Part, List<int> Edges, string Name, double? Diameter, int Arrival, double? Height)>();
        for (int p = 0; p < comps.Count; p++)
        {
            var se = partEdges[p].Where(e => edges[e].Stack).ToList();
            // Varias bajantes en la misma parte: se agrupan por su X en el papel.
            foreach (var group in se.GroupBy(e => Math.Round(nodes[edges[e].A].X / Math.Max(tol, 1))))
            {
                var ge = group.ToList();
                var sn = ge.SelectMany(e => new[] { edges[e].A, edges[e].B }).ToHashSet();
                var arrivals = sn.Where(n => adjacency[n].Any(e => !edges[e].Stack)).ToList();
                int arrival = (arrivals.Count > 0 ? arrivals : sn.ToList()).OrderBy(n => nodes[n].Y).First();
                stacks.Add((p, ge, "", null, arrival, null));
            }
        }
        // Nombre y Ø de cada bajante: el rótulo «BF-1 Ø110» más cercano que no tenga ya otra (el papel suele ponerlo lejos).
        var freeLabels = stackTexts.ToList();
        for (int i = 0; i < stacks.Count; i++)
        {
            var s = stacks[i];
            var label = freeLabels.OrderBy(t => s.Edges.Min(e => StackTextDistance(t, e))).FirstOrDefault();
            if (label is not null) freeLabels.Remove(label);
            var rect = label is not null ? ParseRect(label.Value) : null;
            stacks[i] = (s.Part, s.Edges, label is not null ? Clean(StackName.Match(label.Value).Value) : (view.Kind == MepKind.Conducto ? "Montante " : "Bajante ") + (i + 1),
                rect?.Width ?? (label is not null ? ParseDiameter(label.Value) : null), s.Arrival, rect?.Height);
        }
        // Parte principal: la de la bajante con el número más bajo («BF-1»), o la más larga.
        int StackNumber(string name) => Regex.Match(name, @"\d+") is { Success: true } m ? int.Parse(m.Value, CultureInfo.InvariantCulture) : 999;
        int mainPart = stacks.Count > 0
            ? stacks.OrderBy(s => StackNumber(s.Name)).ThenByDescending(s => partEdges[s.Part].Sum(e => edges[e].Length2D)).First().Part
            : Enumerable.Range(0, comps.Count).OrderByDescending(p => partEdges[p].Sum(e => edges[e].Length2D)).First();

        var zTexts = texts.Where(t => Elevation.IsMatch(t.Value)).ToList();
        int RootOf(int p)
        {
            var own = stacks.Where(s => s.Part == p).ToList();
            if (own.Count > 0) return own.OrderBy(s => StackNumber(s.Name)).First().Arrival;
            var partNodes = components[comps[p]];
            var z = zTexts.OrderBy(t => partNodes.Min(n => Dist(nodes[n], (t.Center.X, t.Center.Y)))).FirstOrDefault();
            return z is not null && partNodes.Min(n => Dist(nodes[n], (z.Center.X, z.Center.Y))) < 15 * textH
                ? partNodes.OrderBy(n => Dist(nodes[n], (z.Center.X, z.Center.Y))).First()
                : partNodes.OrderBy(n => nodes[n].Y).First();
        }
        if (stacks.Count == 0)
            view.Notes.Add("No hay bajante ni montante dibujado (vertical en una capa de bajantes o rotulada «BF-1», «BAJANTE»…): la red se coloca por su salida (el punto de la cota «z=» o el más bajo).");

        // ---- 1 · Posición «del dibujo» de cada nudo: recorrido desde la llegada a la bajante de cada parte. Las partes
        //      sueltas se colocan suponiendo su llegada a la misma altura que la principal (la profundidad que el papel no da).
        var drawn = new Dictionary<int, P3>();
        var parent = new Dictionary<int, int>();
        var roots = Enumerable.Range(0, comps.Count).ToDictionary(p => p, RootOf);
        void Walk(int start)
        {
            drawn[start] = Lift(nodes[start].X, nodes[start].Y, 0);
            var queue = new Queue<int>(new[] { start });
            while (queue.Count > 0)
            {
                int n = queue.Dequeue();
                foreach (int e in adjacency[n])
                {
                    int m = Other(e, n);
                    var p = drawn[n] + VectorFrom(e, n);
                    if (drawn.TryGetValue(m, out var known))
                    {
                        if (known.DistanceTo(p) * k > 50)
                        {
                            view.Notes.Add($"El dibujo no cierra en un anillo (desajuste de {known.DistanceTo(p) * k:0} mm): se respeta el primer camino.");
                            view.Trace.Add($"Anillo que no cierra en el punto del dibujo ({nodes[m].X:0}, {nodes[m].Y:0}), llegando por ({nodes[n].X:0}, {nodes[n].Y:0}).");
                        }
                        continue;
                    }
                    drawn[m] = p;
                    parent[m] = e;
                    queue.Enqueue(m);
                }
            }
        }
        Walk(roots[mainPart]);
        foreach (int p in Enumerable.Range(0, comps.Count).Where(p => p != mainPart)) Walk(roots[p]);
        var origin = drawn[roots[mainPart]];
        view.PaperOrigin = nodes[roots[mainPart]];
        if (comps.Count > 1)
            view.Assumed.Add($"El isométrico tiene {comps.Count} partes sin unir entre sí: la posición de las demás respecto a la principal sale del papel " +
                             "suponiendo su llegada a la misma altura (el isométrico no da la profundidad). Al colocarlo se pide un clic en cada una para fijarla.");

        // ---- 2 · Rótulos de tramo (Ø, %, material) al tramo más cercano; valen para su recorrido entre bifurcaciones.
        var runs = new List<List<int>>();
        foreach (int e in edgeIds.Where(e => !edges[e].Stack))
        {
            if (edges[e].Run >= 0) continue;
            var run = new List<int>();
            var pending = new Stack<int>(new[] { e });
            edges[e].Run = runs.Count;
            while (pending.Count > 0)
            {
                int x = pending.Pop();
                run.Add(x);
                foreach (int n in new[] { edges[x].A, edges[x].B })
                {
                    var through = adjacency[n].Where(o => !edges[o].Stack).ToList();
                    if (through.Count != 2 || adjacency[n].Count != 2) continue; // bifurcación, llegada a la bajante o extremo
                    foreach (int o in through.Where(o => edges[o].Run < 0))
                    {
                        edges[o].Run = runs.Count;
                        pending.Push(o);
                    }
                }
            }
            runs.Add(run);
        }
        var materials = new List<string>();
        var runLabels = texts.Where(t => (Diameter.IsMatch(t.Value) || RectSize.IsMatch(t.Value) || Slope.IsMatch(t.Value)) &&
                                         !HeightLabel.IsMatch(t.Value) && !StackName.IsMatch(t.Value)).ToList();
        foreach (var t in runLabels)
        {
            var c = (t.Center.X, t.Center.Y);
            // «AFS Ø32» va al tramo de agua fría aunque el de caliente pase más cerca.
            var named = view.SeveralServices ? PipeNetworks.Recognize(t.Value) : PipeService.Unknown;
            bool ServiceFits(int e) => named == PipeService.Unknown || ServiceOf(e) == named || !edgeIds.Any(o => ServiceOf(o) == named);
            int best = edgeIds.Where(e => !edges[e].Stack && ServiceFits(e))
                .OrderBy(e => SegmentDistance(c, nodes[edges[e].A], nodes[edges[e].B]) * (AlongText(t, edges[e], nodes) ? 1 : 1.6))
                .Select(e => (int?)e).FirstOrDefault() ?? -1;
            if (best < 0 || SegmentDistance(c, nodes[edges[best].A], nodes[edges[best].B]) > 10 * textH) continue;
            foreach (int e in runs[edges[best].Run])
            {
                if (ParseRect(t.Value) is { } r) { edges[e].Diameter = r.Width; edges[e].Height = r.Height; edges[e].SizeSource = "rótulo «" + Clean(t.Value) + "»"; }
                else if (ParseDiameter(t.Value) is double d) { edges[e].Diameter = d; edges[e].Height = null; edges[e].SizeSource = "rótulo «" + Clean(t.Value) + "»"; }
                if (ParseSlope(t.Value) is double s) edges[e].Slope = s;
            }
            if (Materials.Match(t.Value) is { Success: true } mm) materials.Add(mm.Value.ToUpperInvariant());
        }
        view.Material = materials.GroupBy(m => m).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault() ?? "";

        // ---- 3 · Aparatos: rótulos con «h=», con su nombre encima, unidos por su directriz al extremo libre de su bajada.
        // Extremo libre de una vertical: arriba en saneamiento (desagüe del aparato); en agua (fría, caliente) y conductos,
        // el de abajo o el de arriba (la toma del aparato, la rejilla).
        var freeTops = nodeSet.Where(n => adjacency[n].Count == 1 && edges[adjacency[n][0]].Direction == "vertical" && !edges[adjacency[n][0]].Stack
                                          && (!view.Gravity || drawn[n].Z > drawn[Other(adjacency[n][0], n)].Z)).ToList();
        var used = new HashSet<int>();
        var fixtureAt = new Dictionary<int, (string Name, double? H, double? D, string Text)>();
        foreach (var t in texts.Where(t => HeightLabel.IsMatch(t.Value)))
        {
            string name = texts.Where(o => o != t && !HeightLabel.IsMatch(o.Value) && !Diameter.IsMatch(o.Value)
                                           && Math.Abs(o.Position.X - t.Position.X) < 6 * textH && o.Position.Y > t.Position.Y && o.Position.Y - t.Position.Y < 3 * textH)
                .OrderBy(o => o.Position.Y - t.Position.Y).Select(o => Clean(o.Value)).FirstOrDefault() ?? "Aparato";
            var leaderEnd = LeaderTarget(t, labelSegments, textH, k);
            var targets = new List<(int Node, double? D)>();
            // «AFS Ø16 / ACS Ø16 h=0,55 m»: una toma por instalación, cada una la bajada de su capa más cercana a la directriz.
            var perService = view.SeveralServices ? DiametersByService(t.Value) : new List<(PipeService Service, double Mm)>();
            if (perService.Count > 0)
            {
                var near = leaderEnd ?? (t.Center.X, t.Center.Y);
                foreach (var (service, d) in perService)
                {
                    int? n = freeTops.Where(x => !used.Contains(x) && ServiceOf(adjacency[x][0]) == service && Dist(nodes[x], near) * k <= 1500)
                        .OrderBy(x => Dist(nodes[x], near)).Cast<int?>().FirstOrDefault();
                    if (n is int found) { targets.Add((found, d)); used.Add(found); }
                }
            }
            else
            {
                int? node = leaderEnd is { } end ? nodeSet.Where(n => Dist(nodes[n], end) <= Math.Max(tol * 4, 2 * textH)).OrderBy(n => Dist(nodes[n], end)).Cast<int?>().FirstOrDefault() : null;
                node ??= freeTops.Where(n => !used.Contains(n)).OrderBy(n => Dist(nodes[n], leaderEnd ?? (t.Center.X, t.Center.Y))).Cast<int?>().FirstOrDefault();
                if (node is int one) { targets.Add((one, ParseDiameter(t.Value))); used.Add(one); }
            }
            if (targets.Count == 0) { view.Notes.Add($"Rótulo «{Clean(t.Value)}» sin aparato en el dibujo: no se usa."); continue; }
            foreach (var (target, d) in targets)
            {
                fixtureAt[target] = (name, ParseLevel(t.Value, true), d, Clean(t.Value));
                if (d is double dd && parent.TryGetValue(target, out int drop) && edges[drop].Run >= 0)
                    foreach (int e in runs[edges[drop].Run].Where(e => edges[e].Diameter is null))
                    {
                        edges[e].Diameter = dd;
                        edges[e].SizeSource = view.Gravity ? $"desagüe de {name}" : $"toma de {name}";
                    }
            }
        }
        // Un desagüe nunca va a un tubo más pequeño que su salida: su recorrido toma al menos el Ø del aparato.
        foreach (var (node, f) in fixtureAt)
            if (f.D is double d && parent.TryGetValue(node, out int drop) && edges[drop].Run >= 0 &&
                runs[edges[drop].Run].Any(e => edges[e].Diameter is double x && x < d))
            {
                foreach (int e in runs[edges[drop].Run]) { edges[e].Diameter = d; edges[e].SizeSource = $"desagüe de {f.Name} (mayor que el rótulo del tramo)"; }
                view.Notes.Add($"{f.Name}: su ramal tenía un rótulo menor que su desagüe (Ø{d:0}); se usa Ø{d:0}.");
            }
        foreach (var t in texts.Where(t => Regex.IsMatch(t.Value, "BOTE|ARQUETA|REGISTRO|SUMIDERO|V[AÁ]LVULA|LLAVE|CONTADOR", RegexOptions.IgnoreCase)))
            view.Notes.Add($"«{Clean(t.Value)}»: se modela la tubería; la pieza no se coloca como familia.");
        if (texts.Any(t => Regex.IsMatch(t.Value, "SUBE|BAJA|VENTILACI|CUBIERTA|COLGAD|S[OÓ]TANO", RegexOptions.IgnoreCase)))
            view.Notes.Add($"La bajante se modela solo en esta planta: desde {StackBelowArrivalMm:0} mm bajo su llegada más baja y con la altura de la planta " +
                           "(al repetir en todas las plantas queda continua). Lo que el plano dice de arriba y abajo («" +
                           string.Join("», «", texts.Where(t => Regex.IsMatch(t.Value, "SUBE|BAJA|VENTILACI|CUBIERTA|COLGAD|S[OÓ]TANO", RegexOptions.IgnoreCase))
                               .Select(t => Clean(t.Value)).Distinct().Take(4)) + "») no se modela.");

        // ---- 4 · Diámetros sin rótulo: del mayor vecino rotulado; si no, SUPUESTO.
        for (int pass = 0; pass < runs.Count + 2; pass++)
        {
            bool changed = false;
            foreach (var run in runs.Where(r => edges[r[0]].Diameter is null))
            {
                var neighbours = run.SelectMany(e => new[] { edges[e].A, edges[e].B }).SelectMany(n => adjacency[n])
                    .Where(o => !edges[o].Stack && edges[o].Run != edges[run[0]].Run && edges[o].Diameter is not null).ToList();
                if (neighbours.Count == 0) continue;
                var biggest = neighbours.OrderByDescending(o => edges[o].Diameter!.Value).First();
                foreach (int e in run) { edges[e].Diameter = edges[biggest].Diameter; edges[e].Height = edges[biggest].Height; edges[e].SizeSource = "del tramo vecino"; }
                changed = true;
            }
            if (!changed) break;
        }
        int unlabeled = runs.Count(r => edges[r[0]].Diameter is null);
        if (unlabeled > 0)
        {
            foreach (var run in runs.Where(r => edges[r[0]].Diameter is null))
                foreach (int e in run)
                {
                    bool duct = view.Kind == MepKind.Conducto;
                    edges[e].Diameter = duct ? MepKinds.DefaultSizeMm(MepKind.Conducto) : DefaultDiameterMm;
                    edges[e].Height = duct ? MepKinds.DefaultHeightMm(MepKind.Conducto) : null;
                    edges[e].SizeSource = "SUPUESTO";
                }
            view.Assumed.Add(view.Kind == MepKind.Conducto
                ? $"{unlabeled} recorridos sin rótulo de medida ni vecino rotulado: {MepKinds.DefaultSizeMm(MepKind.Conducto):0}x{MepKinds.DefaultHeightMm(MepKind.Conducto):0} mm SUPUESTO."
                : $"{unlabeled} recorridos sin rótulo de diámetro ni vecino rotulado: Ø{DefaultDiameterMm:0} mm SUPUESTO.");
        }

        // ---- 5 · Cotas reales (los textos mandan): las pendientes suben desde la llegada a la bajante hacia los aparatos;
        //      después cada parte se sube o baja para que su punto «z=» quede a su cota; los aparatos quedan a su «h=».
        double defaultSlope = 0;
        if (view.Gravity)
        {
            var labelled = edgeIds.Where(e => edges[e].Slope is not null).Select(e => edges[e].Slope!.Value).ToList();
            defaultSlope = labelled.Count > 0 ? labelled.GroupBy(s => s).OrderByDescending(g => g.Count()).First().Key : DefaultGravitySlope;
            int without = runs.Count(r => edges[r[0]].Slope is null && r.Any(e => edges[e].Direction != "vertical"));
            if (without > 0)
                view.Assumed.Add($"{without} recorridos horizontales sin rótulo de pendiente: {defaultSlope * 100:0.##} % SUPUESTO ({(labelled.Count > 0 ? "la más repetida del isométrico" : "valor por defecto")}).");
        }
        var real = new Dictionary<int, double>();
        void Propagate(int from, double z)
        {
            real[from] = z;
            var queue = new Queue<int>(new[] { from });
            while (queue.Count > 0)
            {
                int n = queue.Dequeue();
                foreach (int e in adjacency[n].Where(e => !edges[e].Stack))
                {
                    int m = Other(e, n);
                    if (real.ContainsKey(m)) continue;
                    var v = VectorFrom(e, n);
                    double horizontal = Math.Sqrt(v.X * v.X + v.Y * v.Y) * k;
                    double dz = edges[e].Direction == "vertical" ? v.Z * k : (view.Gravity ? (edges[e].Slope ?? defaultSlope) * horizontal : v.Z * k);
                    real[m] = real[n] + dz;
                    queue.Enqueue(m);
                }
            }
        }
        double? mainArrival = null;
        foreach (int p in new[] { mainPart }.Concat(Enumerable.Range(0, comps.Count).Where(p => p != mainPart)))
        {
            var partNodes = components[comps[p]];
            int root = roots[p];
            Propagate(root, 0);
            // Otras llegadas de la misma parte a su bajante: a la altura que da el dibujo respecto a la primera.
            foreach (var s in stacks.Where(s => s.Part == p))
                foreach (int n in s.Edges.SelectMany(e => new[] { edges[e].A, edges[e].B }).Distinct()
                             .Where(n => !real.ContainsKey(n) && adjacency[n].Any(e => !edges[e].Stack)).OrderBy(n => drawn[n].Z))
                    Propagate(n, (drawn[n].Z - drawn[root].Z) * k);
            foreach (int n in partNodes.Where(n => !real.ContainsKey(n))) Propagate(n, 0);
            var z = zTexts.Where(t => partNodes.Min(n => Dist(nodes[n], (t.Center.X, t.Center.Y))) < 15 * textH)
                .OrderBy(t => partNodes.Min(n => Dist(nodes[n], (t.Center.X, t.Center.Y)))).FirstOrDefault();
            double shift;
            var fixtures = fixtureAt.Where(f => partOf[f.Key] == p && f.Value.H is not null).ToList();
            if (z is not null)
            {
                // La cota «z=» junto a una bajante es la de la llegada a ella; si no, la del punto más cercano.
                var arrivals = stacks.Where(s => s.Part == p).Select(s => s.Arrival).Where(n => Dist(nodes[n], (z.Center.X, z.Center.Y)) < 30 * textH).ToList();
                int at = arrivals.Count > 0 ? arrivals.OrderBy(n => Dist(nodes[n], (z.Center.X, z.Center.Y))).First()
                    : partNodes.Where(n => adjacency[n].Any(e => !edges[e].Stack)).OrderBy(n => Dist(nodes[n], (z.Center.X, z.Center.Y))).First();
                shift = ParseLevel(z.Value, false)!.Value - real[at];
            }
            else if (fixtures.Count > 0)
            {
                shift = fixtures[0].Value.H!.Value - real[fixtures[0].Key];
                view.Assumed.Add($"Sin cota «z=»{(comps.Count > 1 ? " en una parte" : "")}: su altura sale del desagüe de {fixtures[0].Value.Name} " +
                                 $"(h={fixtures[0].Value.H!.Value / 1000:0.##} m) y del dibujo.");
            }
            else if (mainArrival is double ma)
            {
                shift = ma - real[root];
                view.Assumed.Add("Una parte sin cota «z=» ni alturas «h=»: su llegada se pone a la misma cota que la principal (SUPUESTO).");
            }
            else
            {
                shift = 0;
                view.Assumed.Add("Sin cota «z=» ni alturas «h=»: la llegada a la bajante se pone a 0 mm del nivel (SUPUESTO).");
            }
            foreach (int n in partNodes.Where(real.ContainsKey)) real[n] += shift;
            if (p == mainPart) mainArrival = real[root];
        }
        // ---- 5b · Con rejilla de coordenadas, cada parte en su sitio: el punto del suelo bajo su llegada (el papel menos su
        //      cota real) da su posición en planta, sin suponer que todas están a la misma altura.
        if (view.Grid is not null)
        {
            (double X, double Y) Floor(int n) => (nodes[n].X, nodes[n].Y - real[n] / k);
            var floorMain = Floor(roots[mainPart]);
            view.FloorOrigin = floorMain;
            var liftedMain = Lift(floorMain.X, floorMain.Y, 0);
            foreach (int p in Enumerable.Range(0, comps.Count).Where(p => p != mainPart))
            {
                var f = Floor(roots[p]);
                var lifted = Lift(f.X, f.Y, 0);
                double dx = origin.X + lifted.X - liftedMain.X - drawn[roots[p]].X, dy = origin.Y + lifted.Y - liftedMain.Y - drawn[roots[p]].Y;
                if (Math.Abs(dx) * k < 1 && Math.Abs(dy) * k < 1) continue;
                foreach (int n in components[comps[p]].Where(drawn.ContainsKey).ToList()) drawn[n] = new P3(drawn[n].X + dx, drawn[n].Y + dy, drawn[n].Z);
            }
            view.Assumed.RemoveAll(a => a.StartsWith("El isométrico tiene", StringComparison.Ordinal));
            view.Notes.Add($"Situación por la {view.Grid.Describe()}: cada parte va en su sitio de la planta, con su cota real.");
        }

        foreach (var (node, f) in fixtureAt)
        {
            if (f.H is double h)
            {
                if (Math.Abs(real[node] - h) > 30)
                    view.Notes.Add($"{f.Name}: el dibujo da el desagüe a {real[node]:0} mm; manda el texto (h = {h:0} mm).");
                real[node] = h;
            }
            view.Fixtures.Add(new IsoFixture(f.Name, Local(drawn[node], origin, k, real[node]), f.D, f.H, f.Text, partOf[node],
                view.SeveralServices ? edges[adjacency[node][0]].Layer : view.Layer));
        }

        // ---- 5c · Válvulas de corte (dos triángulos unidos por la punta, sobre un tubo), el rótulo que las señala y la caja
        //      dibujada alrededor; equipos (bomba de calor…) rotulados con su directriz.
        FindValvesAndEquipment(view, drawing, texts, labelSegments, edgeIds, edges, nodes, drawn, real, origin, k, textH, layerLength,
            minX, minY, maxX, maxY, roots[mainPart]);

        // ---- 6 · Bajantes, partes y tramos (sin la bajante dibujada: su trozo de planta se añade al colocar).
        foreach (var s in stacks)
        {
            var stackNodes = s.Edges.SelectMany(e => new[] { edges[e].A, edges[e].B }).Where(real.ContainsKey).ToList();
            double bottom = stackNodes.Count > 0 ? stackNodes.Min(n => real[n]) : real[roots[s.Part]];
            var point = Local(drawn[s.Arrival], origin, k, bottom);
            view.Stacks.Add(new IsoStack(s.Name, s.Part, point, s.Diameter, s.Part != mainPart && view.Grid is null, s.Height));
            var paperNodes = s.Edges.SelectMany(e => new[] { edges[e].A, edges[e].B }).Distinct().Select(n => nodes[n]).ToList();
            view.PaperStacks.Add((s.Name, paperNodes.Average(n => n.X), paperNodes.Min(n => n.Y), paperNodes.Max(n => n.Y)));
        }
        for (int p = 0; p < comps.Count; p++)
        {
            var anchorStack = view.Stacks.Where(s => s.Part == p).OrderBy(s => StackNumber(s.Name)).FirstOrDefault();
            view.Parts.Add(new IsoPart(p, anchorStack?.Name ?? "salida", anchorStack?.Point ?? Local(drawn[roots[p]], origin, k, real[roots[p]]), p != mainPart && view.Grid is null));
        }
        foreach (int e in edgeIds.Where(e => !edges[e].Stack))
        {
            var a = Local(drawn[edges[e].A], origin, k, real[edges[e].A]);
            var b = Local(drawn[edges[e].B], origin, k, real[edges[e].B]);
            if (a.DistanceTo(b) < 1) continue;
            double slope = edges[e].Direction == "vertical" || !view.Gravity ? 0 : edges[e].Slope ?? defaultSlope;
            view.Pipes.Add(new IsoPipe(view.SeveralServices ? edges[e].Layer : view.Layer, a, b, edges[e].Diameter, edges[e].SizeSource, slope, false, partOf[edges[e].A], edges[e].Height));
        }
        int diagonal = edgeIds.Count(e => edges[e].Direction == "diagonal"), other = edgeIds.Count(e => edges[e].Direction == "otra");
        if (diagonal > 0) view.Notes.Add($"{diagonal} tramos dibujados en horizontal en el papel: son tubos a 45° en planta (isométrico puro). Revíselos.");
        if (other > 0) view.Notes.Add($"{other} tramos en direcciones que no son de isométrico (ni 30°, ni 150°, ni vertical): se han convertido igual, revíselos.");
        foreach (var s in view.Stacks.Where(s => s.DiameterMm is null))
            view.Assumed.Add($"{s.Name}: sin rótulo de diámetro; se usa el mayor de la red (SUPUESTO).");
        if (view.SeveralServices) SeparateServices(view, ServiceSeparationMm);
        return view;
    }

    private static readonly Regex NamedDiameter = new(@"(?<![A-Za-z])([A-Za-z]{2,5})\s*(?:Ø|∅|ø|DN)\s*(\d+(?:[.,]\d+)?)", RegexOptions.IgnoreCase);

    /// <summary>«AFS Ø16 / ACS Ø20»: el diámetro de cada instalación nombrada (vacío si el texto no nombra ninguna).</summary>
    public static List<(PipeService Service, double Mm)> DiametersByService(string text)
    {
        var list = new List<(PipeService, double)>();
        foreach (Match m in NamedDiameter.Matches(text ?? ""))
        {
            var service = PipeNetworks.Recognize(m.Groups[1].Value);
            if (service == PipeService.Unknown || list.Any(x => x.Item1 == service)) continue;
            list.Add((service, double.Parse(m.Groups[2].Value.Replace(',', '.'), CultureInfo.InvariantCulture)));
        }
        return list;
    }

    /// <summary>
    /// Agua fría y caliente dibujadas a la misma altura (el isométrico las pone juntas): la caliente (y el retorno, otros
    /// <paramref name="gapMm"/> más) sube <paramref name="gapMm"/> mm, salvo sus tomas, que siguen a la altura del rótulo.
    /// Después se comprueba que ningún tubo de una instalación toca a uno de otra (eje a eje menos los radios) y se
    /// listan los choques que queden en <see cref="IsoView.Clashes"/>.
    /// </summary>
    public static void SeparateServices(IsoView view, double gapMm)
    {
        var outlets = view.Fixtures.Select(f => f.Point).ToList();
        bool IsOutlet(P3 p) => outlets.Any(o => o.DistanceTo(p) < 1);
        // Altura de los horizontales de cada instalación (la de más longitud).
        double? LevelOf(int group) => view.Pipes.Where(p => ServiceGroup(p.Layer) == group && !p.IsVertical)
            .GroupBy(p => Math.Round(p.Start.Z / 10) * 10).OrderByDescending(g => g.Sum(p => p.Length)).Select(g => (double?)g.Key).FirstOrDefault();
        var shift = new Dictionary<int, double>();
        var before = new Dictionary<int, double>();
        if (LevelOf(1) is double cold)
            foreach (int group in new[] { 2, 3 })
                if (LevelOf(group) is double level && level < cold + (group - 1) * gapMm - 1)
                {
                    shift[group] = cold + (group - 1) * gapMm - level;
                    before[group] = level;
                }
        int moved = 0;
        for (int i = 0; i < view.Pipes.Count; i++)
        {
            var p = view.Pipes[i];
            if (!shift.TryGetValue(ServiceGroup(p.Layer), out double up)) continue;
            var a = IsOutlet(p.Start) ? p.Start : new P3(p.Start.X, p.Start.Y, p.Start.Z + up);
            var b = IsOutlet(p.End) ? p.End : new P3(p.End.X, p.End.Y, p.End.Z + up);
            view.Pipes[i] = p with { Start = a, End = b };
            moved++;
        }
        // Las válvulas de los horizontales suben con su tubo (las de las bajadas siguen en su bajada).
        for (int i = 0; i < view.Valves.Count; i++)
            if (view.Valves[i].OnHorizontal && shift.TryGetValue(ServiceGroup(view.Valves[i].Layer), out double up))
                view.Valves[i] = view.Valves[i] with { Point = new P3(view.Valves[i].Point.X, view.Valves[i].Point.Y, view.Valves[i].Point.Z + up) };
        if (moved > 0 && LevelOf(1) is double c0)
            view.Notes.Add($"Agua caliente por encima de la fría (como pide el CTE): la fría va a {c0:0} mm y la caliente, que el dibujo daba a " +
                           $"{before.GetValueOrDefault(2, c0):0} mm, pasa a {c0 + gapMm:0} mm" +
                           (shift.ContainsKey(3) ? $" (el retorno a {c0 + 2 * gapMm:0} mm)" : "") +
                           $": {gapMm:0} mm entre ejes. Las tomas siguen a la altura del rótulo.");
        // Comprobación de choques entre instalaciones distintas.
        view.Clashes.Clear();
        for (int i = 0; i < view.Pipes.Count; i++)
            for (int j = i + 1; j < view.Pipes.Count; j++)
            {
                var a = view.Pipes[i]; var b = view.Pipes[j];
                if (ServiceGroup(a.Layer) == ServiceGroup(b.Layer)) continue;
                double clearance = SegmentDistance3(a.Start, a.End, b.Start, b.End) - ((a.DiameterMm ?? 0) + (b.DiameterMm ?? 0)) / 2;
                if (clearance < 0) view.Clashes.Add((Mid3(a.Start, a.End, b.Start, b.End), clearance, a.Layer, b.Layer));
            }
        view.Notes.Add(view.Clashes.Count == 0
            ? "Comprobado: ningún tubo de agua fría toca uno de caliente o retorno."
            : $"{view.Clashes.Count} choques entre agua fría y caliente que no se han podido separar: se listan en el informe para resolverlos a mano.");
    }

    private static P3 Mid3(P3 a, P3 b, P3 c, P3 d) => new((a.X + b.X + c.X + d.X) / 4, (a.Y + b.Y + c.Y + d.Y) / 4, (a.Z + b.Z + c.Z + d.Z) / 4);

    /// <summary>Distancia mínima entre dos segmentos 3D.</summary>
    public static double SegmentDistance3(P3 p1, P3 q1, P3 p2, P3 q2)
    {
        var d1 = q1 - p1; var d2 = q2 - p2; var r = p1 - p2;
        double a = d1.Dot(d1), e = d2.Dot(d2), f = d2.Dot(r);
        double s, t;
        if (a < 1e-9 && e < 1e-9) return p1.DistanceTo(p2);
        if (a < 1e-9) { s = 0; t = Math.Clamp(f / e, 0, 1); }
        else
        {
            double c = d1.Dot(r);
            if (e < 1e-9) { t = 0; s = Math.Clamp(-c / a, 0, 1); }
            else
            {
                double b = d1.Dot(d2), den = a * e - b * b;
                s = den > 1e-9 ? Math.Clamp((b * f - c * e) / den, 0, 1) : 0;
                t = (b * s + f) / e;
                if (t < 0) { t = 0; s = Math.Clamp(-c / a, 0, 1); }
                else if (t > 1) { t = 1; s = Math.Clamp((b - c) / a, 0, 1); }
            }
        }
        return (p1 + d1 * s).DistanceTo(p2 + d2 * t);
    }

    /// <summary>Instalación de agua de una capa (1 fría, 2 caliente, 3 retorno; 0 cualquier otra): no se unen entre sí.</summary>
    private static int ServiceGroup(string layer) => PipeNetworks.Recognize(layer) switch
    {
        PipeService.Cold => 1,
        PipeService.Hot => 2,
        PipeService.Recirculation => 3,
        _ => 0
    };

    /// <summary>Qué válvula es por su rótulo: general, baño, cocina, bomba de calor (o vacío).</summary>
    public static string ValveKind(string text)
    {
        string n = PipeNetworks.Normalize(text ?? "");
        if (n.Contains("GENERAL")) return "general";
        if (Regex.IsMatch(n, "BOMBA|CALOR|TERMO|CALENTADOR|ACUMULADOR")) return "bomba de calor";
        if (Regex.IsMatch(n, "BANO|ASEO|LAVABO|DUCHA")) return "baño";
        if (Regex.IsMatch(n, "COCINA|FREGADERO")) return "cocina";
        return "";
    }

    private static void FindValvesAndEquipment(IsoView view, CadDrawing drawing, List<CadText> texts, List<CadSegment> labelSegments,
        List<int> edgeIds, List<Edge> edges, List<(double X, double Y)> nodes, Dictionary<int, P3> drawn, Dictionary<int, double> real,
        P3 origin, double k, double textH, Dictionary<string, double> layerLength, double minX, double minY, double maxX, double maxY, int mainRoot)
    {
        double margin = 1500 / k;
        bool InView(double x, double y) => x >= minX - margin && x <= maxX + margin && y >= minY - margin && y <= maxY + margin;
        var triangles = drawing.SolidTriangles.Where(t => InView(t.A.X, t.A.Y)).ToList();
        var valveSegments = drawing.Segments.Where(s => ValveLayer.IsMatch(s.Layer) && InView(s.Start.X, s.Start.Y)).ToList();
        var lines = triangles.SelectMany(t => new[] { (t.A, t.B), (t.B, t.C), (t.C, t.A) })
            .Concat(valveSegments.Select(s => (s.Start, s.End)))
            .Select(l => (new P3(l.Item1.X, l.Item1.Y, 0), new P3(l.Item2.X, l.Item2.Y, 0)))
            .Where(l => l.Item1.DistanceTo(l.Item2) > 1e-9).ToList();
        var found = new List<(IsoValve Valve, (double X, double Y) Paper)>();
        var usable = edgeIds.Where(e => !edges[e].Stack && drawn.ContainsKey(edges[e].A) && drawn.ContainsKey(edges[e].B) &&
                                        real.ContainsKey(edges[e].A) && real.ContainsKey(edges[e].B)).ToList();
        foreach (var (center, _, size) in WaterInlets.FindBowties(lines, 20 / k, 400 / k))
        {
            var c = (center.X, center.Y);
            // La instalación la dice el relleno (triángulos de la capa del tubo); si no, el tubo más cercano.
            string? filled = triangles.Where(t => layerLength.ContainsKey(t.Layer))
                .Select(t => (t.Layer, D: new[] { t.A, t.B, t.C }.Min(q => Dist((q.X, q.Y), c)))).Where(x => x.D <= size)
                .OrderBy(x => x.D).Select(x => x.Layer).FirstOrDefault();
            // Si hay un tubo de la capa del relleno bajo la válvula, es ese (fría y caliente van muy juntas en el papel).
            var sameLayer = usable.Where(e => edges[e].Layer == filled && SegmentDistance(c, nodes[edges[e].A], nodes[edges[e].B]) <= size * 0.6).ToList();
            int best = (sameLayer.Count > 0 ? sameLayer : usable).OrderBy(e => SegmentDistance(c, nodes[edges[e].A], nodes[edges[e].B]))
                .DefaultIfEmpty(-1).First();
            if (best < 0 || SegmentDistance(c, nodes[edges[best].A], nodes[edges[best].B]) > size * 0.6)
            {
                view.Notes.Add($"Válvula dibujada en ({c.X:0}, {c.Y:0}) que no está sobre ningún tubo de la red: no se coloca.");
                continue;
            }
            var ed = edges[best];
            double t = Math.Max(0, Math.Min(1, Param(c, nodes[ed.A], nodes[ed.B])));
            var point = drawn[ed.A] + (drawn[ed.B] - drawn[ed.A]) * t;
            double z = real[ed.A] + (real[ed.B] - real[ed.A]) * t;
            var axis = (Local(drawn[ed.B], origin, k, real[ed.B]) - Local(drawn[ed.A], origin, k, real[ed.A])).Normalized();
            found.Add((new IsoValve("Válvula de corte", "", view.SeveralServices ? ed.Layer : view.Layer, Local(point, origin, k, z), axis,
                ed.Diameter, ed.Direction != "vertical"), c));
        }
        // Rótulos («VÁLVULAS DE CORTE BAÑO», «LLAVE DE CORTE GENERAL AFS»): a las válvulas junto al final de su directriz, una por instalación.
        var labelled = new HashSet<int>();
        // La segunda línea del rótulo («BOMBA DE CALOR AFS / ACS» bajo «VÁLVULAS DE CORTE») forma parte de él.
        CadText? Below(CadText t) => texts.Where(o => o != t && Math.Abs(o.Position.X - t.Position.X) < 6 * textH &&
                                                      o.Position.Y < t.Position.Y && t.Position.Y - o.Position.Y < 2.5 * textH)
            .OrderBy(o => t.Position.Y - o.Position.Y).FirstOrDefault();
        var continuation = new HashSet<CadText>();
        foreach (var t in texts.Where(t => ValveText.IsMatch(t.Value)))
        {
            var below = Below(t);
            if (below is not null) continuation.Add(below);
            string full = below is null ? t.Value : t.Value + " " + below.Value;
            var end = LeaderTarget(t, labelSegments, textH, k) ?? (t.Center.X, t.Center.Y);
            // Solo las instalaciones que nombra («… GENERAL AFS»: solo la fría); la segunda, junto a la primera.
            var named = Regex.Matches(PipeNetworks.Normalize(full), @"[A-Z]{2,4}").Cast<Match>().Select(m => ServiceGroup(m.Value)).Where(g => g > 0).ToHashSet();
            var near = found.Select((f, i) => (f, i)).Where(x => !labelled.Contains(x.i) && Dist(x.f.Paper, end) * k <= 1000 &&
                                                                (named.Count == 0 || named.Contains(ServiceGroup(x.f.Valve.Layer))))
                .OrderBy(x => Dist(x.f.Paper, end)).ToList();
            var chosen = near.GroupBy(x => x.f.Valve.Layer).Select(g => g.First()).ToList();
            if (chosen.Count > 1) chosen = chosen.Where(x => Dist(x.f.Paper, chosen[0].f.Paper) * k <= 500).ToList();
            foreach (var x in chosen)
            {
                found[x.i] = (x.f.Valve with { Label = Clean(full), Kind = ValveKind(full) }, x.f.Paper);
                labelled.Add(x.i);
            }
        }
        // Caja: un cuadrado de la capa de válvulas alrededor de la válvula («en caja empotrada»), sea una polilínea o cuatro
        // líneas: una línea horizontal arriba y otra abajo, y una vertical a cada lado, a la misma distancia.
        var square = valveSegments.Where(sg => Dist((sg.Start.X, sg.Start.Y), (sg.End.X, sg.End.Y)) * k is >= 80 and <= 800).ToList();
        bool Horizontal(CadSegment sg) => Math.Abs(sg.End.Y - sg.Start.Y) * 50 < Math.Abs(sg.End.X - sg.Start.X);
        bool Vertical(CadSegment sg) => Math.Abs(sg.End.X - sg.Start.X) * 50 < Math.Abs(sg.End.Y - sg.Start.Y);
        for (int i = 0; i < found.Count; i++)
        {
            var c = found[i].Paper;
            var above = square.Where(sg => Horizontal(sg) && sg.Start.Y > c.Y && Math.Min(sg.Start.X, sg.End.X) < c.X && Math.Max(sg.Start.X, sg.End.X) > c.X)
                .Select(sg => sg.Start.Y - c.Y).DefaultIfEmpty(double.NaN).Min();
            var under = square.Where(sg => Horizontal(sg) && sg.Start.Y < c.Y && Math.Min(sg.Start.X, sg.End.X) < c.X && Math.Max(sg.Start.X, sg.End.X) > c.X)
                .Select(sg => c.Y - sg.Start.Y).DefaultIfEmpty(double.NaN).Min();
            var right = square.Where(sg => Vertical(sg) && sg.Start.X > c.X && Math.Min(sg.Start.Y, sg.End.Y) < c.Y && Math.Max(sg.Start.Y, sg.End.Y) > c.Y)
                .Select(sg => sg.Start.X - c.X).DefaultIfEmpty(double.NaN).Min();
            var left = square.Where(sg => Vertical(sg) && sg.Start.X < c.X && Math.Min(sg.Start.Y, sg.End.Y) < c.Y && Math.Max(sg.Start.Y, sg.End.Y) > c.Y)
                .Select(sg => c.X - sg.Start.X).DefaultIfEmpty(double.NaN).Min();
            if (double.IsNaN(above) || double.IsNaN(under) || double.IsNaN(right) || double.IsNaN(left)) continue;
            double w = (left + right) * k, h = (above + under) * k;
            if (w < 80 || w > 800 || Math.Abs(w - h) > 0.2 * w) continue;
            found[i] = (found[i].Valve with { InBox = true, BoxSideMm = Math.Round(Math.Max(w, h)) }, c);
        }
        view.Valves.AddRange(found.Select(f => f.Valve));
        if (found.Count > 0)
            view.Notes.Add($"{found.Count} válvulas de corte dibujadas sobre la red ({string.Join(", ", found.GroupBy(f => f.Valve.Label).Select(g => $"{g.Count()} «{g.Key}»"))}).");

        // Equipos: un rótulo («BOMBA DE CALOR») con su directriz hasta un dibujo de la capa de equipos; el cilindro da su
        // diámetro (ancho de la elipse = r·√6 en isométrico) y su altura (las verticales). La base se supone en el suelo.
        var equipmentSegments = drawing.Segments.Where(s => EquipmentLayer.IsMatch(s.Layer) && InView(s.Start.X, s.Start.Y)).ToList();
        foreach (var t in texts.Where(t => EquipmentText.IsMatch(t.Value) && !ValveText.IsMatch(t.Value) && !continuation.Contains(t)))
        {
            if (equipmentSegments.Count == 0 || LeaderTarget(t, labelSegments, textH, k) is not { } end) continue;
            var nearest = equipmentSegments.OrderBy(s => SegmentDistance(end, (s.Start.X, s.Start.Y), (s.End.X, s.End.Y))).First();
            if (SegmentDistance(end, (nearest.Start.X, nearest.Start.Y), (nearest.End.X, nearest.End.Y)) * k > 300) continue;
            var cluster = equipmentSegments.Where(s => s.Layer == nearest.Layer &&
                                                       Dist((s.Start.X, s.Start.Y), end) * k <= 2500 && Dist((s.End.X, s.End.Y), end) * k <= 2500).ToList();
            double x0 = cluster.Min(s => Math.Min(s.Start.X, s.End.X)), x1 = cluster.Max(s => Math.Max(s.Start.X, s.End.X));
            double y0 = cluster.Min(s => Math.Min(s.Start.Y, s.End.Y)), y1 = cluster.Max(s => Math.Max(s.Start.Y, s.End.Y));
            double diameter = 2 * (x1 - x0) * k / Math.Sqrt(6);
            double verticals = cluster.Where(s => Math.Abs(s.End.X - s.Start.X) * 20 < Math.Abs(s.End.Y - s.Start.Y))
                .Select(s => Math.Abs(s.End.Y - s.Start.Y) * k).DefaultIfEmpty(0).Max();
            double height = verticals > 0 ? verticals : (y1 - y0) * k - 0.7071 * diameter;
            var bottom = ((x0 + x1) / 2, y0 + 0.7071 * diameter / 2 / k);
            // Base en el suelo (cota 0): su punto del papel, a la altura relativa a la llegada principal.
            var basePoint = Local(Lift(bottom.Item1, bottom.Item2, (0 - real[mainRoot]) / k), origin, k, 0);
            string name = Clean(t.Value);
            if (view.Equipment.Any(q => q.Base.DistanceTo(basePoint) < 300)) continue;   // el mismo equipo con dos rótulos
            view.Equipment.Add(new IsoEquipment(name, name, basePoint, Math.Round(diameter / 10) * 10, Math.Round(height / 10) * 10, true));
            view.Assumed.Add($"{name}: Ø{diameter:0} mm y {height:0} mm de alto medidos en el dibujo, con la base en el suelo (SUPUESTO).");
        }
    }

    /// <summary>Punto del isométrico en el sistema local: XY respecto a la bajante (mm) y la cota real.</summary>
    private static P3 Local(P3 drawn, P3 origin, double k, double zMm) => new((drawn.X - origin.X) * k, (drawn.Y - origin.Y) * k, zMm);

    /// <summary>Extremo de la directriz que sale de junto al texto (cadena de líneas de anotación), o null.</summary>
    private static (double X, double Y)? LeaderTarget(CadText text, List<CadSegment> leaders, double textH, double k)
    {
        var start = (text.Position.X, text.Position.Y);
        double near = 2.5 * textH;
        var first = leaders.Where(s => Dist((s.Start.X, s.Start.Y), start) <= near || Dist((s.End.X, s.End.Y), start) <= near)
            .OrderBy(s => Math.Min(Dist((s.Start.X, s.Start.Y), start), Dist((s.End.X, s.End.Y), start))).FirstOrDefault();
        if (first is null) return null;
        var at = Dist((first.Start.X, first.Start.Y), start) <= Dist((first.End.X, first.End.Y), start) ? (first.End.X, first.End.Y) : (first.Start.X, first.Start.Y);
        var visited = new HashSet<CadSegment> { first };
        for (int step = 0; step < 6; step++)
        {
            var next = leaders.Where(s => !visited.Contains(s) && s.Layer == first.Layer &&
                                          (Dist((s.Start.X, s.Start.Y), at) <= 1 / k + 1e-6 || Dist((s.End.X, s.End.Y), at) <= 1 / k + 1e-6)).FirstOrDefault();
            if (next is null) break;
            visited.Add(next);
            at = Dist((next.Start.X, next.Start.Y), at) <= Dist((next.End.X, next.End.Y), at) ? (next.End.X, next.End.Y) : (next.Start.X, next.Start.Y);
        }
        return at;
    }

    private static bool AlongText(CadText t, Edge e, List<(double X, double Y)> nodes)
    {
        double a = Math.Atan2(nodes[e.B].Y - nodes[e.A].Y, nodes[e.B].X - nodes[e.A].X);
        double diff = Math.Abs(Math.Sin(a - t.RotationRad));
        return diff < Math.Sin(10 * Math.PI / 180);
    }

    /// <summary>
    /// Parte cada línea donde otra acaba en su interior (unión en T): si el extremo la toca (a menos de
    /// <paramref name="exact"/>), o si es un extremo suelto (ninguna otra línea acaba ahí) a menos de <paramref name="tol"/>.
    /// Un punto donde ya se juntan varias líneas y que solo pasa cerca de otra es un cruce del papel, no una unión.
    /// </summary>
    private static List<Line2> SplitAtTees(List<Line2> lines, double exact, double tol)
    {
        var result = lines.ToList();
        bool changed = true;
        for (int pass = 0; changed && pass < 6; pass++)
        {
            changed = false;
            // Vértice intermedio de una polilínea: lo comparten dos trozos de la misma entidad.
            bool IsFreeEnd(Line2 o, (double X, double Y) p) => !result.Any(q => !ReferenceEquals(q, o) && q.Entity == o.Entity && q.Entity >= 0 &&
                                                                                   (Dist(q.A, p) <= tol || Dist(q.B, p) <= tol));
            var endpoints = result.SelectMany(o => new[] { o.A, o.B }).ToList();
            bool Dangling((double X, double Y) p) => endpoints.Count(q => Dist(q, p) <= tol) == 1;
            var next = new List<Line2>();
            foreach (var l in result)
            {
                // Solo uniones en T de verdad: una línea en la misma dirección que se solapa (dos tramos a distinta
                // profundidad que el papel pone uno encima del otro) no parte la otra.
                // Y solo los extremos libres: el vértice intermedio de una polilínea que cae sobre otra línea es un cruce
                // en el papel (una pasa por delante de la otra), no una unión.
                var cuts = result.Where(o => !Parallel(o, l) && ServiceGroup(o.Layer) == ServiceGroup(l.Layer)).SelectMany(o => new[] { (O: o, P: o.A), (O: o, P: o.B) }).Where(x => IsFreeEnd(x.O, x.P)).Select(x => x.P)
                    .Where(p => Dist(p, l.A) > tol && Dist(p, l.B) > tol &&
                                (SegmentDistance(p, l.A, l.B) <= exact || SegmentDistance(p, l.A, l.B) <= tol && Dangling(p)))
                    .Select(p => (T: Param(p, l.A, l.B), P: p)).Where(c => c.T > 0 && c.T < 1).OrderBy(c => c.T).ToList();
                if (cuts.Count == 0) { next.Add(l); continue; }
                var from = l.A;
                foreach (var c in cuts)
                {
                    var at = (l.A.X + (l.B.X - l.A.X) * c.T, l.A.Y + (l.B.Y - l.A.Y) * c.T);
                    if (Dist(from, at) > tol) next.Add(l with { A = from, B = at });
                    from = at;
                }
                if (Dist(from, l.B) > tol) next.Add(l with { A = from });
                changed = true;
            }
            result = next;
        }
        return result;
    }

    private static bool Parallel(Line2 a, Line2 b)
    {
        double ax = a.B.X - a.A.X, ay = a.B.Y - a.A.Y, bx = b.B.X - b.A.X, by = b.B.Y - b.A.Y;
        double la = Math.Sqrt(ax * ax + ay * ay), lb = Math.Sqrt(bx * bx + by * by);
        return la > 0 && lb > 0 && Math.Abs(ax * by - ay * bx) / (la * lb) < Math.Sin(2 * Math.PI / 180);
    }

    /// <summary>Quita trocitos sueltos (con un extremo al aire) más cortos que <paramref name="minLength"/>: marcas y tapas dibujadas.</summary>
    private static List<Line2> PruneStubs(List<Line2> lines, double tol, double minLength)
    {
        var list = lines.ToList();
        for (int pass = 0; pass < 4; pass++)
        {
            int Touch((double X, double Y) p) => list.Count(o => Dist(o.A, p) <= tol || Dist(o.B, p) <= tol);
            int removed = list.RemoveAll(l => Dist(l.A, l.B) < minLength && (Touch(l.A) == 1 || Touch(l.B) == 1));
            if (removed == 0) break;
        }
        return list;
    }

    /// <summary>Quita las líneas repetidas (misma posición, en cualquier sentido) y las contenidas en otra igual de dirección.</summary>
    private static List<Line2> RemoveDuplicates(
        List<Line2> lines, double tol)
    {
        var kept = new List<Line2>();
        foreach (var l in lines.OrderByDescending(l => Dist(l.A, l.B)))
        {
            bool inside = kept.Any(o => Parallel(o, l) && SegmentDistance(l.A, o.A, o.B) <= tol && SegmentDistance(l.B, o.A, o.B) <= tol);
            if (!inside) kept.Add(l);
        }
        return kept;
    }

    /// <summary>Línea del papel con la entidad CAD de la que sale (los trozos de una polilínea comparten entidad).</summary>
    private sealed record Line2((double X, double Y) A, (double X, double Y) B, string Layer, int Entity);

    private static double Param((double X, double Y) p, (double X, double Y) a, (double X, double Y) b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, l2 = dx * dx + dy * dy;
        return l2 < 1e-18 ? 0 : ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / l2;
    }

    private static double SegmentDistance((double X, double Y) p, (double X, double Y) a, (double X, double Y) b)
    {
        double t = Math.Max(0, Math.Min(1, Param(p, a, b)));
        return Dist(p, (a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t));
    }

    private static (double X, double Y) Mid((double X, double Y) a, (double X, double Y) b) => ((a.X + b.X) / 2, (a.Y + b.Y) / 2);
    private static double Dist((double X, double Y) a, (double X, double Y) b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    private static string Clean(string s) => Regex.Replace(s ?? "", @"\s+", " ").Trim();
}
