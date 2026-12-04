using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using CadMepRevit.Core;

namespace CadMepRevit.Revit;

/// <summary>Piezas de ISO-REV sobre la tubería ya creada: válvulas en línea y llaves de escuadra al final de las bajadas.</summary>
public static partial class MepBuilder
{
    /// <summary>
    /// Inserta una válvula en la tubería: la orienta con el tubo, la ajusta a su diámetro, corta el tubo y conecta los dos
    /// trozos a sus conectores. Devuelve la nota para el informe. Lanza una excepción si no se puede (dentro de una
    /// subtransacción, para deshacerlo).
    /// </summary>
    internal static string InsertInlineValve(Document doc, Level level, FamilyInstance valve, Pipe target, XYZ point)
    {
        var dir = AxisOf(target).Direction;
        OrientNetworkFamily(doc, valve, NetworkBlockKind.EnLinea, dir, point);
        var result = InsertAccessory(doc, level, valve, target, AxisOf(target).Project(point).XYZPoint, Mm(PlanDefaults.ToleranceMm), Mm(PlanDefaults.MinLengthMm));
        return result.Note;
    }

    /// <summary>
    /// Llave de escuadra al final de una bajada: el conector vertical de la llave hacia la tubería (que acaba en ella) y el
    /// otro hacia <paramref name="outward"/> (fuera del muro, hacia la estancia); la llave toma el diámetro del tubo y se
    /// conecta. Sin <paramref name="outward"/>, la salida queda como la deja la familia (SUPUESTO).
    /// </summary>
    internal static string AttachAngleStop(Document doc, FamilyInstance stop, Pipe drop, XYZ endPoint, XYZ? outward)
    {
        double tol = Mm(PlanDefaults.ToleranceMm);
        doc.Regenerate();
        var end = FreeEnd(drop, endPoint, Mm(30)) ?? throw new InvalidOperationException("la bajada no tiene libre su extremo junto a la toma");
        var ports = EndConnectors(stop).Where(c => c.Domain == Domain.DomainPiping).ToList();
        if (ports.Count < 2) throw new InvalidOperationException("la familia de la llave no tiene dos conectores de tubería");
        // Entrada: el conector vertical de la familia (en una llave de escuadra, el que sube al grifo); se une a la bajada.
        int inletId = ports.OrderByDescending(c => Math.Abs(c.CoordinateSystem.BasisZ.Z)).First().Id;
        int outletId = ports.First(c => c.Id != inletId).Id;
        var pivot = (stop.Location as LocationPoint)?.Point ?? endPoint;
        var toPipe = end.CoordinateSystem.BasisZ.Negate();
        Connector Port(int id) { doc.Regenerate(); return EndConnectors(stop).Single(c => c.Id == id); }

        // 1 · Entrada mirando a la tubería.
        var current = Port(inletId).CoordinateSystem.BasisZ;
        double angle = current.AngleTo(toPipe);
        if (angle > 1e-6)
        {
            var axis = current.CrossProduct(toPipe);
            if (axis.GetLength() < 1e-9) axis = Math.Abs(current.Z) < 0.9 ? XYZ.BasisZ : XYZ.BasisX;
            ElementTransformUtils.RotateElement(doc, stop.Id, Line.CreateUnbound(pivot, axis.Normalize()), angle);
        }
        // 2 · Salida hacia la estancia (giro alrededor de la vertical).
        string orientation = "salida como la deja la familia (no hay muro cerca: SUPUESTO)";
        if (outward is not null)
        {
            var o = Port(outletId).CoordinateSystem.BasisZ;
            var h = new XYZ(o.X, o.Y, 0);
            var w = new XYZ(outward.X, outward.Y, 0);
            if (h.GetLength() > 1e-6 && w.GetLength() > 1e-6)
            {
                h = h.Normalize(); w = w.Normalize();
                double turn = Math.Atan2(h.CrossProduct(w).Z, h.DotProduct(w));
                if (Math.Abs(turn) > 1e-6)
                    ElementTransformUtils.RotateElement(doc, stop.Id, Line.CreateUnbound(pivot, XYZ.BasisZ), turn);
                orientation = "salida perpendicular al muro, hacia la estancia";
            }
        }
        // 3 · Diámetro del tubo y entrada sobre el final de la bajada.
        TryResizeAccessory(doc, new List<Connector> { Port(inletId), Port(outletId) }, end);
        var move = end.Origin - Port(inletId).Origin;
        if (move.GetLength() > 1e-9) ElementTransformUtils.MoveElement(doc, stop.Id, move);
        doc.Regenerate();
        end = FreeEnd(drop, endPoint, Mm(30)) ?? throw new InvalidOperationException("la bajada dejó de tener libre su extremo");
        var transition = ConnectPorts(doc, end, Port(inletId), tol, allowTransition: true);
        return orientation + (transition is null ? "" : $"; con reducción {transition.Id}");
    }
}
