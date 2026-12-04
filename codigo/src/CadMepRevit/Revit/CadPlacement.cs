using Autodesk.Revit.DB;
using CadMepRevit.Core;

namespace CadMepRevit.Revit;

/// <summary>
/// Dónde va el plano en el proyecto (lo usan los cinco botones de modelar). Si ese mismo DWG/DXF está VINCULADO o
/// IMPORTADO en el proyecto, todo se coloca exactamente encima de él: con su desplazamiento y su giro, aunque el usuario
/// lo haya movido o lo vinculara «centro a centro», solo en una vista o con otra unidad.
/// La posición no se saca de la caja que da Revit (incluye textos, sombreados y restos lejanos, y no existe si el CAD
/// está solo en una vista): se ENCAJA la geometría. Los extremos de las líneas del dibujo tienen que caer sobre los
/// vértices del CAD en Revit; si su transformación no los hace caer, se busca el desplazamiento que sí
/// (<see cref="CadRegistration"/>).
/// Si el plano no está, se prueba con los demás CAD del proyecto (p. ej. la base de arquitectura con las mismas
/// coordenadas). Si nada encaja, se vincula el plano en su sitio y se modela encima de él.
/// </summary>
public static class CadPlacement
{
    /// <summary>
    /// Archivos DWG/DXF VINCULADOS en el proyecto que existen en disco (sin repetir), con los seleccionados por el usuario
    /// primero. Sirve para abrir el cuadro de elegir plano ya en el archivo que se vinculó con Insertar › Vincular CAD.
    /// Si algo no se puede leer se omite: es solo una ayuda.
    /// </summary>
    public static List<(string Path, bool Selected)> LinkedCadFiles(Document doc, ICollection<ElementId> selection)
    {
        var files = new List<(string Path, bool Selected)>();
        try
        {
            foreach (var ii in new FilteredElementCollector(doc).OfClass(typeof(ImportInstance)).Cast<ImportInstance>()
                         .Where(ii => ii.IsLinked).OrderByDescending(ii => selection.Contains(ii.Id)))
            {
                var typeId = ii.GetTypeId();
                if (!ExternalFileUtils.IsExternalFileReference(doc, typeId)) continue;
                string path = ModelPathUtils.ConvertModelPathToUserVisiblePath(
                    ExternalFileUtils.GetExternalFileReference(doc, typeId).GetAbsolutePath());
                if (Path.GetExtension(path).ToUpperInvariant() is not (".DWG" or ".DXF") || !File.Exists(path)) continue;
                if (files.Any(f => string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase))) continue;
                files.Add((path, selection.Contains(ii.Id)));
            }
        }
        catch { /* solo es una ayuda para el cuadro de elegir plano */ }
        return files;
    }

    /// <summary>Un CAD del proyecto (vinculado o importado), para la lista de «¿qué plano modelar?».</summary>
    /// <param name="Path">Archivo en disco (solo vinculados; un CAD importado no guarda su ruta).</param>
    /// <param name="Where">Nivel o vista en la que está, para el usuario.</param>
    public sealed record ProjectCad(ElementId Id, string Name, string? Path, bool Linked, bool FileExists, string Where,
                                    bool VisibleInActiveView, bool Selected);

    /// <summary>
    /// Todos los DWG/DXF vinculados o importados en el proyecto, uno por instancia: primero el seleccionado en la vista,
    /// después los visibles en la vista activa. Si algo no se puede leer se omite.
    /// </summary>
    public static List<ProjectCad> ProjectCads(Document doc, View? activeView, ICollection<ElementId> selection)
    {
        var list = new List<ProjectCad>();
        try
        {
            var visible = new HashSet<ElementId>();
            if (activeView != null && !activeView.IsTemplate)
            {
                try { foreach (var id in new FilteredElementCollector(doc, activeView.Id).OfClass(typeof(ImportInstance)).ToElementIds()) visible.Add(id); }
                catch { /* vistas sin colector (tablas, planos): nada visible */ }
            }
            foreach (var ii in new FilteredElementCollector(doc).OfClass(typeof(ImportInstance)).Cast<ImportInstance>())
            {
                string name = doc.GetElement(ii.GetTypeId())?.Name ?? "";
                string? path = null;
                if (ii.IsLinked && ExternalFileUtils.IsExternalFileReference(doc, ii.GetTypeId()))
                {
                    try
                    {
                        path = ModelPathUtils.ConvertModelPathToUserVisiblePath(
                            ExternalFileUtils.GetExternalFileReference(doc, ii.GetTypeId()).GetAbsolutePath());
                    }
                    catch { path = null; }
                }
                string ext = System.IO.Path.GetExtension(path ?? name).ToUpperInvariant();
                if (ext is not (".DWG" or ".DXF")) continue;
                string where;
                if (ii.ViewSpecific && doc.GetElement(ii.OwnerViewId) is View v) where = $"Solo en la vista «{v.Name}»";
                else if (doc.GetElement(ii.LevelId) is Level lv) where = $"Nivel «{lv.Name}»";
                else where = "Todas las vistas";
                list.Add(new ProjectCad(ii.Id, name, path, ii.IsLinked, path != null && File.Exists(path), where,
                                        visible.Contains(ii.Id), selection.Contains(ii.Id)));
            }
        }
        catch { /* solo es una ayuda: si falla, se elige el archivo como antes */ }
        return list.OrderByDescending(c => c.Selected).ThenByDescending(c => c.VisibleInActiveView)
                   .ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static double Ft(double mm) => UnitUtils.ConvertToInternalUnits(mm, UnitTypeId.Millimeters);
    private static double M(double ft) => UnitUtils.ConvertFromInternalUnits(ft, UnitTypeId.Meters);

    /// <summary>
    /// Transformación (pies, del DWG leído al proyecto) y explicación para el informe. T = null: coordenadas del DWG.
    /// Present = este mismo archivo está vinculado o importado en el proyecto (aunque no se haya podido usar).
    /// </summary>
    public static (Transform? T, string Note, bool Present) Find(Document doc, string cadPath, CadDrawing drawing, double unitToMm,
        ElementId? preferred = null)
    {
        string file = Path.GetFileName(cadPath);
        var (lines, blocks) = CadRegistration.DrawingPoints(drawing, Ft(unitToMm), Ft(5));
        string counts = $"{lines.Count} puntos de líneas y centros de círculos, {blocks.Count} de inserción de bloques";
        string uncheckedPoints = $"{counts}; 0 coincidencias comprobadas.";
        bool present = false;
        try
        {
            var all = new FilteredElementCollector(doc).OfClass(typeof(ImportInstance)).Cast<ImportInstance>().ToList();
            string NameOf(ImportInstance ii) => doc.GetElement(ii.GetTypeId())?.Name ?? "";
            // El CAD elegido en la lista va primero (el mismo archivo puede estar vinculado en varias plantas o vistas).
            var same = all.Where(ii => string.Equals(NameOf(ii), file, StringComparison.OrdinalIgnoreCase))
                          .OrderByDescending(ii => preferred != null && ii.Id == preferred).ToList();
            present = same.Count > 0;
            if (lines.Count + blocks.Count == 0)
                return (null, $"Posición: el dibujo carece de puntos con los que situarlo; se usan sus coordenadas. {uncheckedPoints}", present);

            string? lastNote = null;
            foreach (var ii in same)
            {
                var (t, note) = Match(doc, ii, lines, blocks, counts, sameFile: true);
                if (t != null)
                    return (t, $"Posición: encima de '{file}', {(ii.IsLinked ? "vinculado" : "importado")} en el proyecto {note} " +
                               (IsIdentity(t) ? "Coincide con las coordenadas del DWG." : "El CAD está movido respecto a sus coordenadas: TODO se coloca encima de él.") +
                               " Si lo mueve después, lo modelado no se mueve con él.", true);
                lastNote = note;
            }
            // Otros CAD del proyecto (la base de arquitectura, el plano de otra instalación…): solo si casan muchos puntos.
            foreach (var ii in all.Except(same).Take(10))
            {
                var (t, note) = Match(doc, ii, lines, blocks, counts, sameFile: false);
                if (t != null)
                    return (t, $"Posición: el dibujo de '{file}' coincide con el CAD '{NameOf(ii)}' {note} " +
                               "Se coloca todo encima de ese CAD.", present);
            }
            if (same.Count == 0)
                return (null, $"Posición: '{file}' no está vinculado ni importado en el proyecto" +
                              (all.Count > 0 ? $" y su dibujo no coincide con ninguno de los {all.Count} CAD que hay" : "") +
                              $"; se usan las coordenadas del propio DWG. {uncheckedPoints}", false);
            return (null, $"Posición: '{file}' está en el proyecto, pero {lastNote} Se usan las coordenadas del DWG. " +
                          $"{counts}. Compruebe que es el mismo archivo (no otra versión del plano).", true);
        }
        catch (Exception ex) { return (null, $"Posición: no se pudo leer el CAD vinculado ({ex.Message}); se usan las coordenadas del DWG. {uncheckedPoints}", present); }
    }

    /// <summary>
    /// ISO-REV con rejilla de coordenadas: de las coordenadas del isométrico (pies) al proyecto. Por orden:
    /// <list type="number">
    /// <item>Coordenadas del proyecto: los puntos caen sobre un CAD tal como está colocado en Revit (el plano 2D de la
    /// instalación vinculado en su sitio). Transformación identidad.</item>
    /// <item>Coordenadas del archivo CAD (las de su DWG), llevadas al proyecto con la posición de ese CAD (y su escala si se
    /// vinculó con otra unidad).</item>
    /// <item>Con <paramref name="fitByPoints"/> (puntos sueltos como mecanismos, que coinciden con bloques del plano): el
    /// giro (a cualquier ángulo) y el desplazamiento con los que los puntos caen sobre los bloques del CAD.</item>
    /// </list>
    /// Si nada casa, null: se usan las coordenadas como las del proyecto (origen interno de Revit).
    /// </summary>
    public static (Transform? T, string Note) FindByCoordinates(Document doc, IReadOnlyList<(double X, double Y)> planFt, bool fitByPoints = false,
        string? excludeFile = null)
    {
        if (planFt.Count == 0) return (null, "sin puntos que comprobar");
        // El propio isométrico vinculado no sirve para situarlo: sus rejillas y líneas casan con cualquier punto.
        string? excluded = excludeFile is null ? null : Path.GetFileName(excludeFile);
        var cads = new List<(ImportInstance Ii, string Name, List<(double X, double Y)> Vertices, List<(double X, double Y)> Inserts)>();
        try
        {
            foreach (var ii in new FilteredElementCollector(doc).OfClass(typeof(ImportInstance)).Cast<ImportInstance>())
            {
                if (excluded is not null && string.Equals(doc.GetElement(ii.GetTypeId())?.Name, excluded, StringComparison.OrdinalIgnoreCase)) continue;
                var (vertices, inserts) = CadPoints(doc, ii);
                if (vertices.Count + inserts.Count > 0)
                    cads.Add((ii, $"'{doc.GetElement(ii.GetTypeId())?.Name ?? "CAD"}' ({(ii.IsLinked ? "vinculado" : "importado")})", vertices, inserts));
            }
        }
        catch (Exception ex) { return (null, $"no se pudieron leer los CAD del proyecto ({ex.Message})"); }
        if (cads.Count == 0) return (null, "no hay ningún CAD vinculado ni importado en el proyecto con el que comprobarlo" +
                                         (excluded is null ? "" : $" (aparte del propio isométrico «{excluded}», que no sirve)"));
        int need = Math.Max(3, (int)Math.Ceiling(0.4 * planFt.Count));

        // 1 · Coordenadas del proyecto: caen sobre el CAD tal como está colocado.
        string best = "";
        int bestHits = 0;
        Transform? found = null;
        foreach (var c in cads)
        {
            var reg = new CadRegistration(c.Vertices.Concat(c.Inserts), Ft(150));
            int hits = planFt.Count(p => reg.Hit(p.X, p.Y));
            if (hits > bestHits) { bestHits = hits; found = Transform.Identity; best = c.Name; }
        }
        if (found is not null && bestHits >= need)
            return (found, $"son coordenadas del proyecto: {bestHits} de {planFt.Count} puntos caen sobre {best} tal como está colocado en Revit");

        // 2 · Coordenadas del archivo CAD, con la posición del CAD en el proyecto.
        int projectHits = bestHits;
        found = null; bestHits = 0;
        foreach (var c in cads)
        {
            var reg = new CadRegistration(c.Vertices.Concat(c.Inserts), Ft(150));
            var t0 = c.Ii.GetTotalTransform();
            // Vinculado con otra unidad que la del plano: su geometría está a otra escala.
            foreach (double f in new[] { 1.0, 1000, 0.001, 100, 0.01, 10, 0.1 })
            {
                var t = Math.Abs(f - 1) < 1e-9 ? t0 : t0.ScaleBasis(f);
                int hits = planFt.Count(p => { var q = t.OfPoint(new XYZ(p.X, p.Y, 0)); return reg.Hit(q.X, q.Y); });
                if (hits <= bestHits) continue;
                bestHits = hits;
                found = t;
                best = c.Name + (Math.Abs(f - 1) < 1e-9 ? "" : $", vinculado con otra unidad: escala {f:0.###} corregida");
            }
        }
        if (found is not null && bestHits >= need)
            return (found, $"son las coordenadas del archivo {best}: {bestHits} de {planFt.Count} puntos caen sobre sus líneas");
        string direct = $"ningún CAD coincide con esas coordenadas (como coordenadas del proyecto, {projectHits} de {planFt.Count} puntos; " +
                        $"como coordenadas del archivo, {bestHits})";
        if (!fitByPoints) return (null, direct);

        // 3 · Encaje por puntos (PointFit): giro a cualquier ángulo y desplazamiento, ajustado por mínimos cuadrados sobre
        //     los bloques del CAD (o sus vértices, entonces solo de 90° en 90°: probar todos los ángulos sería muy lento).
        (Transform T, RigidFit Fit, string Name)? fitted = null;
        try
        {
            foreach (var c in cads)
            {
                bool blocks = c.Inserts.Count >= Math.Min(6, planFt.Count);
                var targets = blocks ? c.Inserts : c.Vertices.Concat(c.Inserts).Distinct().Take(5000).ToList();
                if (targets.Count < 3) continue;
                var fit = PointFit.Rigid(planFt, targets, Ft(100), blocks && targets.Count <= 1500 ? 1 : 90);
                if (fit is null || fit.Hits < Math.Max(6, (int)Math.Ceiling(0.4 * fit.Tried)) || fitted is { } f0 && f0.Fit.Hits >= fit.Hits) continue;
                double r = fit.AngleDeg * Math.PI / 180;
                var t = Transform.Identity;
                t.BasisX = new XYZ(Math.Cos(r), Math.Sin(r), 0);
                t.BasisY = new XYZ(-Math.Sin(r), Math.Cos(r), 0);
                t.BasisZ = XYZ.BasisZ;
                t.Origin = new XYZ(fit.Dx, fit.Dy, 0);
                fitted = (t, fit, c.Name);
            }
        }
        catch { /* el encaje es solo una ayuda */ }
        if (fitted is not { } fx) return (null, direct);
        double deg = (fx.Fit.AngleDeg % 360 + 360) % 360;
        return (fx.T, $"{direct}; encajado por puntos sobre {fx.Name}: las coordenadas del isométrico están " +
                      (Math.Min(deg, 360 - deg) < 0.05 ? "desplazadas" : $"giradas {deg:0.#}° y desplazadas") + " respecto a él; " +
                      $"{fx.Fit.Hits} de {fx.Fit.Tried} puntos caen a menos de 10 cm de sus bloques (error mediano {fx.Fit.MedianError * 304.8:0} mm). Compruébelo");
    }

    /// <summary>
    /// Líneas rectas de todos los CAD del proyecto (pies, en planta), de al menos <paramref name="minFt"/>: sirven de muro
    /// donde no hay muros de Revit (la arquitectura es un CAD vinculado). Incluye las de dentro de los bloques.
    /// </summary>
    internal static List<(XYZ A, XYZ B)> CadLines(Document doc, double minFt)
    {
        var lines = new List<(XYZ A, XYZ B)>();
        void Add(XYZ a, XYZ b)
        {
            var p = new XYZ(a.X, a.Y, 0); var q = new XYZ(b.X, b.Y, 0);
            if (p.DistanceTo(q) >= minFt) lines.Add((p, q));
        }
        void Walk(GeometryElement? g, Transform parent)
        {
            if (g is null) return;
            foreach (var o in g)
            {
                if (o is Line l && l.IsBound) Add(parent.OfPoint(l.GetEndPoint(0)), parent.OfPoint(l.GetEndPoint(1)));
                else if (o is PolyLine pl)
                {
                    var pts = pl.GetCoordinates();
                    for (int i = 0; i + 1 < pts.Count; i++) Add(parent.OfPoint(pts[i]), parent.OfPoint(pts[i + 1]));
                }
                else if (o is GeometryInstance gi) Walk(gi.GetSymbolGeometry(), parent.Multiply(gi.Transform));
            }
        }
        try
        {
            foreach (var ii in new FilteredElementCollector(doc).OfClass(typeof(ImportInstance)).Cast<ImportInstance>())
            {
                int before = lines.Count;
                Walk(ii.get_Geometry(new Options()), Transform.Identity);
                if (lines.Count == before && ii.OwnerViewId != ElementId.InvalidElementId && doc.GetElement(ii.OwnerViewId) is View view)
                    Walk(ii.get_Geometry(new Options { View = view }), Transform.Identity);
            }
        }
        catch { /* sin geometría de CAD: no hay líneas de muro */ }
        return lines;
    }

    /// <summary>Vértices e inserciones del CAD en el proyecto (pies), también para vínculos de una sola vista.</summary>
    internal static (List<(double X, double Y)> Vertices, List<(double X, double Y)> Inserts) CadPoints(Document doc, ImportInstance ii)
    {
        var vertices = new List<(double X, double Y)>();
        var inserts = new List<(double X, double Y)>();
        void Walk(GeometryElement? g, Transform parent, bool insideImport)
        {
            if (g is null) return;
            void Put(XYZ local)
            {
                var p = parent.OfPoint(local);
                vertices.Add((p.X, p.Y));
            }
            foreach (var o in g)
            {
                if (o is PolyLine pl) foreach (var p in pl.GetCoordinates()) Put(p);
                else if (o is Arc arc && !arc.IsBound) Put(arc.Center);
                else if (o is Curve c && c.IsBound) { Put(c.GetEndPoint(0)); Put(c.GetEndPoint(1)); }
                else if (o is GeometryInstance gi)
                {
                    var toProject = parent.Multiply(gi.Transform);
                    if (insideImport) inserts.Add((toProject.Origin.X, toProject.Origin.Y));
                    Walk(gi.GetSymbolGeometry(), toProject, true);
                }
            }
        }
        Walk(ii.get_Geometry(new Options()), Transform.Identity, false);
        if (vertices.Count + inserts.Count == 0 && ii.OwnerViewId != ElementId.InvalidElementId && doc.GetElement(ii.OwnerViewId) is View view)
            Walk(ii.get_Geometry(new Options { View = view }), Transform.Identity, false);
        return (vertices, inserts);
    }

    /// <summary>
    /// Posición de ese CAD que pone el dibujo encima de él, o null y por qué no. Primero su propia transformación (con
    /// la escala corregida si se vinculó con otra unidad); si no casa, se busca el desplazamiento por los puntos.
    /// </summary>
    private static (Transform? T, string Note) Match(Document doc, ImportInstance ii,
        List<(double X, double Y)> lines, List<(double X, double Y)> blocks, string counts, bool sameFile)
    {
        var (vertices, inserts) = CadPoints(doc, ii);
        if (vertices.Count + inserts.Count == 0)
            return (null, "Revit no da su geometría (¿descargado u oculto?). 0 coincidencias comprobadas.");
        var lineReg = new CadRegistration(vertices, Ft(10));
        var insertReg = new CadRegistration(inserts, Ft(10));
        string CheckedAt(Transform t)
        {
            int Hits(List<(double X, double Y)> points, CadRegistration registration) => points.Count(p =>
            {
                var q = Apply(t, p, false);
                return registration.Hit(q.X, q.Y);
            });
            return $"{counts}; caen sobre el CAD {Hits(lines, lineReg)}/{lines.Count} de líneas y círculos " +
                   $"y {Hits(blocks, insertReg)}/{blocks.Count} de bloques.";
        }

        var pts = lines.Concat(blocks).ToList();
        var reg = lines.Count == 0 && inserts.Count > 0 ? insertReg : blocks.Count == 0 ? lineReg
            : new CadRegistration(vertices.Concat(inserts), Ft(10));
        var results = MatchPoints(ii, pts, reg, sameFile);
        // El destino puede exponer solo vértices o tener un conjunto diferente de bloques (p. ej. otra instalación).
        if (results.T is null && lines.Count > 0 && blocks.Count > 0)
        {
            if (lines.Count >= 3 && vertices.Count > 0) results = MatchPoints(ii, lines, lineReg, sameFile);
            if (results.T is null && blocks.Count >= 3 && inserts.Count > 0) results = MatchPoints(ii, blocks, insertReg, sameFile);
        }
        return results.T is { } found ? (found, $"{results.Note} {CheckedAt(found)}") : results;
    }

    private static (Transform? T, string Note) MatchPoints(ImportInstance ii, List<(double X, double Y)> pts,
        CadRegistration reg, bool sameFile)
    {
        var t0 = ii.GetTotalTransform();
        double angle = Math.Atan2(t0.BasisX.Y, t0.BasisX.X) * 180 / Math.PI;
        // Si se vinculó con otra unidad, el tamaño difiere en un factor de unidades: se corrige la escala.
        var cadExt = CadRegistration.Extent(reg.Points);
        var ourExt = CadRegistration.Extent(pts.Select(p => Apply(t0, p, true)));
        double factor = cadExt is { Size: > 0 } ce && ourExt is { } oe ? CadRegistration.UnitFactor(oe.Size / ce.Size) : 1;
        var scales = Math.Abs(factor - 1) > 1e-9 ? new[] { factor, 1.0 } : new[] { 1.0 };
        bool few = pts.Count < 10;
        int Need(int tried) => sameFile ? Math.Max(Math.Min(6, tried), (int)Math.Ceiling(0.3 * tried)) : Math.Max(20, (int)Math.Ceiling(0.4 * tried));
        string best = "no encaja con el dibujo.";
        int bestHits = -1;
        foreach (double f in scales)
        {
            var t = Math.Abs(f - 1) > 1e-9 ? t0.ScaleBasis(1 / f) : t0;
            string scaleNote = Math.Abs(f - 1) > 1e-9 ? $" Se vinculó con otra unidad que la usada al leerlo (escala {1 / f:0.####}): se ha corregido." : "";
            string Pos() => $"(desplazado {M(t.Origin.X):0.###} m, {M(t.Origin.Y):0.###} m, girado {angle:0.##}°).";
            // 1) Su propia transformación.
            var mapped = pts.Select(p => Apply(t, p, false)).ToList();
            var (hits, tried) = reg.Check(mapped, 0, 0);
            if (hits >= Need(tried) && hits * 10 >= tried * 5)
                return (t, $"{Pos()} Comprobado: {hits} de {tried} puntos del dibujo caen sobre él.{scaleNote}");
            if (hits > bestHits) { bestHits = hits; best = $"solo {hits} de {tried} puntos del dibujo caen sobre él con su posición {Pos()}"; }
            // 2) Buscar el desplazamiento por los puntos (mismo giro y escala que el CAD).
            var linear = pts.Select(p => Apply(t, p, true)).ToList();
            if (reg.FindOffset(linear) is { } off && off.Hits >= Need(off.Tried))
            {
                var found = Transform.CreateTranslation(new XYZ(off.Dx, off.Dy, t.Origin.Z));
                found.BasisX = t.BasisX; found.BasisY = t.BasisY; found.BasisZ = t.BasisZ;
                return (found, $"(desplazado {M(off.Dx):0.###} m, {M(off.Dy):0.###} m, girado {angle:0.##}°; posición hallada encajando el dibujo: " +
                               $"{off.Hits} de {off.Tried} puntos caen sobre él).{scaleNote}");
            }
            if (few && sameFile)
            {
                // Con pocos puntos también se puede comprobar el contorno del mismo archivo.
                var e = CadRegistration.Extent(mapped);
                if (e is { } a && cadExt is { } c && c.Size > 0 && a.Size / c.Size is > 0.7 and < 1.3 &&
                    Math.Sqrt(Math.Pow(a.CenterX - c.CenterX, 2) + Math.Pow(a.CenterY - c.CenterY, 2)) < Math.Max(Ft(2000), 0.15 * c.Size))
                    return (t, Pos() + " Comprobado por su contorno (hay pocos puntos)." + scaleNote);
            }
        }
        return (null, best);
    }

    private static (double X, double Y) Apply(Transform t, (double X, double Y) p, bool linearOnly)
    {
        double x = t.BasisX.X * p.X + t.BasisY.X * p.Y, y = t.BasisX.Y * p.X + t.BasisY.Y * p.Y;
        return linearOnly ? (x, y) : (x + t.Origin.X, y + t.Origin.Y);
    }

    private static bool IsIdentity(Transform t) =>
        new XYZ(t.Origin.X, t.Origin.Y, 0).GetLength() < Ft(1) && Math.Abs(t.BasisX.X - 1) < 1e-6 && Math.Abs(t.BasisX.Y) < 1e-6 && Math.Abs(t.BasisY.Y - 1) < 1e-6;

    /// <summary>
    /// Vincula el plano en el proyecto, en la vista de planta del nivel y con la unidad con la que se ha leído (ya
    /// corregida si la cabecera era absurda). Por defecto en su sitio («Automático: origen a origen interno»); con
    /// <paramref name="centered"/> «centro a centro» (dibujos a más de 10 km del origen, que Revit no admite en su sitio);
    /// con <paramref name="place"/>, se mueve y gira a esa posición (la del CAD con el que coincide).
    /// Necesita que NO haya una transacción abierta (abre la suya). Devuelve la explicación y si se vinculó.
    /// </summary>
    public static (string Note, bool Linked) LinkInPlace(Document doc, string cadPath, DrawingUnit unit, ElementId levelId,
        bool centered = false, Transform? place = null)
    {
        string file = Path.GetFileName(cadPath);
        try
        {
            var view = new FilteredElementCollector(doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>()
                .Where(v => !v.IsTemplate && v.GenLevel?.Id == levelId)
                .OrderBy(v => v.ViewType == ViewType.FloorPlan ? 0 : v.ViewType == ViewType.CeilingPlan ? 1 : 2).FirstOrDefault();
            var options = new DWGImportOptions
            {
                Placement = centered ? ImportPlacement.Centered : ImportPlacement.Origin,
                Unit = unit switch
                {
                    DrawingUnit.Metros => ImportUnit.Meter,
                    DrawingUnit.Centimetros => ImportUnit.Centimeter,
                    DrawingUnit.Pulgadas => ImportUnit.Inch,
                    DrawingUnit.Pies => ImportUnit.Foot,
                    _ => ImportUnit.Millimeter
                },
                ThisViewOnly = view != null,
                ColorMode = ImportColorMode.Preserved
            };
            using var t = new Transaction(doc, "CAD-REV: vincular el plano en su sitio");
            t.Start();
            bool ok = doc.Link(cadPath, options, view ?? doc.ActiveView, out ElementId id);
            if (!ok || id == ElementId.InvalidElementId)
            {
                t.RollBack();
                return ($"Posición: '{file}' no estaba vinculado y Revit no pudo vincularlo. " +
                        "Vincúlelo a mano (Insertar > Vincular CAD) para verlo debajo de lo modelado.", false);
            }
            string moved = "";
            if (place != null && !IsIdentity(place) && doc.GetElement(id) is ImportInstance ii)
            {
                bool pinned = ii.Pinned;
                if (pinned) ii.Pinned = false;
                double angle = Math.Atan2(place.BasisX.Y, place.BasisX.X);
                if (Math.Abs(angle) > 1e-9) ElementTransformUtils.RotateElement(doc, id, Line.CreateBound(XYZ.Zero, XYZ.BasisZ), angle);
                var shift = new XYZ(place.Origin.X, place.Origin.Y, 0) - new XYZ(ii.GetTotalTransform().Origin.X, ii.GetTotalTransform().Origin.Y, 0);
                if (shift.GetLength() > 1e-9) ElementTransformUtils.MoveElement(doc, id, shift);
                if (pinned) ii.Pinned = true;
                moved = ", movido encima del CAD con el que coincide";
            }
            t.Commit();
            return ($"Vinculado '{file}' ({(centered ? "centro a centro: el dibujo está a más de 10 km del origen" : "origen a origen interno")}, " +
                    $"en {DrawingUnits.Label(unit)}{moved}" + (view != null ? $", solo en la vista '{view.Name}'" : "") + ").", true);
        }
        catch (Exception ex)
        {
            return ($"Posición: '{file}' no estaba vinculado y no se pudo vincular ({ex.Message}).", false);
        }
    }
}
