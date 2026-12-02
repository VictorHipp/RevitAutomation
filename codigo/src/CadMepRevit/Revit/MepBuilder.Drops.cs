using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using CadMepRevit.Core;

namespace CadMepRevit.Revit;

public static partial class MepBuilder
{
    /// <summary>
    /// Bajadas a las tomas de los aparatos (ver WaterInlets): desde la tubería ya colocada (con su altura final, también
    /// la del techo) hasta la altura de la toma, con el mismo tipo, sistema y diámetro. En el extremo de la tubería se une
    /// con un codo; en medio, se parte la tubería y se pone una te. Cada bajada va en su propia subtransacción: si Revit
    /// no puede crear su pieza, se deshace solo esa bajada y se informa.
    /// </summary>
    private static void BuildDrops(Document doc, Level level, BuildPlan plan, Dictionary<int, List<MEPCurve>> pieces,
        Func<double, double, XYZ> toPlan, BuildReport report)
    {
        if (plan.Drops.Count == 0) return;
        double tolerance = Mm(Math.Max(plan.ToleranceMm, 5));
        foreach (var drop in plan.Drops)
        {
            string what = $"Bajada de {Label(drop.Service)} a '{drop.Fixture}' ({(drop.AtEnd ? "en el extremo" : "con te")}, toma a {drop.InletMm:0} mm" +
                          (drop.Assumed ? " SUPUESTA" : " del plano") + ")";
            if (!pieces.TryGetValue(drop.Segment, out var list))
            {
                report.DropNotes.Add($"{what}: no se creó la tubería de la que baja.");
                continue;
            }
            var at = toPlan(drop.PointMm.X, drop.PointMm.Y);
            Pipe? pipe = null;
            XYZ top = XYZ.Zero;
            double best = double.MaxValue;
            foreach (var p in list.OfType<Pipe>().Where(p => p.IsValidObject))
            {
                var axis = AxisOf(p);
                XYZ a = axis.GetEndPoint(0), b = axis.GetEndPoint(1);
                var flat = new XYZ(b.X - a.X, b.Y - a.Y, 0);
                double len2 = flat.DotProduct(flat);
                if (len2 < 1e-12) continue;
                double t = Math.Clamp(new XYZ(at.X - a.X, at.Y - a.Y, 0).DotProduct(flat) / len2, 0, 1);
                var q = a + (b - a) * t;
                double d = new XYZ(q.X - at.X, q.Y - at.Y, 0).GetLength();
                if (d < best) { best = d; pipe = p; top = q; }
            }
            if (pipe is null || best > Mm(300))
            {
                report.DropNotes.Add($"{what}: no se encuentra la tubería en el punto de la bajada.");
                continue;
            }
            double zInlet = level.ProjectElevation + Mm(drop.InletMm);
            if (Math.Abs(top.Z - zInlet) < Mm(50))
            {
                report.DropNotes.Add($"{what}: la tubería ya está a la altura de la toma; no hace falta bajada.");
                continue;
            }
            // Intentos: el punto previsto; si la te no cabe (otra pieza muy cerca), 120 y 240 mm a cada lado sobre la misma
            // tubería; y, si la tubería acaba cerca y libre, en su extremo con un codo.
            var axisLine = AxisOf(pipe);
            var along = (axisLine.GetEndPoint(1) - axisLine.GetEndPoint(0)).Normalize();
            var attempts = new List<(XYZ Top, bool AtEnd, string Note)> { (top, drop.AtEnd, "") };
            if (!drop.AtEnd)
            {
                foreach (double mm in new[] { 120.0, -120.0, 240.0, -240.0 })
                    attempts.Add((top + along * Mm(mm), false, $"movida {Math.Abs(mm):0} mm sobre la tubería porque la te no cabía en el punto previsto"));
                var freeEnd = EndConnectors(pipe).Where(c => !c.IsConnected).OrderBy(c => c.Origin.DistanceTo(top)).FirstOrDefault();
                if (freeEnd != null && freeEnd.Origin.DistanceTo(top) <= Mm(400))
                    attempts.Add((freeEnd.Origin, true, "en el extremo de la tubería (con codo) porque la te no cabía"));
            }
            string? lastError = null;
            bool created = false;
            foreach (var (tryTop, atEnd, note) in attempts)
            {
                if (!pipe.IsValidObject) break;
                // El punto tiene que seguir dentro de la tubería y lejos de sus extremos para una te.
                var ax = AxisOf(pipe);
                if (!atEnd && (tryTop.DistanceTo(ax.GetEndPoint(0)) < Mm(60) || tryTop.DistanceTo(ax.GetEndPoint(1)) < Mm(60) ||
                               ax.Distance(tryTop) > Mm(5))) continue;
                using var st = new SubTransaction(doc);
                st.Start();
                try
                {
                    var system = pipe.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM)?.AsElementId() ?? ElementId.InvalidElementId;
                    var vertical = Pipe.Create(doc, system, pipe.GetTypeId(), level.Id, tryTop, new XYZ(tryTop.X, tryTop.Y, zInlet));
                    vertical.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM)?.Set(pipe.Diameter);
                    doc.Regenerate();
                    var vTop = EndConnectors(vertical).OrderBy(c => c.Origin.DistanceTo(tryTop)).First();
                    if (atEnd)
                    {
                        var end = EndConnectors(pipe).Where(c => !c.IsConnected).OrderBy(c => c.Origin.DistanceTo(tryTop)).FirstOrDefault()
                                  ?? throw new InvalidOperationException("el extremo de la tubería ya está unido a otra pieza");
                        if (end.Origin.DistanceTo(tryTop) > Mm(300)) throw new InvalidOperationException("el extremo libre de la tubería no está en el punto de la bajada");
                        doc.Create.NewElbowFitting(end, vTop);
                    }
                    else
                    {
                        var otherId = PlumbingUtils.BreakCurve(doc, pipe.Id, tryTop);
                        var other = doc.GetElement(otherId) as Pipe ?? throw new InvalidOperationException("Revit no partió la tubería");
                        doc.Regenerate();
                        var c1 = EndConnectors(pipe).Where(c => !c.IsConnected).OrderBy(c => c.Origin.DistanceTo(tryTop)).First();
                        var c2 = EndConnectors(other).Where(c => !c.IsConnected).OrderBy(c => c.Origin.DistanceTo(tryTop)).First();
                        if (c1.Origin.DistanceTo(tryTop) > tolerance || c2.Origin.DistanceTo(tryTop) > tolerance)
                            throw new InvalidOperationException("los extremos partidos no coinciden con el punto de la bajada");
                        doc.Create.NewTeeFitting(c1, c2, vTop);
                        list.Add(other);
                    }
                    st.Commit();
                    created = true;
                    report.DropsCreated++;
                    if (note.Length > 0) report.DropNotes.Add($"{what}: creada {note}.");
                    else if (drop.Assumed && report.DropNotes.Count(n => n.Contains("SUPUESTA")) < 40)
                        report.DropNotes.Add($"{what}: creada; revise la altura de la toma.");
                    break;
                }
                catch (Exception ex)
                {
                    if (st.HasStarted() && !st.HasEnded()) st.RollBack();
                    lastError = ex.Message;
                }
            }
            if (!created)
                report.DropNotes.Add($"{what}: no se pudo crear ({lastError ?? "no hay sitio en la tubería"}); hágala a mano.");
        }

        static string Label(PipeService s) => s switch
        {
            PipeService.Cold => "agua fría",
            PipeService.Hot => "agua caliente",
            PipeService.Recirculation => "retorno de agua caliente",
            _ => "agua"
        };
    }
}
