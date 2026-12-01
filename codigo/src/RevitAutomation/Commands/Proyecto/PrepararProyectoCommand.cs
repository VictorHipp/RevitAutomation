using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using CadMepRevit.Revit;
using CadMepRevit.Ui;

namespace RevitAutomation.Addin.Commands.Proyecto;

/// <summary>
/// Botón «Preparar proyecto» (panel Proyecto, el primero de la pestaña): copia de la plantilla «Sistemas» de Revit lo
/// que le falte al proyecto abierto, sin sobrescribir nada, y deja un informe. Un solo Ctrl+Z lo deshace.
/// </summary>
[Transaction(TransactionMode.Manual)]
[Regeneration(RegenerationOption.Manual)]
public sealed class PrepararProyectoCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        var doc = commandData.Application.ActiveUIDocument?.Document;
        if (doc is null || doc.IsFamilyDocument)
        {
            Messages.Error("No hay ningún proyecto abierto.", "Abra o cree un proyecto de Revit (.rvt) y vuelva a pulsar «Preparar proyecto».");
            return Result.Cancelled;
        }
        if (doc.IsReadOnly)
        {
            Messages.Error("El proyecto está abierto en solo lectura.", "Guarde una copia editable o ábralo con permisos de escritura.");
            return Result.Cancelled;
        }
        return Show(ProjectPreparer.RunWithReport(doc)) ? Result.Succeeded : Result.Cancelled;
    }

    private static bool Show((ProjectPreparer.Outcome Outcome, string ReportPath) r)
    {
        var o = r.Outcome;
        string resumen = $"Añadido: {o.Added.Count} · Ya existía y se conserva: {o.Kept.Distinct().Count()}" +
                         (o.Problems.Count > 0 ? $" · No se pudo: {o.Problems.Count}" : "") +
                         (r.ReportPath.Length > 0 ? $"\n\nInforme completo: {r.ReportPath}" : "");
        if (o.Done)
            Messages.Info("Proyecto preparado.", resumen + "\n\nNo se ha sobrescrito nada del proyecto. Ctrl+Z deshace todo lo añadido.",
                string.Join("\n", o.Added.Take(60)) + (o.Added.Count > 60 ? $"\n… y {o.Added.Count - 60} más (ver informe)" : ""));
        else
            Messages.Error("No se pudo preparar el proyecto.", string.Join("\n", o.Problems));
        return o.Done;
    }
}
