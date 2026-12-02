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
            using var st = new SubTransaction(doc);
            st.Start();
            try
            {
                var system = pipe.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM)?.AsElementId() ?? ElementId.InvalidElementId;
                var vertical = Pipe.Create(doc, system, pipe.GetTypeId(), level.Id, top, new XYZ(top.X, top.Y, zInlet));
                vertical.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM)?.Set(pipe.Diameter);
                doc.Regenerate();
                var vTop = EndConnectors(vertical).OrderBy(c => c.Origin.DistanceTo(top)).First();
                if (drop.AtEnd)
                {
                    var end = EndConnectors(pipe).Where(c => !c.IsConnected).OrderBy(c => c.Origin.DistanceTo(top)).FirstOrDefault()
                              ?? throw new InvalidOperationException("el extremo de la tubería ya está unido a otra pieza");
                    if (end.Origin.DistanceTo(top) > Mm(300)) throw new InvalidOperationException("el extremo libre de la tubería no está en el punto de la bajada");
                    doc.Create.NewElbowFitting(end, vTop);
                }
                else
                {
                    var otherId = PlumbingUtils.BreakCurve(doc, pipe.Id, top);
                    var other = doc.GetElement(otherId) as Pipe ?? throw new InvalidOperationException("Revit no partió la tubería");
                    doc.Regenerate();
                    var c1 = EndConnectors(pipe).Where(c => !c.IsConnected).OrderBy(c => c.Origin.DistanceTo(top)).First();
                    var c2 = EndConnectors(other).Where(c => !c.IsConnected).OrderBy(c => c.Origin.DistanceTo(top)).First();
                    if (c1.Origin.DistanceTo(top) > tolerance || c2.Origin.DistanceTo(top) > tolerance)
                        throw new InvalidOperationException("los extremos partidos no coinciden con el punto de la bajada");
                    doc.Create.NewTeeFitting(c1, c2, vTop);
                    list.Add(other);
                }
                st.Commit();
                report.DropsCreated++;
                if (drop.Assumed && report.DropNotes.Count(n => n.Contains("SUPUESTA")) < 40)
                    report.DropNotes.Add($"{what}: creada; revise la altura de la toma.");
            }
            catch (Exception ex)
            {
                if (st.HasStarted() && !st.HasEnded()) st.RollBack();
                report.DropNotes.Add($"{what}: no se pudo crear ({ex.Message}).");
            }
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
