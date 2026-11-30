using System.Reflection;
using Autodesk.Revit.UI;
using CadMepRevit;
using RevitAutomation.Addin.Commands;

namespace RevitAutomation.Addin;

/// <summary>
/// Crea la pestaña única «RevitAutomation» al arrancar Revit. Cada sección es un panel con su desplegable:
/// CAD-REV (del plano CAD a Revit), Instalaciones (salas técnicas, patinillo, aislamiento, llaves), Etiquetado,
/// Documentación (planos y exportaciones) y Región (sectorización). Los nombres y descripciones salen en el idioma de
/// Revit (español o, con cualquier otro idioma, inglés): ver <see cref="RibbonTexts"/>.
/// </summary>
public sealed class RevitAutomationApplication : IExternalApplication
{
    public const string TabName = "RevitAutomation";

#if NETFRAMEWORK
    // Revit 2023 y 2024 (.NET Framework 4.8) no tienen redirecciones de ensamblados para los complementos: las bibliotecas
    // que acompañan al DLL (System.Text.Json, System.Memory…) se buscan aquí en la carpeta del complemento, sea cual sea
    // la versión que pida quien las usa.
    static RevitAutomationApplication() => AppDomain.CurrentDomain.AssemblyResolve += ResolverDesdeCarpeta;

    private static Assembly? ResolverDesdeCarpeta(object? sender, ResolveEventArgs args)
    {
        try
        {
            string nombre = new AssemblyName(args.Name).Name ?? "";
            if (nombre.Length == 0 || nombre.EndsWith(".resources", StringComparison.OrdinalIgnoreCase)) return null;
            string carpeta = Path.GetDirectoryName(typeof(RevitAutomationApplication).Assembly.Location) ?? "";
            string ruta = Path.Combine(carpeta, nombre + ".dll");
            if (!File.Exists(ruta)) return null;
            foreach (var cargado in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    if (!cargado.IsDynamic && string.Equals(cargado.Location, ruta, StringComparison.OrdinalIgnoreCase)) return cargado;
                }
                catch (NotSupportedException) { }
            }
            return Assembly.LoadFrom(ruta);
        }
        catch
        {
            return null;
        }
    }
#endif

    public Result OnStartup(UIControlledApplication application)
    {
        // Textos de la cinta en el idioma de Revit: español si Revit está en español; si no, inglés (RibbonTexts.cs).
        var t = RibbonTexts.Spanish;
        try { t = RibbonTexts.For(application.ControlledApplication.Language); }
        catch { /* si no se puede leer el idioma, la cinta queda en español */ }
        try
        {
            try { application.CreateRibbonTab(TabName); }
            catch (Autodesk.Revit.Exceptions.ArgumentException) { /* la pestaña ya existe */ }
            string asm = Assembly.GetExecutingAssembly().Location;

            // 1 · CAD-REV: del plano CAD (DWG/DXF) a Revit, un botón por instalación.
            var cadPanel = application.CreateRibbonPanel(TabName, CadRevRibbon.Name);
            var cad = Menu(cadPanel, "RevitAutomation_CadRev", CadRevRibbon.Name, t.CadRevTip);
            cad.Image = CadRevRibbon.Icon("CAD", System.Windows.Media.Color.FromRgb(0x24, 0x70, 0xB8), 16);
            cad.LargeImage = CadRevRibbon.Icon("CAD", System.Windows.Media.Color.FromRgb(0x24, 0x70, 0xB8), 32);
            var cadRevCommands = new[] { typeof(Commands.CadRev.CadRevPipesCommand), typeof(Commands.CadRev.CadRevDuctsCommand),
                typeof(Commands.CadRev.CadRevTraysCommand), typeof(Commands.CadRev.CadRevLightingCommand), typeof(Commands.CadRev.CadRevEquipmentCommand) };
            foreach (var b in CadRevRibbon.Buttons(asm, cadRevCommands, typeof(Commands.CadRev.CadRevAvailability).FullName!, t.CadRevButtons, t.CadRevSteps))
                cad.AddPushButton(b);

            // 2 · Instalaciones: salas técnicas (desplegable propio) y herramientas de fontanería.
            var installPanel = application.CreateRibbonPanel(TabName, t.PanelInstallations);
            var salas = Menu(installPanel, "RevitAutomation_SalasTecnicas", t.TechRooms, t.TechRoomsTip, RibbonIcon.TechRoom);
            Add(salas, "RevitAutomation_SalaContadores", t.RoomWaterMeters, asm, typeof(Commands.SalasTecnicas.SalaContadoresAguaCommand),
                t.RoomWaterMetersTip + t.TechRoomSteps, RibbonIcon.TechRoomWaterMeters);
            Add(salas, "RevitAutomation_SalaElectricidad", t.RoomElectrical, asm, typeof(Commands.SalasTecnicas.SalaElectricidadCommand),
                t.RoomElectricalTip + t.TechRoomSteps, RibbonIcon.TechRoomElectrical);
            Add(salas, "RevitAutomation_SalaPci", t.RoomFire, asm, typeof(Commands.SalasTecnicas.SalaPciCommand),
                t.RoomFireTip + t.TechRoomSteps, RibbonIcon.TechRoomFire);
            Add(salas, "RevitAutomation_SalaFontaneria", t.RoomPlumbing, asm, typeof(Commands.SalasTecnicas.SalaFontaneriaCommand),
                t.RoomPlumbingTip + t.TechRoomSteps, RibbonIcon.TechRoomPlumbing);

            var plumbing = Menu(installPanel, "RevitAutomation_Fontaneria", t.Plumbing, t.PlumbingTip, RibbonIcon.Shaft);
            Add(plumbing, "RevitAutomation_Patinillo", t.Shaft, asm, typeof(Commands.Patinillo.PatinilloCommand), t.ShaftTip, RibbonIcon.Shaft);
            Add(plumbing, "RevitAutomation_Aislamiento", t.Insulation, asm, typeof(Commands.Aislamiento.AislamientoCommand), t.InsulationTip,
                RibbonIcon.Insulation);
            Add(plumbing, "RevitAutomation_LlavesLocalHumedo", t.WetRoomValves, asm, typeof(Commands.LlavesLocalHumedo.LlavesLocalHumedoCommand),
                t.WetRoomValvesTip, RibbonIcon.Pipe);

            // 3 · Etiquetado de instalaciones con las etiquetas del propio modelo, sin solapes.
            var tagPanel = application.CreateRibbonPanel(TabName, t.PanelTagging);
            var tags = Menu(tagPanel, "RevitAutomation_Tagging", t.Tagging, t.TaggingTip, RibbonIcon.Tag);
            Add(tags, "RevitAutomation_TagSelectedPipes", t.TagPipes, asm, typeof(Commands.PipeTagging.PipeTagSelectedCommand),
                t.TagPipesTip, RibbonIcon.Pipe);
            Add(tags, "RevitAutomation_TagSelectedDucts", t.TagDucts, asm, typeof(Commands.PipeTagging.DuctTagSelectedCommand),
                t.TagDuctsTip, RibbonIcon.Duct);
            Add(tags, "RevitAutomation_TagSelectedCableTrays", t.TagTrays, asm, typeof(Commands.PipeTagging.CableTrayTagSelectedCommand),
                t.TagTraysTip, RibbonIcon.CableTray);
            Add(tags, "RevitAutomation_TagSelectedFamilies", t.TagFamilies, asm, typeof(Commands.PipeTagging.FamilyTagSelectedCommand),
                t.TagFamiliesTip, RibbonIcon.Extinguisher);
            Add(tags, "RevitAutomation_TagSelectedLuminaires", t.TagLuminaires, asm, typeof(Commands.PipeTagging.LuminaireTagSelectedCommand),
                t.TagLuminairesTip, RibbonIcon.Luminaire);

            // 4 · Documentación: planos (láminas) y exportaciones a PDF y CAD.
            var docPanel = application.CreateRibbonPanel(TabName, t.PanelDocumentation);
            var planos = Menu(docPanel, "RevitAutomation_Planos", t.Sheets, t.SheetsTip, RibbonIcon.Sheets);
            var planosActions = new (string Id, string Label, Type Command, RibbonIcon Icon, string Tip)[]
            {
                ("RevitAutomation_PlanosPlumbing", t.SheetsPlumbing, typeof(Commands.Planos.PlanosPlumbingCommand), RibbonIcon.Pipe, t.SheetsPlumbingTip),
                ("RevitAutomation_PlanosHvac", t.SheetsHvac, typeof(Commands.Planos.PlanosHvacCommand), RibbonIcon.Duct, t.SheetsHvacTip),
                ("RevitAutomation_PlanosElectrical", t.SheetsElectrical, typeof(Commands.Planos.PlanosElectricalCommand), RibbonIcon.CableTray, t.SheetsElectricalTip),
                ("RevitAutomation_PlanosLighting", t.SheetsLighting, typeof(Commands.Planos.PlanosLightingCommand), RibbonIcon.Luminaire, t.SheetsLightingTip),
                ("RevitAutomation_PlanosGeneric", t.SheetsGeneric, typeof(Commands.Planos.PlanosGenericCommand), RibbonIcon.GenericModel, t.SheetsGenericTip),
                ("RevitAutomation_PlanosAll", t.SheetsAll, typeof(Commands.Planos.PlanosAllCommand), RibbonIcon.Sheets, t.SheetsAllTip),
            };
            for (int i = 0; i < planosActions.Length; i++)
            {
                if (i == planosActions.Length - 1) planos.AddSeparator();
                var a = planosActions[i];
                Add(planos, a.Id, a.Label, asm, a.Command, a.Tip + t.SheetsSteps, a.Icon);
            }
            var export = Menu(docPanel, "RevitAutomation_Exportar", t.Export, t.ExportTip, RibbonIcon.Pdf);
            Add(export, "RevitAutomation_ExportPdf", t.ExportPdf, asm, typeof(PdfExportCommand), t.ExportPdfTip, RibbonIcon.Pdf);
            Add(export, "RevitAutomation_ExportCad", t.ExportCad, asm, typeof(CadExportCommand), t.ExportCadTip, RibbonIcon.Cad);

            // 5 · Región: sectorización calcada del CAD vinculado.
            var regionPanel = application.CreateRibbonPanel(TabName, t.PanelRegion);
            var region = Menu(regionPanel, "RevitAutomation_RegionMenu", t.Region, t.RegionMenuTip, RibbonIcon.Region);
            Add(region, "RevitAutomation_Region", t.RegionButton, asm, typeof(Commands.Regiones.RegionCommand), t.RegionButtonTip, RibbonIcon.Region);
            return Result.Succeeded;
        }
        catch (Exception ex)
        {
            Autodesk.Revit.UI.TaskDialog.Show(TabName, t.StartupError(TabName, ex.Message));
            return Result.Failed;
        }
    }

    public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;

    private static PulldownButton Menu(RibbonPanel panel, string id, string label, string tip, RibbonIcon? icon = null)
    {
        var menu = (PulldownButton)panel.AddItem(new PulldownButtonData(id, label));
        menu.ToolTip = tip;
        if (icon is { } i)
        {
            menu.Image = RibbonIcons.Create(i, 16);
            menu.LargeImage = RibbonIcons.Create(i, 32);
        }
        return menu;
    }

    private static void Add(PulldownButton menu, string id, string label, string assemblyPath, Type command, string tip, RibbonIcon icon)
    {
        var button = menu.AddPushButton(new PushButtonData(id, label, assemblyPath, command.FullName!));
        button.ToolTip = tip;
        button.Image = RibbonIcons.Create(icon, 16);
        button.LargeImage = RibbonIcons.Create(icon, 32);
    }
}
