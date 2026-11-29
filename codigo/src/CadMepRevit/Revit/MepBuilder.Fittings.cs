using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using CadMepRevit.Core;

namespace CadMepRevit.Revit;

public static partial class MepBuilder
{
    /// <param name="curveAt">Elemento de Revit en un extremo de un tramo del plano (el primer o el último trozo si el tramo
    /// se ha partido para seguir el techo).</param>
    private static void BuildFittings(Document doc, BuildPlan plan, Func<int, bool, MEPCurve?> curveAt,
        Func<int, bool, XYZ> endPoint, BuildReport report)
    {
        if (!plan.CreateFittings) return;
        var sampled = new HashSet<JunctionKind>();
        foreach (var joint in plan.Network.Junctions)
        {
            var kind = plan.Layers[joint.Layer].Kind;
            if (!ModelScopes.AllowsAnyFitting(plan.Scope, kind)) continue;
            if (kind == MepKind.Tuberia && joint.Ends.Count == 4 && !plan.AllowsFitting(kind, JunctionKind.Cruz))
            {
                report.PipeCrossesSkipped++;
                report.Diagnostics.Add($"Encuentro de 4 tuberías en {joint.Point}: sin unir; resuélvalo a mano (en tubería no hay cruces). Capa '{joint.Layer}'.");
                continue;
            }
            if (joint.Kind == JunctionKind.NoAdmitida)
            {
                var note = $"Unión no creada en capa '{joint.Layer}' en {joint.Point}: {joint.Note}";
                report.Diagnostics.Add(note);
                report.Problems.Add(note);
                continue;
            }
            if (!plan.AllowsFitting(kind, joint.Kind) && joint.Kind != JunctionKind.EnLinea) continue;
            string name = $"Unión {joint.Kind} en capa '{joint.Layer}' en {joint.Point}";
            string reach = string.Join(" + ", joint.Ordered.Select(e =>
                $"{plan.Network.Segments[e.Segment].Length:0} mm"));
            name += $" ({reach})";
            if (joint.Kind == JunctionKind.Codo) name += $", giro {NetworkBuilder.BendAngleDeg(joint, plan.Network):0.#}°";
            if (joint.Kind == JunctionKind.Transicion && joint.Note.Length > 0)
            {
                FittingFailed(report, joint.Kind, name, joint.Note);
                continue;
            }
            var participants = joint.Ordered.Select(e => curveAt(e.Segment, e.AtStart)).ToList();
            if (participants.Any(p => p is null))
            {
                if (joint.Kind != JunctionKind.EnLinea) FittingFailed(report, joint.Kind, name, "falta un tramo");
                continue;
            }
            var errors = new List<string>();
            bool done = false;
            var evaluated = joint.Kind;
            for (int order = 0; order < 2 && !done; order++)
            {
                using var tx = new SubTransaction(doc);
                tx.Start();
                try
                {
                    var c = joint.Ordered.Select((e, i) =>
                        FreeEnd(participants[i]!, endPoint(e.Segment, e.AtStart), Mm(plan.ToleranceMm))).ToArray();
                    if (c.Any(x => x == null)) throw new InvalidOperationException("falta un conector libre en el extremo previsto");
                    if (order > 0) (c[0], c[1]) = (c[1], c[0]);
                    if (order > 0 && joint.Kind == JunctionKind.Cruz)
                        (c[0], c[1], c[2], c[3]) = (c[2], c[3], c[1], c[0]);
                    var pipes = ConnectedPipeAxes(participants.OfType<Pipe>());
                    FamilyInstance? piece = null;
                    var actualKind = joint.Kind;
                    // En línea: se mira la medida real de Revit; si difiere, reducción (también en bandejas: el alto que
                    // solo dicen los rótulos no se ve en planta).
                    bool recheckSize = (actualKind is JunctionKind.EnLinea or JunctionKind.Transicion) &&
                        (kind is MepKind.Tuberia or MepKind.Conducto or MepKind.TuboElectrico or MepKind.Bandeja);
                    if (recheckSize)
                        actualKind = SameConnectorSize(c[0]!, c[1]!) ? JunctionKind.EnLinea : JunctionKind.Transicion;
                    evaluated = actualKind;
                    if (actualKind == JunctionKind.EnLinea)
                    {
                        actualKind = JunctionKind.EnLinea;
                        if (!Opposed(c[0]!, c[1]!) || !SameConnectorSize(c[0]!, c[1]!))
                            throw new InvalidOperationException("los conectores reales no coinciden en sección y dirección");
                        c[0]!.ConnectTo(c[1]!);
                        if (!c[0]!.IsConnectedTo(c[1]!)) throw new InvalidOperationException("Revit no enlazó directamente los extremos");
                    }
                    else
                    {
                        piece = actualKind switch
                        {
                            JunctionKind.Codo => doc.Create.NewElbowFitting(c[0], c[1]),
                            JunctionKind.Te => doc.Create.NewTeeFitting(c[0], c[1], c[2]),
                            JunctionKind.Cruz => doc.Create.NewCrossFitting(c[0], c[1], c[2], c[3]),
                            JunctionKind.Transicion => doc.Create.NewTransitionFitting(c[0], c[1]),
                            _ => null
                        };
                        if (piece is null) throw new InvalidOperationException("Revit no devolvió ninguna pieza");
                    }
                    doc.Regenerate();
                    string slopes = CheckPipeSlopes(doc, pipes);
                    var transitions = piece != null && actualKind == JunctionKind.Te
                        ? EndConnectors(piece).SelectMany(x => x.AllRefs.Cast<Connector>()).Select(x => x.Owner)
                            .OfType<FamilyInstance>().Where(x => x.Id != piece.Id &&
                                x.MEPModel is MechanicalFitting { PartType: PartType.Transition }).DistinctBy(x => x.Id).ToList()
                        : new List<FamilyInstance>();
                    if (tx.Commit() != TransactionStatus.Committed)
                        throw new InvalidOperationException("Revit anuló la subtransacción");
                    done = true;
                    if (piece != null) report.FittingWhere[piece.Id] = name;
                    if (piece != null) RecordFitting(report, piece, joint.Layer, actualKind);
                    foreach (var transition in transitions) RecordFitting(report, transition, joint.Layer, JunctionKind.Transicion);
                    report.Diagnostics.Add(name + (piece == null ? ": extremos enlazados directamente" :
                        $": CREADA con '{piece.Symbol.FamilyName} : {piece.Name}'") +
                        (transitions.Count > 0 ? $" con {transitions.Count} reducciones de enrutamiento" : "") + ".");
                    if (slopes.Length > 0 && sampled.Add(joint.Kind))
                        report.Diagnostics.Add($"{name}. Pendiente antes y después: {slopes}.");
                }
                catch (Exception ex)
                {
                    if (tx.GetStatus() == TransactionStatus.Started) tx.RollBack();
                    errors.Add(ex.Message);
                }
            }
            if (done) continue;
            string reason = string.Join(" / ", errors.Distinct());
            if (evaluated == JunctionKind.EnLinea)
                report.Diagnostics.Add($"{name}: sin pieza, extremos a revisar ({reason}).");
            else FittingFailed(report, evaluated, name, reason, FailureContext(doc, plan, joint, participants, evaluated));
        }
    }

    private static void FittingFailed(BuildReport report, JunctionKind kind, string name, string reason, string context = "")
    {
        report.FittingFailures++;
        report.FittingFailuresByKind[kind] = report.FittingFailuresByKind.GetValueOrDefault(kind) + 1;
        // Recuento por motivo para el informe: sin los ids ni las cifras entre paréntesis, que cambian en cada unión.
        string key = reason.Length == 0 ? "sin motivo" : reason.Split(new[] { " (" }, 2, StringSplitOptions.None)[0].Trim();
        if (key.Length > 160) key = key.Substring(0, 160) + "…";
        key = $"{kind}: {key}";
        report.FittingFailureReasons[key] = report.FittingFailureReasons.GetValueOrDefault(key) + 1;
        string line = $"{name}: NO creada → {reason}" + (context.Length > 0 ? $" [{context}]" : "") + ".";
        report.Diagnostics.Add(line);
        report.Problems.Add(line);
    }

    /// <summary>
    /// Datos para entender por qué Revit no creó una unión: giro, tramos tal como quedaron en Revit, riesgos del codo por
    /// su geometría (<see cref="ElbowRisks"/>) y las familias que el tipo tiene para esa unión con su rango de tamaños. Es
    /// solo informe: si algo no se puede leer, se omite.
    /// </summary>
    private static string FailureContext(Document doc, BuildPlan plan, Junction joint, IReadOnlyList<MEPCurve?> participants, JunctionKind kind)
    {
        var parts = new List<string>();
        try
        {
            var curves = participants.OfType<MEPCurve>().Where(c => c.IsValidObject).ToList();
            double angle = NetworkBuilder.BendAngleDeg(joint, plan.Network);
            if (!double.IsNaN(angle)) parts.Add($"giro {angle:0.#}°");
            if (curves.Count > 0)
                parts.Add("tramos en Revit " + string.Join(" + ", curves.Select(c => $"{ToMm(AxisOf(c).Length):0} mm {SizeOf(c)}")));
            if (kind == JunctionKind.Codo && !double.IsNaN(angle))
            {
                var risks = ElbowRisks.Of(angle, curves.Select(c => (ToMm(AxisOf(c).Length), SectionMm(c).V)));
                if (risks.Count > 0) parts.Add("riesgo: " + string.Join(", ", risks));
            }
            if (curves.FirstOrDefault() is { } first && doc.GetElement(first.GetTypeId()) is MEPCurveType type)
            {
                string rules = RoutingRules(doc, type, kind);
                if (rules.Length > 0) parts.Add(rules);
            }
        }
        catch (Exception ex) { parts.Add("sin más datos (" + ex.Message + ")"); }
        return string.Join("; ", parts);
    }

    /// <summary>Familias de esa unión en las preferencias de enrutamiento del tipo, con su rango de tamaños.</summary>
    private static string RoutingRules(Document doc, MEPCurveType type, JunctionKind kind)
    {
        RoutingPreferenceRuleGroupType group;
        switch (kind)
        {
            case JunctionKind.Codo: group = RoutingPreferenceRuleGroupType.Elbows; break;
            case JunctionKind.Te: group = RoutingPreferenceRuleGroupType.Junctions; break;
            case JunctionKind.Cruz: group = RoutingPreferenceRuleGroupType.Crosses; break;
            case JunctionKind.Transicion: group = RoutingPreferenceRuleGroupType.Transitions; break;
            default: return "";
        }
        // Bandejas y tubos eléctricos tienen sus uniones en parámetros del tipo, no en preferencias de enrutamiento.
        if (type is not (PipeType or DuctType)) return "";
        var rpm = type.RoutingPreferenceManager;
        var rules = new List<string>();
        for (int i = 0; i < rpm.GetNumberOfRules(group); i++)
        {
            var rule = rpm.GetRule(group, i);
            string family = doc.GetElement(rule.MEPPartId) is FamilySymbol fs ? $"'{fs.FamilyName} : {fs.Name}'" : "(ninguna)";
            string sizes = "todos los tamaños";
            for (int k = 0; k < rule.NumberOfCriteria; k++)
                if (rule.GetCriterion(k) is PrimarySizeCriterion size && ToMm(size.MaximumSize) < 100000)
                    sizes = $"de {ToMm(size.MinimumSize):0.#} a {ToMm(size.MaximumSize):0.#} mm";
            rules.Add($"{family} ({sizes})");
        }
        return $"tipo '{type.Name}', {kind} en sus preferencias de enrutamiento: " + (rules.Count == 0 ? "ninguna" : string.Join(", ", rules));
    }

    /// <summary>
    /// Revit no revisa los errores al cerrar cada subtransacción sino al confirmar la transacción entera, y ahí
    /// <see cref="WarningDismisser"/> aplica la solución que ofrece Revit, que a veces es BORRAR la pieza. Ya confirmado, se
    /// comprueba que cada unión contada como creada sigue en el modelo y conectada, y se corrigen los recuentos del informe.
    /// </summary>
    internal static void VerifyFittingsAfterCommit(Document doc, BuildReport report)
    {
        foreach (var (id, layer, kind) in report.FittingsCreated.ToList())
        {
            string where = report.FittingWhere.TryGetValue(id, out var w) ? w : $"Unión {kind} id {id} en capa '{layer}'";
            if (doc.GetElement(id) is not { IsValidObject: true } element)
            {
                report.FittingsCreated.RemoveAll(f => f.Id == id);
                report.CreatedIds.Remove(id);
                switch (kind)
                {
                    case JunctionKind.Codo: report.Elbows--; break;
                    case JunctionKind.Te: report.Tees--; break;
                    case JunctionKind.Cruz: report.Crosses--; break;
                    case JunctionKind.Transicion: report.Transitions--; break;
                }
                if (report.CeilingFittingIds.Remove(id)) report.CeilingElbows--;
                report.FittingsDeletedOnCommit++;
                string why = report.ErrorsByElement.TryGetValue(id, out var e) ? e
                    : "lo hizo al resolver un error de la confirmación (vea «Error de Revit» en PROBLEMAS)";
                FittingFailed(report, kind, where, "creada, pero Revit la borró al confirmar: " + why);
                continue;
            }
            int loose = EndConnectors(element).Count(c => !c.IsConnected);
            if (loose == 0) continue;
            report.FittingsLoose++;
            string line = $"{where}: sigue en el modelo pero con {loose} extremo(s) sin conectar tras confirmar; revísela.";
            report.Diagnostics.Add(line);
            report.Problems.Add(line);
        }
        // Tramos entre piezas que no caben: Revit no da error, pero el tramo desaparece, se queda sin longitud o se invierte
        // (las piezas de sus dos extremos se solapan).
        foreach (var (id, before) in report.CurveDirections)
        {
            string? problem = null;
            if (doc.GetElement(id) is not MEPCurve { IsValidObject: true } curve)
                problem = $"Tramo id {id}: ya no está en el modelo; Revit lo quitó al poner las piezas de sus extremos (no caben). Revise esa zona.";
            else if (curve.Location is LocationCurve { Curve: Line line })
            {
                var mid = line.Evaluate(0.5, true);
                string at = $"Tramo id {id} en X {ToMm(mid.X):0}, Y {ToMm(mid.Y):0} mm ({ToMm(line.Length):0} mm)";
                if (line.Length < Mm(1)) problem = $"{at}: se queda casi sin longitud entre sus piezas (no caben); revíselo.";
                else if (line.Direction.DotProduct(before) < 0)
                    problem = $"{at}: Revit lo ha invertido para encajar las piezas de sus extremos, que se solapan; revíselo.";
            }
            if (problem is null) continue;
            report.CurvesBrokenByFittings.Add(problem);
            report.Problems.Add(problem);
        }
    }

    private static void RecordFitting(BuildReport report, FamilyInstance fitting, string layer, JunctionKind kind)
    {
        if (report.FittingsCreated.Any(f => f.Id == fitting.Id)) return;
        report.CreatedIds.Add(fitting.Id);
        report.FittingsCreated.Add((fitting.Id, layer, kind));
        switch (kind)
        {
            case JunctionKind.Codo: report.Elbows++; break;
            case JunctionKind.Te: report.Tees++; break;
            case JunctionKind.Cruz: report.Crosses++; break;
            case JunctionKind.Transicion: report.Transitions++; break;
        }
    }

    private static IEnumerable<Connector> EndConnectors(Element element) =>
        (element switch
        {
            MEPCurve curve => curve.ConnectorManager,
            FamilyInstance fi => fi.MEPModel?.ConnectorManager,
            _ => null
        })?.Connectors.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.End) ?? Enumerable.Empty<Connector>();

    private static Connector? FreeEnd(Element element, XYZ point, double tolerance) => EndConnectors(element)
        .Where(c => !c.IsConnected && c.Origin.DistanceTo(point) <= tolerance)
        .MinBy(c => c.Origin.DistanceTo(point));

    private static bool Opposed(Connector a, Connector b) =>
        a.CoordinateSystem.BasisZ.DotProduct(b.CoordinateSystem.BasisZ) <= -Math.Cos(SlopeRules.ParallelAngleDeg * Math.PI / 180);

    private static (double Width, double? Height) ConnectorSize(Connector connector) => connector.Shape == ConnectorProfileType.Round
        ? (ToMm(2 * connector.Radius), null)
        : (ToMm(connector.Width), ToMm(connector.Height));

    private static bool SameConnectorSize(Connector a, Connector b) =>
        a.Shape == b.Shape && NetworkBuilder.SameSize(ConnectorSize(a), ConnectorSize(b));

    private static Line AxisOf(MEPCurve curve) =>
        (curve.Location as LocationCurve)?.Curve as Line ?? throw new InvalidOperationException($"tramo {curve.Id} sin eje recto");

    private static Dictionary<ElementId, Line> ConnectedPipeAxes(IEnumerable<Pipe> pipes)
    {
        var axes = new Dictionary<ElementId, Line>();
        var seen = new HashSet<ElementId>();
        var queue = new Queue<Element>(pipes);
        while (queue.TryDequeue(out var element))
        {
            if (!seen.Add(element.Id)) continue;
            if (element is Pipe pipe) axes[pipe.Id] = AxisOf(pipe);
            foreach (var from in EndConnectors(element).Where(c => c.IsConnected))
            foreach (Connector to in from.AllRefs)
            {
                var owner = to.Owner;
                if (seen.Contains(owner.Id) || to.ConnectorType != ConnectorType.End || !from.IsConnectedTo(to)) continue;
                if (owner is Pipe || owner is FamilyInstance &&
                    owner.Category?.Id.Value is (long)BuiltInCategory.OST_PipeFitting or (long)BuiltInCategory.OST_PipeAccessory)
                    queue.Enqueue(owner);
            }
        }
        return axes;
    }

    private static string CheckPipeSlopes(Document doc, IReadOnlyDictionary<ElementId, Line> before)
    {
        static double Ratio(XYZ direction)
        {
            double horizontal = Math.Sqrt(direction.X * direction.X + direction.Y * direction.Y);
            return horizontal <= PlanDefaults.PipeSlopeToleranceRatio ? double.PositiveInfinity : direction.Z / horizontal;
        }
        static string Format(double ratio) => double.IsInfinity(ratio) ? "vertical" : $"{ratio * 100:0.######} %";
        var values = new List<string>();
        var changes = new List<string>();
        foreach (var (id, axis) in before)
        {
            if (doc.GetElement(id) is not Pipe pipe) throw new InvalidOperationException($"Revit eliminó el tubo {id}");
            var a = axis.Direction;
            var b = AxisOf(pipe).Direction;
            if (a.DotProduct(b) < 0) b = b.Negate();
            double prior = Ratio(a), after = Ratio(b);
            string value = $"tubo {id} {Format(prior)} → {Format(after)}";
            if (prior != after && (double.IsInfinity(prior) || double.IsInfinity(after) ||
                Math.Abs(prior - after) > PlanDefaults.PipeSlopeToleranceRatio))
                changes.Add(value);
            values.Add(value);
        }
        if (changes.Count > 0) throw new InvalidOperationException("Revit cambió la pendiente, pieza deshecha (" + string.Join(", ", changes) + ")");
        return string.Join(", ", values.Take(4));
    }
}
