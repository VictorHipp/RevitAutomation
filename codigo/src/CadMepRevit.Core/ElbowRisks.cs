namespace CadMepRevit.Core;

/// <summary>
/// Codos con riesgo de fallar en Revit por su geometría en el plano, antes de crearlos. No cambia lo que se modela: sirve
/// para el informe (motivo de un codo no creado) y para el analizador de codos fuera de Revit
/// (tests/CadMepRevit.PlanComparison/Analizar-Codos.ps1). Los umbrales son orientativos y proporcionales al diámetro.
/// </summary>
public static class ElbowRisks
{
    /// <summary>Por debajo de este giro (grados) el codo es casi recto: suele ser una línea algo torcida en el CAD.</summary>
    public const double NearlyStraightDeg = 5;
    /// <summary>Por encima de este giro (grados) muchas familias de codo no tienen pieza.</summary>
    public const double SharpTurnDeg = 91;
    /// <summary>Largo mínimo orientativo de cada tramo para que quepa el codo: este factor por el diámetro…</summary>
    public const double LegDiameterFactor = 3;
    /// <summary>…y nunca menos de estos milímetros.</summary>
    public const double LegMinMm = 150;

    /// <summary>Intervalos de giro para los recuentos del analizador.</summary>
    public static readonly (string Label, double From, double To)[] AngleBands =
    {
        ("menos de 5°", 0, 5), ("5–30°", 5, 30), ("30–60°", 30, 60), ("60–89°", 60, 89), ("89–91°", 89, 91), ("más de 91°", 91, 181)
    };

    public static double MinLegMm(double diameterMm) => Math.Max(LegMinMm, LegDiameterFactor * diameterMm);

    /// <summary>Riesgos de un codo de ese giro con esos tramos (largo y diámetro en mm). Vacío si no se ve ninguno.</summary>
    public static List<string> Of(double angleDeg, IEnumerable<(double Length, double Diameter)> legs)
    {
        var risks = new List<string>();
        if (angleDeg < NearlyStraightDeg) risks.Add($"casi recto (menos de {NearlyStraightDeg:0}°)");
        if (angleDeg > SharpTurnDeg) risks.Add("giro de más de 90°");
        if (legs.Any(l => l.Length < MinLegMm(l.Diameter))) risks.Add("tramo corto para la pieza");
        return risks;
    }
}
