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
                if (d.Code == "IC") Add(5, "CONMUTAD", "CONMUTADOR", "3 VIAS", "3-WAY");
                else if (d.Code == "IX") Add(5, "CRUCE", "CRUZAMIENTO", "4 VIAS", "4-WAY");
                else if (d.Code is "P" or "PU") Add(5, "PULSADOR", "PUSH");
                else Add(5, "SIMPLE", "SENCILLO", "UNIPOLAR");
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
            foreach (var word in words.Where(w => w.Weight >= 5).Select(w => w.Word).Distinct())
                foreach (var file in _library.FindLike(n => PipeNetworks.Normalize(n).Contains(word)).Take(3))
                {
                    var fam = _library.LoadFile(_doc, file, _log);
                    if (fam is null) continue;
                    if (!cats.Any(c => fam.FamilyCategory?.Id.Value == (long)c)) continue;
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

/// <summary>Coloca un punto eléctrico: en la cara del muro, en un plano a su altura o en el nivel, lo que Revit admita.</summary>
internal static class ElectricPlacer
{
    private static double Ft(double mm) => mm / 304.8;

    public static (FamilyInstance? Instance, string How, bool OnWall) Place(Document doc, FamilySymbol symbol, IsoDevice d, XYZ floorPoint, Level level,
        WallFaces walls, ref View? planeView)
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
        if (placement == FamilyPlacementType.WorkPlaneBased)
            attempts.Add((d.OnCeiling ? "en un plano horizontal a su altura, mirando hacia abajo" : "sin muro cerca: en un plano vertical a su altura (SUPUESTO)", false, () =>
            {
                var plane = d.OnCeiling ? HorizontalPlane(doc, level, at, ref view) : VerticalPlane(doc, level, at, ref view);
                return doc.Create.NewFamilyInstance(plane, at, XYZ.BasisX, symbol);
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

    /// <summary>Plano de referencia vertical por el punto (para una familia de pared sin muro cerca).</summary>
    private static Reference VerticalPlane(Document doc, Level level, XYZ at, ref View? view)
    {
        var v = PlaneView(doc, level, ref view);
        var half = XYZ.BasisX.Multiply(Ft(500));
        var rp = doc.Create.NewReferencePlane(at - half, at + half, XYZ.BasisZ, v);
        return rp.GetReference();
    }
}
