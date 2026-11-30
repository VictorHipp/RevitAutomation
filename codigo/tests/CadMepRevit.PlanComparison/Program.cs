using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using CadMepRevit.Core;
using CadMepRevit.Revit;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args is ["snapshot", var folder, var output, var sample])
{
    var files = Files(folder).ToList();
    if (files.Count == 0) throw new InvalidOperationException("No hay DWG ni DXF para comparar.");
    var plans = new SortedDictionary<string, PlanSignature>(StringComparer.Ordinal);
    var catalog = new RevitCatalog();
    var level = catalog.Levels.Single(l => l.Name == "Planta baja");
    var samples = Directory.GetFiles(Path.GetDirectoryName(sample)!, "*_uniones_accesorios.dxf").Prepend(sample).ToArray();
    foreach (string path in files.Concat(samples))
    {
        string name = samples.Contains(path) ? "[sintético] " + Path.GetFileName(path) : Path.GetRelativePath(folder, path);
        var drawing = ReadDrawing(path);
        foreach (var scope in Enum.GetValues<ModelScope>().OrderBy(s => s == ModelScope.Luminarias))
        {
            double k = DrawingUnits.ToMillimeters(drawing.HeaderUnit ?? DrawingUnit.Milimetros);
            var layerClasses = drawing.AllLayers.Concat(drawing.SegmentLayers).Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToDictionary(l => l, l => new LayerClass(MepKinds.Suggest(l), PipeNetworks.LayerKind(l), MepKinds.IsUnknownLayer(l)));
            if (scope == ModelScope.Luminarias)
            {
                var fixtures = LooseFixtures.Find(drawing, k);
                fixtures = FixturesForLevel(drawing, fixtures, k, level.Name);
                if (fixtures.Count > 0) LooseFixtures.AddAsBlocks(drawing, fixtures, k);
            }
            plans.Add($"{name} | {scope}", Sign(drawing, AutoPlanner.Create(drawing, catalog, level, scope), layerClasses));
        }
        string dwf = Path.ChangeExtension(path, ".dwf");
        if (File.Exists(dwf))
        {
            drawing = ReadDrawing(path);
            double k = DrawingUnits.ToMillimeters(drawing.HeaderUnit ?? DrawingUnit.Milimetros);
            DwfReader.Merge(drawing, DwfReader.Read(dwf), k);
            var layerClasses = drawing.AllLayers.Concat(drawing.SegmentLayers).Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToDictionary(l => l, l => new LayerClass(MepKinds.Suggest(l), PipeNetworks.LayerKind(l), MepKinds.IsUnknownLayer(l)));
            foreach (var scope in new[] { ModelScope.Tuberias, ModelScope.Conductos, ModelScope.Bandejas })
                plans.Add($"{name} [DWF] | {scope}", Sign(drawing, AutoPlanner.Create(drawing, catalog, level, scope), layerClasses));
        }
    }
    File.WriteAllText(output, JsonSerializer.Serialize(plans, new JsonSerializerOptions { WriteIndented = true }));
    Console.WriteLine($"{files.Count} planos reales leídos, {plans.Count} combinaciones de plano y botón con muestra y DWF.");
    return 0;
}
#if CURRENT_FITTINGS
if (args is ["inspect", var inspectPath, var button, var fragment])
{
    var catalog = new RevitCatalog();
    var level = catalog.Levels.Single(l => l.Name == "Planta baja");
    var plan = AutoPlanner.Create(ReadDrawing(inspectPath), catalog, level, Enum.Parse<ModelScope>(button)).Plan!;
    foreach (var (block, pos, foot) in plan.Blocks.Where(b => b.Block.BlockName.Contains(fragment, StringComparison.OrdinalIgnoreCase)))
    {
        Console.WriteLine($"{block.BlockName}, inserción {pos}, huella {foot}, vínculo {plan.BlockLinks.GetValueOrDefault(block)}");
        var centre = foot == null ? pos : new P3(foot.CenterX, foot.CenterY, pos.Z);
        foreach (var (segment, distance) in plan.Network.Segments.Select(s => (s, NetworkBuilder.ProjectToSegment(centre, s.Start, s.End).Dist))
                     .OrderBy(x => x.Dist).Take(3))
            Console.WriteLine($"  tramo {segment.Index} '{segment.Layer}': {segment.Start} → {segment.End}, distancia {distance:0.###} mm, " +
                $"ancho CAD {segment.WidthMm}, medida de rótulo {plan.SegmentSizes.GetValueOrDefault(segment.Index)}, capa {plan.Layers[segment.Layer].SizeMm}");
    }
    return 0;
}
#if ELBOW_ANALYSIS
if (args is ["codos", var elbowPath, .. var rest])
{
    // Uniones que un botón intentará crear (planificador real, catálogo simulado): codos con su giro y riesgo,
    // reducciones con la medida a cada lado y el desplazamiento de los ejes, huecos sin cerrar y encuentros no admitidos.
    // Lo usa Analizar-Codos.ps1 (-Boton Tuberias | Conductos | Bandejas). Solo escribe en la consola.
    int show = rest.Length > 0 && int.TryParse(rest[0], out int count) ? count : 40;
    var scope = rest.Length > 1 ? Enum.Parse<ModelScope>(rest[1], ignoreCase: true) : ModelScope.Tuberias;
    var catalog = new RevitCatalog();
    var level = catalog.Levels.Single(l => l.Name == "Planta baja");
    if (scope is ModelScope.Luminarias or ModelScope.EquiposPci)
    {
        // Botones de bloques: cómo se lee cada bloque (nombre real, punto, giro, simetría, huella), qué bloques con
        // luminarias dentro son plantas o zonas, qué se coloca y qué no, y dónde.
        var drawing = ReadDrawing(elbowPath);
        double k = DrawingUnits.ToMillimeters(drawing.HeaderUnit ?? DrawingUnit.Milimetros);
        Console.WriteLine($"=== {Path.GetFileName(elbowPath)} · botón {scope} ===");
        var model = drawing.Blocks.Where(b => b.EntityIndex >= 0).ToList();
        Console.WriteLine($"  Bloques del plano: {model.Count} inserciones; {model.Count(b => b.Mirrored)} en simetría; " +
            $"{model.Count(b => b.SourceBlockName != null)} dinámicos («*U…» con su bloque original).");
        if (scope == ModelScope.Luminarias)
        {
            var fixtures = LooseFixtures.Find(drawing, k);
            var groups = LooseFixtures.ClassifyGroups(drawing, fixtures, k);
            foreach (var g in groups)
                Console.WriteLine($"  Bloque con luminarias dentro '{g.Name}': {(g.IsFloor ? "PLANTA" : "zona")} ({g.Reason}), " +
                    $"{g.Inserts} inserciones, {g.Fixtures} luminarias, ocupa {g.SizeMm / 1000:0.#} m.");
            if (LooseFixtures.NeedsFloorChoice(groups))
            {
                string? chosen = LooseFixtures.FloorForLevel(groups, level.Name);
                Console.WriteLine(chosen is null ? $"  Varias plantas: en Revit se pregunta cuál va en el nivel '{level.Name}' (aquí, la primera)."
                                                 : $"  Varias plantas: en el nivel '{level.Name}' va '{chosen}'.");
                fixtures = LooseFixtures.Keep(fixtures, groups, chosen ?? groups.First(g => g.IsFloor).Name);
            }
            if (fixtures.Count > 0)
            {
                LooseFixtures.AddAsBlocks(drawing, fixtures, k);
                Console.WriteLine("  " + LooseFixtures.Summary(fixtures));
            }
        }
        var blockResult = AutoPlanner.Create(drawing, catalog, level, scope);
        if (blockResult.Plan is not { } bplan) { Console.WriteLine("  Nada que colocar: " + blockResult.Error); return 0; }
        foreach (var bp in bplan.BlockPlans.OrderBy(p => p.BlockName))
            Console.WriteLine($"  Coloca '{BlockNames.Clean(bp.BlockName)}' (capa '{bp.Layer}', {BlockNames.Label(BlockNames.Role(bp.BlockName, bp.Layer))}): " +
                $"{bp.Action}, {bplan.Blocks.Count(b => BuildPlan.Same(bp, b.Block))} inserciones, " +
                (bp.UseCeilingHeight ? $"a la cota del techo (si no hay, {bp.ElevationMm:0} mm)" : $"a {bp.ElevationMm:0} mm") +
                (bp.Action == BlockAction.Marcador ? $", marcador {bp.MarkerCategory} de {bp.HeightMm:0} mm de alto" : "") + ".");
        foreach (var ((layer, block), why) in blockResult.SkippedBlocks.OrderBy(s => s.Key.Block).Take(show))
            Console.WriteLine($"  No coloca '{BlockNames.Clean(block)}' (capa '{layer}'): {why}.");
        foreach (var (block, pos, foot) in bplan.Blocks.OrderBy(b => b.PositionMm.X).ThenBy(b => b.PositionMm.Y).Take(show))
        {
            var bp = bplan.BlockPlans.First(p => BuildPlan.Same(p, block));
            // Igual que MepBuilder: si el punto de inserción está fuera de su geometría, el centro de la huella.
            bool insideOwn = foot is null || !bp.IsChamber && foot.Contains(pos.X, pos.Y, 0.1 * Math.Max(foot.SizeX, foot.SizeY));
            double x = insideOwn ? pos.X : foot!.CenterX, y = insideOwn ? pos.Y : foot!.CenterY;
            double rot = (insideOwn ? block.RotationRadians : foot!.AngleRad) * 180 / Math.PI;
            Console.WriteLine($"    '{BlockNames.Clean(block.BlockName)}'{(block.SourceBlockName != null ? $" («{block.SourceBlockName}»)" : "")}" +
                $"{(block.EntityIndex < 0 ? " [de dentro de un bloque o dibujada con líneas]" : "")}: en ({x:0}, {y:0}) " +
                $"{(insideOwn ? "punto de inserción" : "centro de la huella: la inserción está fuera")}, giro {rot:0.#}°" +
                (block.Mirrored ? ", EN SIMETRÍA" : "") + (foot is null ? ", sin huella" : $", huella {foot.SizeX:0}x{foot.SizeY:0} mm") + ".");
        }
        foreach (var note in blockResult.DefaultDecisions.Concat(blockResult.AssumedValues).Where(n => n.StartsWith("Bloque")).Take(10))
            Console.WriteLine("  Nota: " + note);
        return 0;
    }
    var result = AutoPlanner.Create(ReadDrawing(elbowPath), catalog, level, scope);
    Console.WriteLine($"=== {Path.GetFileName(elbowPath)} · botón {scope} ===");
    if (result.Plan is not { } plan) { Console.WriteLine("  Nada que modelar: " + result.Error); return 0; }
    var net = plan.Network;
    bool IsTarget(string layer) => plan.Layers.TryGetValue(layer, out var lp) && scope switch
    {
        ModelScope.Tuberias => lp.Kind == MepKind.Tuberia,
        ModelScope.Conductos => lp.Kind == MepKind.Conducto,
        ModelScope.Bandejas => lp.Kind is MepKind.Bandeja or MepKind.TuboElectrico,
        _ => false
    };
    (double W, double? H) Size(int segment)
    {
        if (plan.RisersBySegment.TryGetValue(segment, out var riser)) return (riser.NominalMm ?? riser.OuterMm, null);
        if (plan.SegmentSizes.TryGetValue(segment, out var size)) return (size.ValueMm, size.HeightMm);
        var lp = plan.Layers[net.Segments[segment].Layer];
        return (net.Segments[segment].WidthMm ?? lp.SizeMm, lp.HeightMm > 0 ? lp.HeightMm : null);
    }
    string Label(int segment) => Size(segment) is var (w, h) && h is double hh ? $"{w:0}x{hh:0}" : $"Ø{Size(segment).W:0}";
    double Diameter(int segment) => Size(segment).W;
    // Una bajante o montante es un punto en planta: su largo es su altura (cotas supuestas de PipeRisers).
    double Length(int segment) => plan.RisersBySegment.TryGetValue(segment, out var riser)
        ? Math.Abs(riser.End.Z - riser.Base.Z) : net.Segments[segment].Length;
    P3 EndPoint((int Segment, bool AtStart) e) => e.AtStart ? net.Segments[e.Segment].Start : net.Segments[e.Segment].End;
    var joints = net.Junctions.Where(j => IsTarget(j.Layer)).ToList();
    var elbows = joints.Where(j => j.Kind == JunctionKind.Codo).Select(j =>
    {
        // El giro con una vertical no se ve en planta: con bajante es un codo de 90°.
        bool vertical = j.Ends.Any(e => plan.RisersBySegment.ContainsKey(e.Segment));
        double angle = vertical ? 90 : NetworkBuilder.BendAngleDeg(j, net);
        var legs = j.Ends.Select(e => (Length: Length(e.Segment), Diameter: Diameter(e.Segment))).ToList();
        return (Joint: j, Angle: angle, Legs: legs, Risks: ElbowRisks.Of(angle, legs), Vertical: vertical);
    }).ToList();
    Console.WriteLine($"  Tramos: {net.Segments.Count(s => IsTarget(s.Layer))}; codos: {elbows.Count}; " +
        $"tes: {joints.Count(j => j.Kind == JunctionKind.Te)}; cruces: {joints.Count(j => j.Kind == JunctionKind.Cruz)}; " +
        $"reducciones: {joints.Count(j => j.Kind == JunctionKind.Transicion)}; en línea sin pieza: {joints.Count(j => j.Kind == JunctionKind.EnLinea)}; " +
        $"no admitidos: {joints.Count(j => j.Kind == JunctionKind.NoAdmitida)}.");
    foreach (var seg in net.Segments.Where(s => IsTarget(s.Layer)).OrderBy(s => s.Start.X).ThenBy(s => s.Start.Y).Take(show))
        Console.WriteLine($"    tramo {seg.Index} '{seg.Layer}': {seg.Start} → {seg.End} ({seg.Length:0} mm) {Label(seg.Index)}" +
            (plan.SegmentSizes.TryGetValue(seg.Index, out var sz) ? $" [{sz.Source}]" : seg.WidthMm is double dw ? $" [dibujado {dw:0}]" : " [capa]"));
    Console.WriteLine("  Giro de los codos: " + string.Join(", ", ElbowRisks.AngleBands.Select(b =>
        $"{b.Label}: {elbows.Count(e => e.Angle >= b.From && e.Angle < b.To)}")) + ".");
    foreach (var group in elbows.SelectMany(e => e.Risks).GroupBy(r => r).OrderByDescending(g => g.Count()))
        Console.WriteLine($"  Riesgo «{group.Key}»: {group.Count()} codos.");
    Console.WriteLine($"  Codos sin riesgo aparente: {elbows.Count(e => e.Risks.Count == 0)} de {elbows.Count}.");
    foreach (var e in elbows.Where(e => e.Risks.Count > 0).OrderBy(e => e.Joint.Point.X).ThenBy(e => e.Joint.Point.Y).Take(show))
        Console.WriteLine($"    {e.Joint.Point} capa '{e.Joint.Layer}': giro {e.Angle:0.#}°{(e.Vertical ? " (con bajante)" : "")}, tramos " +
            string.Join(" + ", e.Legs.Select(l => $"{l.Length:0} mm (Ø{l.Diameter:0.#})")) + " → " + string.Join("; ", e.Risks));
    foreach (var j in joints.Where(j => j.Kind is JunctionKind.Transicion or JunctionKind.EnLinea).Take(show))
    {
        var ends = j.Ordered.Count == 2 ? j.Ordered : j.Ends;
        double gap = ends.Count == 2 ? EndPoint(ends[0]).DistanceTo(EndPoint(ends[1])) : 0;
        Console.WriteLine($"    {(j.Kind == JunctionKind.Transicion ? "Reducción" : "En línea")} {j.Point} capa '{j.Layer}': " +
            string.Join(" → ", ends.Select(e => Label(e.Segment))) + $", extremos a {gap:0.#} mm" +
            (j.Note.Length > 0 ? $" ({j.Note})" : "") + ".");
    }
    var open = net.Gaps.Where(g => !g.Closed && IsTarget(g.Layer)).ToList();
    Console.WriteLine($"  Huecos sin cerrar: {open.Count} ({string.Join(", ", open.GroupBy(g => g.Kind).Select(g => $"{g.Key} {g.Count()}"))}).");
    foreach (var g in open.Take(show))
        Console.WriteLine($"    {g.Kind} {g.Point} capa '{g.Layer}': {g.ExtensionMm:0} mm, {g.Rejection ?? "supera el límite"}.");
    foreach (var j in joints.Where(j => j.Kind == JunctionKind.NoAdmitida).Take(show))
        Console.WriteLine($"    No admitido {j.Point} capa '{j.Layer}': {j.Note} Tramos: " + string.Join(" + ", j.Ends.Select(e =>
            plan.RisersBySegment.ContainsKey(e.Segment) ? $"bajante Ø{Diameter(e.Segment):0.#}"
                : $"{net.Segments[e.Segment].Length:0} mm {Label(e.Segment)} hacia {(e.AtStart ? net.Segments[e.Segment].End : net.Segments[e.Segment].Start)}")));
    foreach (var note in result.Notices.Concat(plan.Warnings).Where(n => n.Contains("onduct") || n.Contains("transici") || n.Contains("reducc")).Take(10))
        Console.WriteLine("  Nota: " + note);
    // Bloques que coloca este botón (válvulas, equipos, rejillas…) y cuántos quedan unidos a su red.
    foreach (var bp in plan.BlockPlans.OrderBy(p => p.BlockName))
    {
        var placed = plan.Blocks.Where(b => BuildPlan.Same(bp, b.Block)).ToList();
        Console.WriteLine($"  Coloca '{BlockNames.Clean(bp.BlockName)}' (capa '{bp.Layer}', {BlockNames.Label(BlockNames.Role(bp.BlockName, bp.Layer))}): " +
            $"{bp.Action}, {placed.Count} inserciones, {placed.Count(b => plan.BlockLinks.ContainsKey(b.Block))} unidas a su red, a {bp.ElevationMm:0} mm si no.");
    }
    foreach (var note in result.DefaultDecisions.Where(n => n.StartsWith("Tuberías frigoríficas", StringComparison.Ordinal)))
        Console.WriteLine("  Nota: " + note);
    return 0;
}
#endif
if (args is ["calibrate", var calFolder, var calSample])
{
    var catalog = new RevitCatalog();
    var level = catalog.Levels.Single(l => l.Name == "Planta baja");
    var drawings = Files(calFolder).Append(calSample).Select(ReadDrawing).ToList();
    foreach (double scale in new[] { 0.5, 1.0, 1.5 })
    foreach (var scope in new[] { ModelScope.Tuberias, ModelScope.Conductos, ModelScope.Bandejas })
    {
        var gaps = drawings.SelectMany(d => AutoPlanner.Create(d, catalog, level, scope, scale).Plan!.Network.Gaps).ToList();
        Console.WriteLine($"CALIBRACIÓN {scope}, escala {scale:0.0}: " + string.Join(", ",
            Enum.GetValues<GapKind>().Select(k => $"{k} {gaps.Count(g => g.Kind == k && g.Closed)} cerrados / " +
                $"{gaps.Count(g => g.Kind == k && !g.Closed && g.Rejection == null)} sobre límite / " +
                $"{gaps.Count(g => g.Kind == k && g.Rejection != null)} incompatibles")) +
            $", avance máximo {gaps.Where(g => g.Closed).Select(g => g.ExtensionMm).DefaultIfEmpty().Max():0.##} mm");
    }
    return 0;
}
if (args is ["compare", var beforeFile, var afterFile])
{
    var before = Read(beforeFile);
    var after = Read(afterFile);
    int failures = 0;
    void Require(bool ok, string check)
    {
        if (ok) return;
        Console.WriteLine("FALLO " + check);
        failures++;
    }
    Require(before.Keys.SequenceEqual(after.Keys), "mismos planos y botones");
    foreach (var (key, a) in before)
    {
        if (!after.TryGetValue(key, out var b)) continue;
        var scope = Enum.Parse<ModelScope>(key.Split(" | ")[^1]);
        Require(a.LayerClasses.Keys.SequenceEqual(b.LayerClasses.Keys) && a.LayerClasses.All(l =>
            b.LayerClasses.TryGetValue(l.Key, out var cls) && cls == l.Value), key + " clasificación de capas");
        Require(a.LayerNames.SequenceEqual(b.LayerNames), key + " capas del plan");
        Require(!b.SizeFailed && !a.SizeFailed, key + " cálculo de medidas completado");
        Require(a.BlockCount == b.BlockCount, key + " inventario de bloques");
        bool Air(BlockSignature x) => ModelScopes.IsDuctBlock(x.Role, x.Name);
        bool Tray(BlockSignature x) => x.Role == BlockRole.Accesorio && BlockNames.IsTrayAccessory(x.Name);
        var oldBlocks = a.Blocks.ToDictionary(x => x.Index);
        var newBlocks = b.Blocks.ToDictionary(x => x.Index);
        foreach (var (index, oldBlock) in oldBlocks)
        {
            if (!newBlocks.TryGetValue(index, out var current))
            {
                Require(false, $"{key} desapareció el INSERT {index}");
                continue;
            }
            if (oldBlock.Role == current.Role && oldBlock.Action == current.Action) continue;
            bool staysOutsideScope = !oldBlock.Selected && !current.Selected;
            bool allowed = (Air(oldBlock) || Air(current)) && (staysOutsideScope ||
                    scope is ModelScope.Tuberias or ModelScope.Conductos or ModelScope.EquiposPci) ||
                Tray(current) && (staysOutsideScope || scope is ModelScope.Tuberias or ModelScope.Bandejas or ModelScope.EquiposPci);
            Require(allowed, $"{key}, cambió el bloque '{current.Name}' ({oldBlock.Role} → {current.Role}, {oldBlock.Selected} → {current.Selected})");
        }
        int linked = b.Blocks.Count(x => x.Selected && x.Linked);
        int selected = b.Blocks.Count(x => x.Selected);
        if (!key.StartsWith("[sintético]", StringComparison.Ordinal))
        {
            // En cualquier plano con válvulas (Tuberías) o rejillas (Conductos), todas deben quedar asociadas a su tramo.
            bool realValves = scope == ModelScope.Tuberias && b.Blocks.Any(x => x.Selected && x.Role == BlockRole.Accesorio &&
                PipeNetworks.Normalize(x.Name).Contains("VALVULA"));
            bool realGrilles = scope == ModelScope.Conductos && b.Blocks.Any(x => x.Selected && x.Role == BlockRole.Terminal &&
                PipeNetworks.Normalize(x.Name).Contains("REJILLA"));
            if (realValves || realGrilles)
            {
                var required = b.Blocks.Where(x => x.Selected && (realValves
                    ? x.Role == BlockRole.Accesorio && PipeNetworks.Normalize(x.Name).Contains("VALVULA")
                    : x.Role == BlockRole.Terminal && PipeNetworks.Normalize(x.Name).Contains("REJILLA"))).ToList();
                Require(required.Count > 0 && required.All(x => x.Linked), $"{key}: {required.Count(x => x.Linked)}/{required.Count} " +
                    (realValves ? "válvulas" : "rejillas") + " asociadas al tramo");
                Console.WriteLine($"{key}: {required.Count(x => x.Linked)}/{required.Count} {(realValves ? "válvulas" : "rejillas")} asociadas al tramo.");
            }
        }
        Require(a.SlopeLabels.SequenceEqual(b.SlopeLabels), key + " etiquetas de pendiente y sus votos");
        var changes = new List<string>();
        foreach (string layer in a.LayerNames)
        {
            var x = a.Layers[layer];
            // Capa que ya no se modela (o nueva): la diferencia ya está en «capas del plan».
            if (!b.Layers.TryGetValue(layer, out var y)) continue;
            Require(x.Configuration == y.Configuration, $"{key}, configuración de '{layer}'");
            Require(y.Joints.Where(j => j.Fitting).All(j => ModelScopes.AllowsFitting(scope, y.Kind, j.Kind)),
                $"{key}, uniones permitidas de '{layer}'");
            // Tubos eléctricos: desde el 27-11-2026 llevan uniones; sus encuentros (la geometría) no deben cambiar.
            if (y.Kind == MepKind.TuboElectrico)
                Require(x.Junctions == y.Junctions, $"{key}, encuentros de '{layer}'");
            else if (y.Kind == MepKind.Bandeja && y.Gaps.All(g => !g.Closed))
                Require(x.Junctions == y.Junctions && x.PlannedFittings == y.PlannedFittings, $"{key}, uniones de '{layer}'");
            int affected = CompareSegments(key, layer, x, y, Require);
            if (affected > 0 || x.Fittings != y.Fittings || x.Encounters != y.Encounters)
                changes.Add($"'{layer}': {x.Segments.Length} → {y.Segments.Length} tramos ({affected} cambios geométricos), " +
                    $"{x.Fittings} → {y.Fittings} uniones");
        }
        var yLayers = b.Layers.Values.ToList();
        var counts = Enum.GetValues<JunctionKind>().Where(k => ModelScopes.AllowsFitting(scope, scope switch
        {
            ModelScope.Tuberias => MepKind.Tuberia, ModelScope.Conductos => MepKind.Conducto,
            ModelScope.Bandejas => MepKind.Bandeja, _ => MepKind.NoImportar
        }, k)).Select(k => $"{k}={yLayers.Sum(l => l.Joints.Count(j => j.Fitting && j.Kind == k))}");
        var closed = yLayers.SelectMany(l => l.Gaps).Count(g => g.Closed);
        var above = yLayers.SelectMany(l => l.Gaps).Count(g => !g.Closed && g.Rejection == null);
        var incompatible = yLayers.SelectMany(l => l.Gaps).Count(g => g.Rejection != null);
        int crosses = yLayers.Where(l => l.Kind == MepKind.Tuberia).Sum(l => l.Joints.Count(j => j.Ends == 4));
        Console.WriteLine($"{key}: {b.Layers.Count} capas, {a.SelectedCount} → {selected} bloques ({linked} asociados), " +
            $"{yLayers.Sum(l => l.Segments.Length)} tramos, {string.Join(", ", counts)}, {crosses} encuentros de 4 tubos, " +
            $"{closed} huecos cerrados / {above} sobre límite / {incompatible} incompatibles" + (changes.Count == 0 ? "." : " · " + string.Join(" | ", changes)));
        if (b.SlopeLabels.Length > 0)
            Console.WriteLine($"  Pendientes: {b.SlopeLabels.Count(l => l.Associated)}/{b.SlopeLabels.Length} etiquetas asociadas.");
        if (scope is ModelScope.Conductos or ModelScope.Tuberias)
            foreach (var group in b.Blocks.Where(x => x.Selected && x.NetworkBlock).GroupBy(x => BlockNames.Clean(x.Name)).OrderBy(g => g.Key))
                Console.WriteLine($"  Accesorio '{group.Key}': {group.Count(x => x.Linked)}/{group.Count()} asociados.");
    }
    var trays = after["[sintético] bandejas_uniones.dxf | Bandejas"].Layers;
    Require(trays.Values.Where(l => l.Kind == MepKind.Bandeja).Sum(l => l.Fittings) == 5, "DXF sintético: 5 uniones de bandeja");
    Require(trays.Values.Single(l => l.Kind == MepKind.TuboElectrico) is { Segments.Length: 5, Encounters: 2, Fittings: 2 },
        "DXF sintético: 5 tramos y 2 encuentros de tubo eléctrico, con sus 2 uniones (codo y te) planificadas");
    Console.WriteLine($"{after.Count} combinaciones. " + (failures == 0 ? "RESULTADO: solo las diferencias previstas." : $"RESULTADO: {failures} discrepancias."));
    return failures == 0 ? 0 : 1;
}

static int CompareSegments(string key, string layer, LayerSignature before, LayerSignature after, Action<bool, string> require)
{
    var tol = PlanDefaults.ToleranceMm;
    var changes = after.Gaps.Where(g => g.Closed).ToList();
    var previousFittings = before.Joints.Where(j => j.Kind == JunctionKind.Transicion).Select(j => j.Point).ToHashSet();
    var reducers = after.Joints.Where(j => j.Fitting && j.Kind == JunctionKind.Transicion && !previousFittings.Contains(j.Point))
        .Select(j => j.Point).ToList();
    var newGeometry = after.Segments.ToLookup(s => (s.Start, s.End, s.CadWidth));
    var matched = new HashSet<SegmentSignature>(ReferenceEqualityComparer.Instance);

    static bool NearEndpoint(SegmentSignature s, P3 p, double allowance) =>
        Math.Min(s.Start.DistanceTo(p), s.End.DistanceTo(p)) <= allowance;
    static bool OnSegment(SegmentSignature s, P3 p, double tolerance) =>
        NetworkBuilder.ProjectToSegment(p, s.Start, s.End).Dist <= tolerance;
    bool FollowsReducer(SegmentSignature s, P3 r)
    {
        if (OnSegment(s, r, tol)) return true;
        var legs = after.Segments.Where(p => NearEndpoint(p, r, tol)).ToList();
        return legs.Count == 2 && ((NearEndpoint(legs[0], s.Start, tol) && NearEndpoint(legs[1], s.End, tol)) ||
            (NearEndpoint(legs[1], s.Start, tol) && NearEndpoint(legs[0], s.End, tol)));
    }
    bool Witness(SegmentSignature s) => changes.Any(g => NearEndpoint(s, g.Point, g.Extension + tol) ||
        g.Kind == "Te" && OnSegment(s, g.Point, tol)) || reducers.Any(r => FollowsReducer(s, r));

    int changed = 0;
    var unrelated = new Dictionary<string, int>();
    void Deviation(string label, SegmentSignature s)
    {
        unrelated[label] = unrelated.GetValueOrDefault(label) + 1;
        Console.WriteLine($"  {key}, '{layer}' {label}, {s.Start} → {s.End}, ancho CAD {s.CadWidth}, tamaño {s.Size}.");
    }
    foreach (var old in before.Segments)
    {
        var same = BestMatch(newGeometry[(old.Start, old.End, old.CadWidth)]) ?? BestMatch(after.Segments.Where(x =>
            x.Start.DistanceTo(old.Start) <= 1e-6 && x.End.DistanceTo(old.End) <= 1e-6 && SameHeight(x.CadWidth, old.CadWidth)));
        if (same == null)
        {
            changed++;
            if (!Witness(old)) Deviation("geometría anterior sin hueco ni transición", old);
            continue;
        }
        matched.Add(same);
        if ((old.System != same.System || old.PipeType != same.PipeType || old.DuctType != same.DuctType) && !Witness(old))
            Deviation("tipo o sistema en tramo conservado", old);
        if ((old.Size != same.Size || old.Height != same.Height || old.SizeSource != same.SizeSource) && !Witness(old))
            Deviation("medida o fuente en tramo conservado", old);
        if ((!SameHeight(old.Ratio, same.Ratio) || !SameHeight(old.StartZ, same.StartZ) || !SameHeight(old.EndZ, same.EndZ)) && !Witness(old))
            Deviation("pendiente o cotas en tramo conservado", old);

        SegmentSignature? BestMatch(IEnumerable<SegmentSignature> candidates) => candidates.Where(x => !matched.Contains(x))
            .OrderByDescending(x => x.Size == old.Size && x.Height == old.Height && x.SizeSource == old.SizeSource).FirstOrDefault();
    }
    foreach (var current in after.Segments)
        if (!matched.Contains(current) && !Witness(current))
            Deviation("geometría nueva sin hueco ni transición", current);
    foreach (var (label, count) in unrelated)
        require(false, $"{key}, '{layer}': {count} {label}");
    return changed;

    static bool SameHeight(double? a, double? b) => a == b || a is double x && b is double y && Math.Abs(x - y) <= 1e-6;
}
#endif
throw new ArgumentException("Uso: snapshot <planos> <firmas.json> <muestra.dxf> | compare <antes.json> <después.json> | calibrate <planos> <muestra.dxf>");

static IEnumerable<string> Files(string folder) => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
    .Where(f => Path.GetExtension(f).ToUpperInvariant() is ".DWG" or ".DXF").Order(StringComparer.OrdinalIgnoreCase);

static CadDrawing ReadDrawing(string path)
{
    var drawing = CadReader.Read(path, new CadReader.Options { ReadLinesInsideBlocks = PlanDefaults.ReadLinesInsideBlocks });
    LayerPlanning.FixImplausibleUnits(drawing);
    return drawing;
}

// Luminarias de bloques con luminarias dentro que van en el nivel, como el botón «Luminarias» sin preguntar (si no se
// sabe qué planta es, la primera). Con reflexión, para que la copia «antes» (sin ClassifyGroups) también compile.
static List<LooseFixture> FixturesForLevel(CadDrawing drawing, List<LooseFixture> fixtures, double k, string levelName)
{
    var t = typeof(LooseFixtures);
    if (t.GetMethod("ClassifyGroups") is { } classify && t.GetMethod("FloorForLevel") is { } floorFor &&
        t.GetMethod("Keep") is { } keep && t.GetMethod("NeedsFloorChoice") is { } needs)
    {
        object groups = classify.Invoke(null, new object[] { drawing, fixtures, k })!;
        if (!(bool)needs.Invoke(null, new[] { groups })!) return fixtures;
        string? chosen = (string?)floorFor.Invoke(null, new[] { groups, levelName }) ??
            ((System.Collections.IEnumerable)groups).Cast<object>()
                .Where(g => (bool)g.GetType().GetProperty("IsFloor")!.GetValue(g)!)
                .Select(g => (string)g.GetType().GetProperty("Name")!.GetValue(g)!).FirstOrDefault();
        return (List<LooseFixture>)keep.Invoke(null, new object?[] { fixtures, groups, chosen })!;
    }
    var names = LooseFixtures.Groups(fixtures);
    if (names.Count <= 1) return fixtures;
    string selected = LooseFixtures.GroupForLevel(names, levelName) ?? names[0];
    return fixtures.Where(f => f.Group.Length == 0 || f.Group == selected).ToList();
}

static string Hash<T>(T data) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(data)));
#if CURRENT_FITTINGS
static SortedDictionary<string, PlanSignature> Read(string path) =>
    JsonSerializer.Deserialize<SortedDictionary<string, PlanSignature>>(File.ReadAllText(path))!;
#endif

static PlanSignature Sign(CadDrawing drawing, AutoPlanResult result, Dictionary<string, LayerClass> layerClasses)
{
    var plan = result.Plan ?? throw new InvalidOperationException(result.Error);
    var layers = new Dictionary<string, LayerSignature>(StringComparer.OrdinalIgnoreCase);
    var segmentsByLayer = plan.Network.Segments.ToLookup(s => s.Layer, StringComparer.OrdinalIgnoreCase);
    var jointsByLayer = plan.Network.Junctions.ToLookup(j => j.Layer, StringComparer.OrdinalIgnoreCase);
    foreach (var (layer, lp) in plan.Layers)
    {
        var segments = segmentsByLayer[layer].ToList();
        var localNumbers = segments.Select((s, i) => (s.Index, Local: i)).ToDictionary(p => p.Index, p => p.Local);
        var junctions = jointsByLayer[layer].Select(j => new
        {
            j.Point, j.Kind, j.Note,
            Ends = j.Ends.Select(e => new { Segment = localNumbers[e.Segment], e.AtStart }),
            Ordered = j.Ordered.Select(e => new { Segment = localNumbers[e.Segment], e.AtStart })
        }).ToList();
        bool Fitting(JunctionKind kind) =>
#if CURRENT_FITTINGS
            plan.AllowsFitting(lp.Kind, kind);
        var gaps = plan.Network.Gaps.Where(g => g.Layer == layer)
            .Select(g => new GapSignature(g.Kind.ToString(), g.Point, g.ExtensionMm, g.Closed, g.Rejection)).ToArray();
#else
            plan.CreateFittings && !plan.WithoutFittings(lp.Kind) && kind != JunctionKind.NoAdmitida;
        GapSignature[] gaps = [];
#endif
        var fittings = junctions.Where(j => Fitting(j.Kind)).ToList();
        var detail = segments.Select(s =>
        {
            bool sized = plan.SegmentSizes.TryGetValue(s.Index, out var size);
            var slope = plan.Slopes?.Pipes.GetValueOrDefault(s.Index);
            return new SegmentSignature(s.Start, s.End, s.WidthMm, sized ? size.ValueMm : null, size.HeightMm, size.Source,
                plan.SegmentSystems.GetValueOrDefault(s.Index)?.Value, plan.SegmentPipeTypes.GetValueOrDefault(s.Index)?.Value,
#if CURRENT_FITTINGS
                plan.SegmentDuctTypes.GetValueOrDefault(s.Index)?.Value,
#else
                null,
#endif
                slope?.Start.Z, slope?.End.Z, slope?.PlannedRatio);
        }).ToArray();
        layers.Add(layer, new LayerSignature(lp.Kind, junctions.Count, fittings.Count, Hash(lp), Hash(junctions), Hash(fittings), detail,
            junctions.Select(j => new JointSignature(j.Point, j.Kind, j.Ends.Count(), Fitting(j.Kind))).ToArray(), gaps));
    }
    var selected = plan.Blocks.Select(b => b.Block).ToHashSet();
    var blocks = drawing.Blocks.Select((b, i) =>
    {
        var bp = selected.Contains(b) ? plan.BlockPlans.FirstOrDefault(p => BuildPlan.Same(p, b)) : null;
        string? action = bp == null ? null : Hash(bp);
#if CURRENT_FITTINGS
        bool expectsLink = NetworkBlocks.For(plan.Scope, b.Role, b.BlockName) != null;
        bool linked = plan.BlockLinks.ContainsKey(b);
        bool follows = expectsLink;
        if (bp != null && follows) action = Hash(new { bp.Action, bp.SymbolId, bp.MarkerCategory, bp.HeightMm, bp.IsChamber, bp.ElevationMm });
#else
        bool expectsLink = false;
        bool linked = false;
        if (bp != null && b.Role is BlockRole.Accesorio or BlockRole.Equipo or BlockRole.Terminal or BlockRole.Conector)
            action = Hash(new { bp.Action, bp.SymbolId, bp.MarkerCategory, bp.HeightMm, bp.IsChamber, bp.ElevationMm });
#endif
        return new BlockSignature(i, b.BlockName, b.Role, action, bp != null, expectsLink, linked);
    }).ToArray();
    var labels = plan.Slopes?.Association.Labels.Select(l => new SlopeSignature(l.Text.Value, l.Segment.HasValue,
        l.Downstream, l.IsolatedVoteDiscarded)).ToArray() ?? [];
    return new PlanSignature(layerClasses, layers, layers.Keys.ToArray(), drawing.Blocks.Count, blocks, plan.Blocks.Count, labels,
        result.Notices.Any(n => n.StartsWith("No se pudieron leer los rótulos de tamaño del plano", StringComparison.Ordinal)));
}

sealed record LayerClass(MepKind Kind, MepKind PipeKind, bool Unknown);
sealed record LayerSignature(MepKind Kind, int Encounters, int Fittings, string Configuration,
    string Junctions, string PlannedFittings, SegmentSignature[] Segments, JointSignature[] Joints, GapSignature[] Gaps);
sealed record SegmentSignature(P3 Start, P3 End, double? CadWidth, double? Size, double? Height, string? SizeSource,
    long? System, long? PipeType, long? DuctType, double? StartZ, double? EndZ, double? Ratio);
sealed record JointSignature(P3 Point, JunctionKind Kind, int Ends, bool Fitting);
sealed record GapSignature(string Kind, P3 Point, double Extension, bool Closed, string? Rejection);
sealed record BlockSignature(int Index, string Name, BlockRole Role, string? Action, bool Selected, bool NetworkBlock, bool Linked);
sealed record SlopeSignature(string Text, bool Associated, P3 Direction, bool Isolated);
sealed record PlanSignature(Dictionary<string, LayerClass> LayerClasses, Dictionary<string, LayerSignature> Layers,
    string[] LayerNames, int BlockCount, BlockSignature[] Blocks, int SelectedCount, SlopeSignature[] SlopeLabels, bool SizeFailed);
