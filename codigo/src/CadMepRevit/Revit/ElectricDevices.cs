using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using CadMepRevit.Core;

namespace CadMepRevit.Revit;

/// <summary>
/// Familia de Revit para cada punto eléctrico del isométrico: primero las cargadas en el proyecto (la que más palabras del
/// rótulo lleva en su nombre: «toma», «conmutador», «horno»…), después la biblioteca de familias (por nombre y las
/// genéricas de Revit) y, si no, cualquiera de su categoría (marcada genérica). Necesita una transacción abierta.
/// </summary>
internal sealed class ElectricFamilies
{
    private readonly Document _doc;
    private readonly FamilyLibrary? _library;
    private readonly List<string> _log;
    private readonly Dictionary<string, (FamilySymbol Symbol, string Name, bool Generic)?> _cache = new(StringComparer.Ordinal);

    public ElectricFamilies(Document doc, FamilyLibrary? library, List<string> log) { _doc = doc; _library = library; _log = log; }

    public static BuiltInCategory[] Categories(IsoDeviceKind kind) => kind switch
    {
        IsoDeviceKind.Luminaria => new[] { BuiltInCategory.OST_LightingFixtures },
        IsoDeviceKind.Interruptor => new[] { BuiltInCategory.OST_LightingDevices, BuiltInCategory.OST_ElectricalFixtures },
        IsoDeviceKind.Toma => new[] { BuiltInCategory.OST_ElectricalFixtures },
        IsoDeviceKind.Datos => new[] { BuiltInCategory.OST_DataDevices, BuiltInCategory.OST_CommunicationDevices, BuiltInCategory.OST_TelephoneDevices, BuiltInCategory.OST_ElectricalFixtures },
        IsoDeviceKind.Cuadro => new[] { BuiltInCategory.OST_ElectricalEquipment },
        _ => new[] { BuiltInCategory.OST_ElectricalFixtures }
    };

    public static string CategoryLabel(IsoDeviceKind kind) => kind switch
    {
        IsoDeviceKind.Luminaria => "luminaria",
        IsoDeviceKind.Interruptor => "dispositivo de iluminación (interruptor)",
        IsoDeviceKind.Toma => "aparato eléctrico (toma)",
        IsoDeviceKind.Datos => "dispositivo de datos o telecomunicaciones",
        IsoDeviceKind.Cuadro => "equipo eléctrico (cuadro)",
        _ => "aparato eléctrico"
    };

    /// <summary>Palabras (sin acentos, en mayúsculas) que el nombre de la familia o el tipo debería llevar, con su peso.</summary>
    public static List<(string Word, int Weight)> Keywords(IsoDevice d)
    {
        var k = new List<(string, int)>();
        string text = PipeNetworks.Normalize(d.Text);
        void Add(int w, params string[] words) { foreach (var x in words) k.Add((x, w)); }
        if (d.Special is { } special) Add(10, special, special.Split(' ')[0]);
        switch (d.Kind)
        {
            case IsoDeviceKind.Luminaria:
                if (d.Code == "DL") Add(5, "DOWNLIGHT", "EMPOTRAD", "FOCO", "RECESSED");
                else if (d.Code is "AP" or "APLIQUE") Add(5, "APLIQUE", "PARED", "MURO", "WALL", "SCONCE");
                else Add(5, "PUNTO DE LUZ", "PLAFON", "TECHO", "CEILING", "PORTALAMPARAS");
                Add(1, "LUMINARIA", "LUZ", "LIGHT");
                break;
            case IsoDeviceKind.Interruptor:
                // En España el conmutado es el «tridireccional» (3-way) de las familias de Autodesk y el de cruce el de
                // «cuatro direcciones» (4-way); el simple, «unipolar».
                if (d.Code == "IC") Add(5, "CONMUTAD", "CONMUTADOR", "TRIDIRECCIONAL", "3 VIAS", "3-WAY", "THREE");
                else if (d.Code == "IX") Add(5, "CRUCE", "CRUZAMIENTO", "CUATRO", "TETRADIRECCIONAL", "4 VIAS", "4-WAY", "FOUR");
                else if (d.Code is "P" or "PU") Add(5, "PULSADOR", "PUSH");
                else Add(5, "SIMPLE", "SENCILLO", "UNIPOLAR", "SINGLE", "1 VIA");
                Add(2, "INTERRUPTOR", "SWITCH", "MECANISMO");
                break;
            case IsoDeviceKind.Toma:
                Add(3, "TOMA", "ENCHUFE", "RECEPTACLE", "SCHUKO", "BASE");
                if (text.Contains("DOBLE")) Add(2, "DOBLE", "DUPLEX");
                if (text.Contains("IP55") || text.Contains("TERRAZA") || text.Contains("EXTERIOR")) Add(4, "EXTERIOR", "ESTANCA", "IP55", "IP44");
                if (d.Special is null) Add(1, "SIMPLE", "16A", "16 A");
                break;
            case IsoDeviceKind.Datos:
                if (text.Contains("TV") || text.Contains("ANTENA")) Add(5, "TV", "RTV", "ANTENA");
                else if (text.Contains("TEL")) Add(5, "TELEFONO", "TLF", "PHONE");
                else Add(5, "RJ45", "DATOS", "DATA");
                Add(2, "TOMA");
                break;
            case IsoDeviceKind.Cuadro:
                Add(5, "CUADRO", "PANEL", "CGMP");
                if (text.Contains("MONOF")) Add(2, "MONOF");
                Add(1, "VIVIENDA", "EMPOTRAD");
                break;
        }
        return k;
    }

    /// <summary>¿El archivo está en una carpeta de la biblioteca de electricidad, iluminación o telecomunicaciones?</summary>
    private static bool IsElectricFolder(string file)
    {
        // Solo las carpetas por debajo de la biblioteca: «C:\ProgramData» lleva «DATA» y no dice nada de la familia.
        string n = PipeNetworks.Normalize(Path.GetDirectoryName(file) ?? "");
        int lib = n.LastIndexOf("LIBRARIES", StringComparison.Ordinal);
        if (lib >= 0) n = n.Substring(lib + 9);
        else n = n.Replace("PROGRAMDATA", "");
        return System.Text.RegularExpressions.Regex.IsMatch(n,
            @"ELECTRIC|ILUMINA|LIGHTING|LUMINAR|TELECOM|COMUNICACION|DATOS|(?<![A-Z])MEP(?![A-Z])|INSTALACION|ENERGIA|POWER|MECANISMO");
    }

    public (FamilySymbol Symbol, string Name, bool Generic)? For(IsoDevice d)
    {
        string key = $"{d.Kind}|{d.Code}|{d.Special}|{PipeNetworks.Normalize(d.Text).Contains("DOBLE")}|{PipeNetworks.Normalize(d.Text).Contains("IP55")}";
        if (_cache.TryGetValue(key, out var cached)) return cached;
        var result = Find(d);
        _cache[key] = result;
        return result;
    }

    private (FamilySymbol Symbol, string Name, bool Generic)? Find(IsoDevice d)
    {
        var cats = Categories(d.Kind);
        var words = Keywords(d);
        int Score(FamilySymbol s)
        {
            string n = PipeNetworks.Normalize((s.FamilyName ?? "") + " " + s.Name);
            return words.Where(w => n.Contains(w.Word)).Sum(w => w.Weight);
        }
        List<FamilySymbol> Symbols() => new FilteredElementCollector(_doc).OfClass(typeof(FamilySymbol)).WherePasses(new ElementMulticategoryFilter(cats))
            .Cast<FamilySymbol>().ToList();
        // Una toma de un aparato (horno, placa…) necesita su nombre; sin él, vale la toma genérica.
        int need = d.Special is not null ? 10 : 1;
        (FamilySymbol, string, bool)? Pick(List<FamilySymbol> list, int min)
        {
            var best = list.Select(s => (S: s, Score: Score(s))).Where(x => x.Score >= min).OrderByDescending(x => x.Score).ThenBy(x => x.S.FamilyName.Length).FirstOrDefault();
            return best.S is null ? null : (best.S, $"{best.S.FamilyName} : {best.S.Name}", false);
        }
        if (Pick(Symbols(), need) is { } own) return own;

        // Biblioteca: primero por nombre (las palabras más fuertes), después las genéricas de Revit de su clase.
        if (_library is not null)
        {
            // Solo archivos de carpetas de electricidad, iluminación o telecomunicaciones (una «placa» o un «cuadro» de
            // rotulación de otras carpetas no son una toma ni un cuadro eléctrico). Si aun así la familia cargada es de otra
            // categoría, se quita del proyecto.
            foreach (var word in words.Where(w => w.Weight >= 5).Select(w => w.Word).Distinct())
                foreach (var file in _library.FindLike(n => PipeNetworks.Normalize(n).Contains(word)).Where(IsElectricFolder).Take(3))
                {
                    var fam = _library.LoadFile(_doc, file, _log);
                    if (fam is null) continue;
                    if (!cats.Any(c => fam.FamilyCategory?.Id.Value == (long)c))
                    {
                        try { _doc.Delete(fam.Id); _log.Add($"Familia «{fam.Name}» quitada: no es de {CategoryLabel(d.Kind)}."); } catch { /* en uso */ }
                        continue;
                    }
                    if (Pick(Symbols(), need) is { } loaded) return loaded;
                }
            var (role, pseudo) = d.Kind switch
            {
                IsoDeviceKind.Luminaria => (BlockRole.Luminaria, d.Code == "DL" ? "DOWNLIGHT" : d.Code is "AP" or "APLIQUE" ? "APLIQUE" : "PUNTO DE LUZ"),
                IsoDeviceKind.Interruptor => (BlockRole.MandoIluminacion, "INTERRUPTOR"),
                IsoDeviceKind.Datos => (BlockRole.Electrico, PipeNetworks.Normalize(d.Text).Contains("TV") ? "TV" : "RJ45"),
                IsoDeviceKind.Cuadro => (BlockRole.Electrico, "CUADRO"),
                _ => (BlockRole.Electrico, "TOMA")
            };
            foreach (var name in BlockFamilies.GenericFamiliesFor(role, pseudo))
            {
                var fam = _library.Ensure(_doc, name, _log);
                if (fam is null) continue;
                if (Pick(Symbols(), need) is { } named) return named;
                var first = fam.GetFamilySymbolIds().Select(id => _doc.GetElement(id)).OfType<FamilySymbol>().FirstOrDefault();
                if (first is not null) return (first, $"{first.FamilyName} : {first.Name}", true);
            }
        }
        // Sin el nombre del aparato: la toma (o lo que sea) que mejor encaja sin él, marcada genérica.
        if (d.Special is not null && Pick(Symbols(), 1) is { } socket)
        {
            _log.Add($"Sin familia propia para «{d.Special.ToLowerInvariant()}»: se usa «{socket.Item2}».");
            return (socket.Item1, socket.Item2, true);
        }
        var any = Symbols().FirstOrDefault();
        return any is null ? null : (any, $"{any.FamilyName} : {any.Name}", true);
    }
}

/// <summary>Caras de muro del proyecto y de los modelos vinculados (arquitectura), para colgar tomas y mecanismos.</summary>
internal sealed class WallFaces
{
    public sealed record Candidate(Wall Wall, RevitLinkInstance? Link, Transform ToHost, Curve AxisHost, double HalfWidthFt, double MinZ, double MaxZ);
    public List<Candidate> Walls { get; } = new();

    public static WallFaces Collect(Document doc)
    {
        var result = new WallFaces();
        void Add(Document d, RevitLinkInstance? link, Transform t)
        {
            foreach (var w in new FilteredElementCollector(d).OfClass(typeof(Wall)).Cast<Wall>())
            {
                if (w.Location is not LocationCurve lc || lc.Curve is null) continue;
                var bb = w.get_BoundingBox(null);
                if (bb is null) continue;
                Curve axis;
                try { axis = lc.Curve.CreateTransformed(t); } catch { continue; }
                double z1 = t.OfPoint(bb.Min).Z, z2 = t.OfPoint(bb.Max).Z;
                result.Walls.Add(new Candidate(w, link, t, axis, w.Width / 2, Math.Min(z1, z2), Math.Max(z1, z2)));
            }
        }
        try { Add(doc, null, Transform.Identity); } catch { /* sin muros propios */ }
        try
        {
            foreach (var link in new FilteredElementCollector(doc).OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>())
                if (link.GetLinkDocument() is { } ld) Add(ld, link, link.GetTotalTransform());
        }
        catch { /* vínculos sin cargar */ }
        return result;
    }

    /// <summary>
    /// Cara del muro más cercana al punto (a su altura): referencia (del vínculo si es de la arquitectura vinculada), punto
    /// sobre la cara, normal hacia el punto y dirección del muro. null si no hay ninguna a menos de <paramref name="reachFt"/>.
    /// </summary>
    public (Reference Face, XYZ OnFace, XYZ Normal, XYZ Along, Candidate Wall, double DistanceFt)? Nearest(XYZ point, double reachFt)
    {
        (Reference, XYZ, XYZ, XYZ, Candidate, double)? best = null;
        foreach (var c in Walls.Where(c => point.Z >= c.MinZ - 0.05 && point.Z <= c.MaxZ + 0.05))
        {
            var flat = new XYZ(point.X, point.Y, c.AxisHost.GetEndPoint(0).Z);
            var proj = c.AxisHost.Project(flat);
            if (proj is null) continue;
            double toAxis = proj.XYZPoint.DistanceTo(flat);
            double toFace = Math.Abs(toAxis - c.HalfWidthFt);
            if (toFace > reachFt || best is { } b && toFace >= b.Item6) continue;
            if (FaceToward(c, point) is not { } face) continue;
            best = (face.Ref, face.OnFace, face.Normal, face.Along, c, toFace);
        }
        return best;
    }

    private static (Reference Ref, XYZ OnFace, XYZ Normal, XYZ Along)? FaceToward(Candidate c, XYZ point)
    {
        var toLocal = c.ToHost.Inverse;
        var local = toLocal.OfPoint(point);
        (Reference, XYZ, XYZ, XYZ)? best = null;
        double bestDistance = double.MaxValue;
        foreach (var side in new[] { ShellLayerType.Exterior, ShellLayerType.Interior })
        {
            IList<Reference> refs;
            try { refs = HostObjectUtils.GetSideFaces(c.Wall, side); } catch { continue; }
            foreach (var r in refs)
            {
                if (c.Wall.GetGeometryObjectFromReference(r) is not PlanarFace face) continue;
                // La cara que mira hacia el punto, y el punto sobre ella.
                var n = face.FaceNormal;
                double signed = (local - face.Origin).DotProduct(n);
                if (signed < -0.01) continue;
                var onPlane = local - n.Multiply(signed);
                var hit = face.Project(local);
                double distance = hit?.Distance ?? signed + 10;
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                var reference = c.Link is null ? r : r.CreateLinkReference(c.Link);
                var along = n.CrossProduct(XYZ.BasisZ);
                best = (reference, c.ToHost.OfPoint(hit?.XYZPoint ?? onPlane), c.ToHost.OfVector(n).Normalize(),
                        along.IsZeroLength() ? XYZ.BasisX : c.ToHost.OfVector(along).Normalize());
            }
        }
        return best;
    }
}

/// <summary>
/// Líneas de los CAD del proyecto que hacen de muro donde no hay muros de Revit (la arquitectura es un CAD vinculado, o
/// viene dentro del propio isométrico): la más cercana al punto da la pared y su normal mira hacia la estancia del punto.
/// </summary>
internal sealed class CadWallLines
{
    private readonly List<(XYZ A, XYZ B)> _lines;
    private CadWallLines(List<(XYZ A, XYZ B)> lines) => _lines = lines;
    public int Count => _lines.Count;

    public static CadWallLines Collect(Document doc) => new(CadPlacement.CadLines(doc, 250 / 304.8));

    /// <summary>
    /// Línea más cercana (en planta) a menos de <paramref name="reachFt"/>: el pie del punto sobre ella, la normal hacia la
    /// estancia (<paramref name="room"/>, si se sabe; si no, hacia el lado en que está dibujado el punto) y la dirección de la línea.
    /// </summary>
    public (XYZ Foot, XYZ Normal, XYZ Along, double DistanceFt, bool Assumed)? Nearest(XYZ p, double reachFt, XYZ? room)
    {
        var q = new XYZ(p.X, p.Y, 0);
        (XYZ A, XYZ B)? best = null;
        double bestD = reachFt;
        XYZ? bestFoot = null;
        foreach (var (a, b) in _lines)
        {
            var ab = b - a;
            double len2 = ab.DotProduct(ab);
            double t = Math.Max(0, Math.Min(1, (q - a).DotProduct(ab) / len2));
            var foot = a + ab * t;
            double d = foot.DistanceTo(q);
            if (d < bestD) { bestD = d; best = (a, b); bestFoot = foot; }
        }
        if (best is not { } line || bestFoot is null) return null;
        var along = (line.B - line.A).Normalize();
        var n = new XYZ(-along.Y, along.X, 0);
        bool assumed = false;
        if (room is not null && Math.Abs((new XYZ(room.X, room.Y, 0) - bestFoot).DotProduct(n)) > 1e-3)
        {
            if ((new XYZ(room.X, room.Y, 0) - bestFoot).DotProduct(n) < 0) n = n.Negate();
        }
        else if (Math.Abs((q - bestFoot).DotProduct(n)) > 5 / 304.8)
        {
            if ((q - bestFoot).DotProduct(n) < 0) n = n.Negate();
        }
        else assumed = true;
        return (bestFoot, n, along, bestD, assumed);
    }
}

/// <summary>Coloca un punto eléctrico: en la cara del muro, en un plano a su altura o en el nivel, lo que Revit admita.</summary>
internal static class ElectricPlacer
{
    private static double Ft(double mm) => mm / 304.8;

    public static (FamilyInstance? Instance, string How, bool OnWall) Place(Document doc, FamilySymbol symbol, IsoDevice d, XYZ floorPoint, Level level,
        WallFaces walls, CadWallLines cadWalls, XYZ? room, ref View? planeView)
    {
        if (!symbol.IsActive) { symbol.Activate(); doc.Regenerate(); }
        var placement = symbol.Family?.FamilyPlacementType ?? FamilyPlacementType.Invalid;
        var at = new XYZ(floorPoint.X, floorPoint.Y, level.ProjectElevation + Ft(d.HeightMm));
        var attempts = new List<(string How, bool Wall, Func<FamilyInstance> Make)>();
        View? view = planeView;

        if (!d.OnCeiling && walls.Nearest(at, Ft(IsoElectricCommandReach)) is { } face)
        {
            string wallName = face.Wall.Link is null ? $"muro {face.Wall.Wall.Id}" : $"muro {face.Wall.Wall.Id} del vínculo «{face.Wall.Link.Name}»";
            var onFace = new XYZ(face.OnFace.X, face.OnFace.Y, at.Z);
            string moved = $"(a {face.DistanceFt * 304.8:0} mm del punto del isométrico)";
            if (placement == FamilyPlacementType.WorkPlaneBased)
                attempts.Add(($"en la cara del {wallName} {moved}", true, () => doc.Create.NewFamilyInstance(face.Face, onFace, face.Along, symbol)));
            if (placement == FamilyPlacementType.OneLevelBasedHosted && face.Wall.Link is null)
                attempts.Add(($"alojado en el {wallName} {moved}", true, () =>
                {
                    var fi = doc.Create.NewFamilyInstance(new XYZ(onFace.X, onFace.Y, level.ProjectElevation), symbol, face.Wall.Wall, level, StructuralType.NonStructural);
                    SetElevation(fi, Ft(d.HeightMm));
                    if (fi.CanFlipFacing && fi.FacingOrientation.DotProduct(face.Normal) < 0) fi.flipFacing();
                    return fi;
                }));
            attempts.Add(($"junto al {wallName}, en el nivel con su altura {moved}", true, () =>
            {
                var fi = doc.Create.NewFamilyInstance(new XYZ(onFace.X, onFace.Y, level.ProjectElevation), symbol, level, StructuralType.NonStructural);
                SetElevation(fi, Ft(d.HeightMm));
                FaceTo(doc, fi, face.Normal);
                return fi;
            }));
        }
        // Sin muro de Revit: la línea del CAD más cercana hace de muro; el punto va sobre ella mirando hacia su estancia.
        else if (!d.OnCeiling && cadWalls.Nearest(at, Ft(CadWallReachMm), room) is { } cad)
        {
            var onLine = new XYZ(cad.Foot.X, cad.Foot.Y, at.Z);
            string toward = d.RoomName is { } r ? $"mirando hacia {r}" : cad.Assumed ? "mirando a un lado supuesto (SUPUESTO)" : "mirando hacia el lado en que está dibujado";
            string how = $"en la línea de muro del CAD (a {cad.DistanceFt * 304.8:0} mm del punto del isométrico), {toward}";
            if (placement == FamilyPlacementType.WorkPlaneBased)
                attempts.Add((how, true, () =>
                {
                    var plane = VerticalPlane(doc, level, onLine, cad.Normal, ref view);
                    return doc.Create.NewFamilyInstance(plane, onLine, cad.Along, symbol);
                }));
            attempts.Add((how + ", en el nivel con su altura", true, () =>
            {
                var fi = doc.Create.NewFamilyInstance(new XYZ(onLine.X, onLine.Y, level.ProjectElevation), symbol, level, StructuralType.NonStructural);
                SetElevation(fi, Ft(d.HeightMm));
                FaceTo(doc, fi, cad.Normal);
                return fi;
            }));
        }
        if (placement == FamilyPlacementType.WorkPlaneBased)
            attempts.Add((d.OnCeiling ? "en un plano horizontal a su altura, mirando hacia abajo" : "sin muro cerca: en un plano vertical a su altura (SUPUESTO)", false, () =>
            {
                var normal = room is null ? XYZ.BasisY : new XYZ(room.X - at.X, room.Y - at.Y, 0) is { } v && v.GetLength() > 1e-6 ? v.Normalize() : XYZ.BasisY;
                var plane = d.OnCeiling ? HorizontalPlane(doc, level, at, ref view) : VerticalPlane(doc, level, at, normal, ref view);
                return doc.Create.NewFamilyInstance(plane, at, d.OnCeiling ? XYZ.BasisX : XYZ.BasisZ.CrossProduct(normal), symbol);
            }));
        attempts.Add((d.OnCeiling ? "en el nivel, con su altura" : "sin muro cerca: en el nivel con su altura (SUPUESTO)", false, () =>
        {
            var fi = doc.Create.NewFamilyInstance(floorPoint, symbol, level, StructuralType.NonStructural);
            SetElevation(fi, Ft(d.HeightMm));
            return fi;
        }));
        attempts.Add(("en su punto, sin nivel", false, () => doc.Create.NewFamilyInstance(at, symbol, StructuralType.NonStructural)));

        var errors = new List<string>();
        foreach (var (how, wall, make) in attempts)
        {
            using var st = new SubTransaction(doc);
            st.Start();
            try
            {
                var fi = make();
                doc.Regenerate();
                st.Commit();
                planeView = view;
                return (fi, how, wall);
            }
            catch (Exception ex)
            {
                errors.Add(ex.Message);
                if (st.HasStarted() && !st.HasEnded()) st.RollBack();
            }
        }
        planeView = view;
        return (null, string.Join("; ", errors.Distinct().Take(3)), false);
    }

    private const double IsoElectricCommandReach = CadMepRevit.Commands.IsoElectricCommand.WallReachMm;
    /// <summary>Distancia máxima del punto a una línea del CAD para tomarla como su muro (mm).</summary>
    private const double CadWallReachMm = 350;

    /// <summary>
    /// Caja genérica (modelo genérico) para un punto sin familia: en su sitio y a su altura, con el frente hacia la
    /// estancia si hay muro cerca. Cuadro 450 mm, luminaria 250 mm, el resto 90 mm. El rótulo va en Comentarios.
    /// </summary>
    public static Element? Marker(Document doc, IsoDevice d, XYZ floorPoint, Level level, WallFaces walls)
    {
        try
        {
            var at = new XYZ(floorPoint.X, floorPoint.Y, level.ProjectElevation + Ft(d.HeightMm));
            var face = d.OnCeiling ? null : walls.Nearest(at, Ft(IsoElectricCommandReach));
            var n = face?.Normal ?? XYZ.BasisY;
            var center = face is { } f ? new XYZ(f.OnFace.X, f.OnFace.Y, at.Z) : at;
            double side = Ft(d.Kind switch { IsoDeviceKind.Cuadro => 450, IsoDeviceKind.Luminaria => 250, _ => 90 }) / 2;
            double depth = Ft(d.Kind == IsoDeviceKind.Cuadro ? 120 : 50);
            var w = XYZ.BasisZ.CrossProduct(new XYZ(n.X, n.Y, 0).Normalize());
            var up = d.OnCeiling ? w.CrossProduct(XYZ.BasisZ) : XYZ.BasisZ;
            var normal = d.OnCeiling ? XYZ.BasisZ.Negate() : new XYZ(n.X, n.Y, 0).Normalize();
            var c = new[] { center - w * side - up * side, center + w * side - up * side, center + w * side + up * side, center - w * side + up * side };
            var loop = new CurveLoop();
            for (int i = 0; i < 4; i++) loop.Append(Line.CreateBound(c[i], c[(i + 1) % 4]));
            var solid = GeometryCreationUtilities.CreateExtrusionGeometry(new List<CurveLoop> { loop }, normal, depth);
            var ds = DirectShape.CreateElement(doc, new ElementId(BuiltInCategory.OST_GenericModel));
            ds.ApplicationId = "CadMepRevit";
            ds.ApplicationDataId = "ISO-REV · " + d.Label;
            ds.SetShape(new GeometryObject[] { solid });
            string text = (d.Circuit is null ? "" : d.Circuit + " · ") + d.Text + " (sin familia: caja genérica)";
            if (ds.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS) is { IsReadOnly: false } cm) cm.Set(text);
            return ds;
        }
        catch { return null; }
    }

    /// <summary>Circuito y rótulo en Comentarios, y el circuito en un parámetro «Circuito» de la familia si lo tiene.</summary>
    public static void WriteCircuit(FamilyInstance fi, IsoDevice d)
    {
        string text = (d.Circuit is null ? "" : d.Circuit + " · ") + d.Text;
        try { if (fi.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS) is { IsReadOnly: false } c) c.Set(text); } catch { /* opcional */ }
        if (d.Circuit is null) return;
        try
        {
            foreach (Parameter p in fi.Parameters)
            {
                if (p.IsReadOnly || p.StorageType != StorageType.String) continue;
                string name = PipeNetworks.Normalize(p.Definition?.Name ?? "");
                if (name.Contains("CIRCUITO") || name == "CIRCUIT" || name.Contains("CIRCUIT NAME")) p.Set(d.Circuit);
            }
        }
        catch { /* opcional */ }
    }

    private static void SetElevation(FamilyInstance fi, double ft)
    {
        foreach (var bip in new[] { BuiltInParameter.INSTANCE_ELEVATION_PARAM, BuiltInParameter.INSTANCE_FREE_HOST_OFFSET_PARAM })
            if (fi.get_Parameter(bip) is { IsReadOnly: false, StorageType: StorageType.Double } p && p.Set(ft)) return;
    }

    /// <summary>Gira el elemento para que su frente mire hacia <paramref name="normal"/> (fuera del muro).</summary>
    private static void FaceTo(Document doc, FamilyInstance fi, XYZ normal)
    {
        doc.Regenerate();
        var facing = fi.FacingOrientation;
        double angle = Math.Atan2(normal.Y, normal.X) - Math.Atan2(facing.Y, facing.X);
        if (Math.Abs(angle) < 1e-6 || fi.Location is not LocationPoint lp) return;
        ElementTransformUtils.RotateElement(doc, fi.Id, Line.CreateBound(lp.Point, lp.Point + XYZ.BasisZ), angle);
    }

    private static View PlaneView(Document doc, Level level, ref View? view) =>
        view ??= new FilteredElementCollector(doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>()
                     .Where(v => !v.IsTemplate).OrderByDescending(v => v.GenLevel?.Id == level.Id).FirstOrDefault() ?? doc.ActiveView;

    /// <summary>Plano de referencia horizontal centrado en el punto, con su cara hacia abajo (como un techo).</summary>
    private static Reference HorizontalPlane(Document doc, Level level, XYZ at, ref View? view)
    {
        var v = PlaneView(doc, level, ref view);
        var half = XYZ.BasisX.Multiply(Ft(500));
        var rp = doc.Create.NewReferencePlane(at - half, at + half, new XYZ(0, -1, 0), v);
        return rp.GetReference();
    }

    /// <summary>
    /// Plano de referencia vertical por el punto con su cara mirando a <paramref name="normal"/> (la estancia): las familias
    /// basadas en cara colocadas en él miran hacia ahí.
    /// </summary>
    private static Reference VerticalPlane(Document doc, Level level, XYZ at, XYZ normal, ref View? view)
    {
        var v = PlaneView(doc, level, ref view);
        var n = new XYZ(normal.X, normal.Y, 0);
        n = n.GetLength() > 1e-6 ? n.Normalize() : XYZ.BasisY;
        // Normal del plano = (libre − burbuja) × corte = (Z × n) × Z = n.
        var along = XYZ.BasisZ.CrossProduct(n).Multiply(Ft(500));
        var rp = doc.Create.NewReferencePlane(at - along, at + along, XYZ.BasisZ, v);
        return rp.GetReference();
    }
}
