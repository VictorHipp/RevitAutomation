using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.DB.Structure;
using CadMepRevit.Core;

namespace CadMepRevit.Revit;

/// <summary>
/// ISO-REV · Tuberías: después de la tubería de un nivel, las piezas que dibuja el isométrico de fontanería:
/// <list type="bullet">
/// <item>válvulas de corte (general, baño, cocina, bomba de calor) en su punto, cortando el tubo y conectadas, con su
/// rótulo en Comentarios;</item>
/// <item>la caja empotrada de la llave general (el cuadrado dibujado alrededor), como caja genérica;</item>
/// <item>una llave de escuadra al final de cada bajada a un aparato, con la salida perpendicular al muro, hacia la estancia;</item>
/// <item>la bomba de calor (o termo) en su sitio.</item>
/// </list>
/// Las familias salen de <see cref="IsoPartFamilies"/>. Abre su propia transacción: llamarlo dentro del TransactionGroup.
/// </summary>
public static class IsoPartsPlacer
{
    private static double Ft(double mm) => mm / 304.8;

    public static List<ElementId> Place(Document doc, Level level, IsoView view, Transform placement, FamilyLibrary? library,
        long lastIdBefore, List<string> log)
    {
        var created = new List<ElementId>();
        if (view.Valves.Count == 0 && view.Equipment.Count == 0 && (view.Gravity || view.Fixtures.Count == 0)) return created;
        XYZ At(P3 p)
        {
            var q = placement.OfPoint(new XYZ(Ft(p.X), Ft(p.Y), 0));
            return new XYZ(q.X, q.Y, level.ProjectElevation + Ft(p.Z));
        }
        List<Pipe> Pipes() => new FilteredElementCollector(doc).OfClass(typeof(Pipe)).Cast<Pipe>()
            .Where(p => p.Id.Value > lastIdBefore && p.Location is LocationCurve).ToList();
        double Distance(Pipe p, XYZ q) => ((LocationCurve)p.Location).Curve is Line l ? l.Distance(q) : double.MaxValue;
        var walls = WallFaces.Collect(doc);

        using var tx = new Transaction(doc, "ISO-REV: válvulas, llaves y equipos");
        var report = new BuildReport();
        var handling = tx.GetFailureHandlingOptions();
        handling.SetFailuresPreprocessor(new WarningDismisser(report));
        tx.SetFailureHandlingOptions(handling);
        tx.Start();
        try
        {
            // ---- Válvulas de corte.
            if (view.Valves.Count > 0)
            {
                var symbol = IsoPartFamilies.Find(doc, IsoPartKind.ValvulaCorte, library, log);
                if (symbol is null)
                    log.Add($"VÁLVULAS: no hay ninguna familia de válvula de corte (de bola) en el proyecto, en la caché de este PC ni en la biblioteca; " +
                            $"no se colocan las {view.Valves.Count}. Cárguela una vez desde Insertar › Cargar familia de Autodesk (busque " +
                            $"{IsoPartFamilies.SearchHint(IsoPartKind.ValvulaCorte)}) y repita: la próxima vez se carga sola.");
                else
                {
                    if (!symbol.IsActive) { symbol.Activate(); doc.Regenerate(); }
                    log.Add($"VÁLVULAS: familia «{symbol.FamilyName} : {symbol.Name}» para todas (la misma para la general, baño, cocina y bomba " +
                            "de calor: el rótulo va en Comentarios).");
                    foreach (var v in view.Valves)
                    {
                        var point = At(v.Point);
                        var target = Pipes().Where(p => Distance(p, point) <= Ft(60)).OrderBy(p => Distance(p, point)).FirstOrDefault();
                        string what = $"{v.Label} ({v.Layer}, Ø{v.DiameterMm:0})";
                        FamilyInstance? fi = null;
                        using (var st = new SubTransaction(doc))
                        {
                            st.Start();
                            try
                            {
                                fi = doc.Create.NewFamilyInstance(point, symbol, StructuralType.NonStructural);
                                Comment(fi, v.Label);
                                if (target is null) throw new InvalidOperationException("no hay ningún tubo creado a menos de 60 mm del punto");
                                string note = MepBuilder.InsertInlineValve(doc, level, fi, target, point);
                                st.Commit();
                                created.Add(fi.Id);
                                log.Add($"  {what}: insertada y conectada; {note}.");
                            }
                            catch (Exception ex)
                            {
                                if (st.HasStarted() && !st.HasEnded()) st.RollBack();
                                fi = PlaceLoose(doc, symbol, point, v.Label);
                                if (fi is not null) created.Add(fi.Id);
                                log.Add($"  {what}: {(fi is null ? "NO COLOCADA" : "colocada sin conectar")} ({ex.Message}). Revísela.");
                            }
                        }
                        if (v.InBox)
                        {
                            var normal = walls.Nearest(point, Ft(IsoElectricReach))?.Normal ?? Perpendicular(target);
                            double side = Math.Max(150, Math.Round(v.BoxSideMm / 10) * 10);
                            var box = Box(doc, point, normal, side, 100, "Caja empotrada · " + v.Label);
                            if (box is not null)
                            {
                                created.Add(box.Id);
                                log.Add($"  Caja empotrada de «{v.Label}»: caja genérica de {side:0}x{side:0}x100 mm alrededor de la válvula " +
                                        "(SUPUESTO: el dibujo da el cuadrado, no su medida real; el fondo de 100 mm es supuesto).");
                            }
                        }
                    }
                }
            }

            // ---- Llaves de escuadra al final de las bajadas (agua fría y caliente; en saneamiento no hay).
            if (!view.Gravity && view.Fixtures.Count > 0)
            {
                var symbol = IsoPartFamilies.Find(doc, IsoPartKind.LlaveEscuadra, library, log);
                if (symbol is null)
                    log.Add($"LLAVES DE ESCUADRA: no hay ninguna familia en el proyecto, en la caché de este PC ni en la biblioteca; no se colocan las " +
                            $"{view.Fixtures.Count}. Cárguela una vez desde Insertar › Cargar familia de Autodesk (busque " +
                            $"{IsoPartFamilies.SearchHint(IsoPartKind.LlaveEscuadra)}) y repita.");
                else
                {
                    if (!symbol.IsActive) { symbol.Activate(); doc.Regenerate(); }
                    log.Add($"LLAVES DE ESCUADRA: familia «{symbol.FamilyName} : {symbol.Name}».");
                    foreach (var f in view.Fixtures)
                    {
                        var point = At(f.Point);
                        var drop = Pipes().Where(p => ((LocationCurve)p.Location).Curve is Line l &&
                                                      Math.Min(l.GetEndPoint(0).DistanceTo(point), l.GetEndPoint(1).DistanceTo(point)) <= Ft(30))
                            .FirstOrDefault();
                        var outward = walls.Nearest(point, Ft(IsoElectricReach))?.Normal;
                        string what = $"{f.Name} ({f.Layer}, h={f.Point.Z:0} mm)";
                        using var st = new SubTransaction(doc);
                        st.Start();
                        try
                        {
                            if (drop is null) throw new InvalidOperationException("no hay ninguna bajada creada que acabe en la toma");
                            var fi = doc.Create.NewFamilyInstance(point, symbol, StructuralType.NonStructural);
                            Comment(fi, $"Llave de {f.Name}");
                            string note = MepBuilder.AttachAngleStop(doc, fi, drop, point, outward);
                            st.Commit();
                            created.Add(fi.Id);
                            log.Add($"  {what}: conectada al final de la bajada; {note}.");
                        }
                        catch (Exception ex)
                        {
                            if (st.HasStarted() && !st.HasEnded()) st.RollBack();
                            log.Add($"  {what}: NO COLOCADA ({ex.Message}).");
                        }
                    }
                }
            }

            // ---- Equipos (bomba de calor, termo).
            foreach (var q in view.Equipment)
            {
                var basePoint = At(q.Base);
                var symbol = IsoPartFamilies.Find(doc, IsoPartKind.BombaCalor, library, log);
                Element? placed = null;
                if (symbol is not null)
                {
                    if (!symbol.IsActive) { symbol.Activate(); doc.Regenerate(); }
                    using var st = new SubTransaction(doc);
                    st.Start();
                    try
                    {
                        var fi = doc.Create.NewFamilyInstance(new XYZ(basePoint.X, basePoint.Y, level.ProjectElevation), symbol, level, StructuralType.NonStructural);
                        Comment(fi, q.Text);
                        st.Commit();
                        placed = fi;
                        log.Add($"EQUIPO «{q.Name}»: familia «{symbol.FamilyName} : {symbol.Name}» en su sitio, sobre el suelo (SUPUESTO). " +
                                "Sus conectores no coinciden con los tubos del isométrico: conéctela a mano.");
                    }
                    catch (Exception ex)
                    {
                        if (st.HasStarted() && !st.HasEnded()) st.RollBack();
                        log.Add($"EQUIPO «{q.Name}»: Revit no admite la familia ahí ({ex.Message}).");
                    }
                }
                if (placed is null)
                {
                    placed = Cylinder(doc, basePoint, q.DiameterMm, q.HeightMm, q.Text);
                    log.Add($"EQUIPO «{q.Name}»: {(placed is null ? "no colocado" : $"cilindro genérico de Ø{q.DiameterMm:0} y {q.HeightMm:0} mm (las medidas del dibujo)")}" +
                            (symbol is null ? $"; no hay familia de bomba de calor (cargue una desde Insertar › Cargar familia de Autodesk, busque {IsoPartFamilies.SearchHint(IsoPartKind.BombaCalor)})." : "."));
                }
                if (placed is not null) created.Add(placed.Id);
            }
            tx.Commit();
        }
        catch (Exception ex)
        {
            if (tx.HasStarted() && !tx.HasEnded()) tx.RollBack();
            log.Add("No se pudieron colocar las válvulas, llaves y equipos: " + ex.Message);
            created.Clear();
        }
        foreach (var p in report.Problems.Take(10)) log.Add("  " + p);
        return created;
    }

    /// <summary>Distancia máxima al muro para orientar una llave o una caja (mm).</summary>
    private const double IsoElectricReach = 700;

    private static XYZ Perpendicular(Pipe? pipe)
    {
        if (pipe?.Location is LocationCurve { Curve: Line l })
        {
            var d = l.Direction;
            var n = new XYZ(-d.Y, d.X, 0);
            if (n.GetLength() > 1e-6) return n.Normalize();
        }
        return XYZ.BasisY;
    }

    private static FamilyInstance? PlaceLoose(Document doc, FamilySymbol symbol, XYZ point, string comment)
    {
        using var st = new SubTransaction(doc);
        st.Start();
        try
        {
            var fi = doc.Create.NewFamilyInstance(point, symbol, StructuralType.NonStructural);
            Comment(fi, comment);
            st.Commit();
            return fi;
        }
        catch
        {
            if (st.HasStarted() && !st.HasEnded()) st.RollBack();
            return null;
        }
    }

    private static void Comment(Element e, string text)
    {
        try { if (e.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS) is { IsReadOnly: false } c) c.Set(text); } catch { /* opcional */ }
    }

    /// <summary>Caja genérica (modelo genérico, DirectShape) centrada en el punto, con su frente mirando a <paramref name="normal"/>.</summary>
    private static DirectShape? Box(Document doc, XYZ center, XYZ normal, double sideMm, double depthMm, string name)
    {
        try
        {
            var n = new XYZ(normal.X, normal.Y, 0);
            n = n.GetLength() > 1e-6 ? n.Normalize() : XYZ.BasisY;
            var w = XYZ.BasisZ.CrossProduct(n).Normalize();
            double s = Ft(sideMm) / 2, d = Ft(depthMm);
            var o = center - n * (d / 2);
            var c = new[] { o - w * s - XYZ.BasisZ * s, o + w * s - XYZ.BasisZ * s, o + w * s + XYZ.BasisZ * s, o - w * s + XYZ.BasisZ * s };
            var loop = new CurveLoop();
            for (int i = 0; i < 4; i++) loop.Append(Line.CreateBound(c[i], c[(i + 1) % 4]));
            var solid = GeometryCreationUtilities.CreateExtrusionGeometry(new List<CurveLoop> { loop }, n, d);
            return Shape(doc, solid, name);
        }
        catch { return null; }
    }

    /// <summary>Cilindro genérico (DirectShape) para un equipo sin familia.</summary>
    private static DirectShape? Cylinder(Document doc, XYZ basePoint, double diameterMm, double heightMm, string name)
    {
        try
        {
            double r = Ft(Math.Max(100, diameterMm)) / 2;
            var loop = new CurveLoop();
            loop.Append(Arc.Create(basePoint + XYZ.BasisX * r, basePoint - XYZ.BasisX * r, basePoint + XYZ.BasisY * r));
            loop.Append(Arc.Create(basePoint - XYZ.BasisX * r, basePoint + XYZ.BasisX * r, basePoint - XYZ.BasisY * r));
            var solid = GeometryCreationUtilities.CreateExtrusionGeometry(new List<CurveLoop> { loop }, XYZ.BasisZ, Ft(Math.Max(100, heightMm)));
            return Shape(doc, solid, name);
        }
        catch { return null; }
    }

    private static DirectShape Shape(Document doc, Solid solid, string name)
    {
        var ds = DirectShape.CreateElement(doc, new ElementId(BuiltInCategory.OST_GenericModel));
        ds.ApplicationId = "CadMepRevit";
        ds.ApplicationDataId = "ISO-REV · " + name;
        ds.SetShape(new GeometryObject[] { solid });
        Comment(ds, name);
        return ds;
    }
}
