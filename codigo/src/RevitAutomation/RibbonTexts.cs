using Autodesk.Revit.ApplicationServices;

namespace RevitAutomation.Addin;

/// <summary>
/// Textos de la cinta (nombres de paneles, desplegables y botones, y sus descripciones) en español y en inglés.
/// Se eligen al arrancar según el idioma de Revit: español si Revit está en español y, con cualquier otro idioma,
/// inglés (EE. UU., con los términos de Revit en inglés). Las ventanas, los mensajes y los informes de las herramientas
/// siguen en español. Para añadir otro idioma, ampliar <see cref="T"/>.
/// </summary>
internal sealed class RibbonTexts
{
    private readonly bool _es;

    private RibbonTexts(bool spanish) => _es = spanish;

    /// <summary>Textos para el idioma de Revit; en español si no se puede leer el idioma.</summary>
    public static RibbonTexts For(LanguageType language) => new(language == LanguageType.Spanish);

    public static RibbonTexts Spanish => new(true);

    public bool IsSpanish => _es;

    private string T(string es, string en) => _es ? es : en;

    // ── Paneles ──
    public string PanelInstallations => T("Instalaciones", "MEP");
    public string PanelTagging => T("Etiquetado", "Tagging");
    public string PanelDocumentation => T("Documentación", "Documentation");
    public string PanelRegion => T("Región", "Region");

    // ── CAD-REV ──
    public string CadRevTip => T(
        "Del plano CAD (DWG/DXF) a Revit: un botón por instalación (tuberías, conductos, bandejas, luminarias, equipos y PCI). " +
        "Las redes colgadas siguen el techo; al final, informe de lo modelado, lo no modelado y por qué.",
        "From the CAD drawing (DWG/DXF) to Revit: one button per building service (pipes, ducts, cable trays, lighting fixtures, " +
        "devices and fire protection). Suspended runs follow the ceiling; at the end, a report of what was modelled, what was not and why.");

    /// <summary>Pasos comunes a los cinco botones de CAD-REV (se añaden a la descripción larga).</summary>
    public string CadRevSteps => T(
        "1) Elija el plano. 2) Si el proyecto tiene varios niveles, diga en qué planta se modela (es la única pregunta). " +
        "3) Al final verá un informe: qué se ha modelado, qué no y por qué (y qué botón lo modela), avisos y valores supuestos. " +
        "Lo que otro botón ya colocó en el mismo sitio no se repite. Ctrl+Z lo deshace todo.",
        "1) Choose the drawing. 2) If the project has several levels, say which floor to model (this is the only question). " +
        "3) At the end you get a report: what was modelled, what was not and why (and which button models it), warnings and assumed values. " +
        "Anything another button already placed in the same spot is not repeated. Ctrl+Z undoes everything.");

    /// <summary>Los cinco botones de CAD-REV, en el orden de <c>CadRevRibbon.Buttons</c>: nombre, descripción corta y larga.</summary>
    public IReadOnlyList<(string Text, string Tip, string What)> CadRevButtons => new[]
    {
        (T("Tuberías", "Pipes"),
         T("Modela tuberías y bajantes con codos, tes y reducciones. Coloca aparatos, válvulas y equipos de agua.",
           "Models pipes and stacks with elbows, tees and reducers. Places plumbing fixtures, valves and water equipment."),
         T("Aplica diámetros, pendientes y cotas del plano; las tuberías colgadas sin cota siguen el techo (100 mm bajo el forjado). " +
           "Los encuentros de cuatro tubos quedan para el técnico.",
           "Applies diameters, slopes and elevations from the drawing; suspended pipes without an elevation follow the ceiling (100 mm below the slab). " +
           "Four-way pipe junctions are left for the technician.")),
        (T("Conductos", "Ducts"),
         T("Modela conductos con codos, tes, cruces y reducciones, y coloca rejillas, difusores, compuertas y ventiladores.",
           "Models ducts with elbows, tees, crosses and transitions, and places grilles, diffusers, dampers and fans."),
         T("Siguen el techo (100 mm bajo el forjado, subiendo o bajando con codos). Sitúa los accesorios a la altura de su red e informa de cada unión.",
           "They follow the ceiling (100 mm below the slab, stepping up or down with elbows). Places accessories at the elevation of their run and reports every fitting.")),
        (T("Bandejas", "Cable Trays"),
         T("Modela bandejas de cables y tubos eléctricos con sus codos, tes, cruces y reducciones.",
           "Models cable trays and electrical conduits with their elbows, tees, crosses and reducers."),
         T("Siguen el techo (100 mm bajo el forjado). Para las bandejas y tubos a doble línea se mide el ancho del dibujo. " +
           "Las uniones salen del tipo del proyecto o de la biblioteca de Revit; el informe dice las que falten.",
           "They follow the ceiling (100 mm below the slab). For double-line trays and conduits the width is measured from the drawing. " +
           "Fittings come from the project type or the Revit library; the report lists any that are missing.")),
        (T("Luminarias", "Lighting Fixtures"),
         T("Coloca las luminarias (downlights, puntos de luz, tiras LED, emergencias…) y los interruptores y detectores de presencia del plano.",
           "Places the lighting fixtures (downlights, light points, LED strips, emergency lights…) and the switches and occupancy sensors in the drawing."),
         T("Usa la familia del bloque si está en el proyecto o en la biblioteca; si no, una luminaria genérica de Revit. " +
           "Las de techo, a la cota del falso techo o del forjado.",
           "Uses the block's family if it is in the project or the library; otherwise a generic Revit lighting fixture. " +
           "Ceiling fixtures go at the suspended ceiling or slab elevation.")),
        (T("Equipos y PCI", "Devices & Fire Protection"),
         T("Coloca extintores, BIE, detectores, pulsadores, sirenas, señales, cuadros eléctricos, tomas y otros dispositivos del plano.",
           "Places extinguishers, fire hose reels, detectors, manual call points, sirens, signs, electrical panels, receptacles and other devices in the drawing."),
         T("Usa la familia del bloque si está en el proyecto o en la biblioteca; si no, una genérica de Revit de su clase. Alturas supuestas habituales.",
           "Uses the block's family if it is in the project or the library; otherwise a generic Revit family of its class. Usual assumed heights.")),
    };

    // ── Instalaciones: salas técnicas ──
    public string TechRooms => T("Salas técnicas", "Plant Rooms");
    public string TechRoomsTip => T(
        "Modela una sala técnica desde su CAD vinculado en la vista en planta activa: equipos (depósitos, grupos, cuadros, " +
        "contadores…) con su volumen, y sus tuberías o bandejas. Automático; al final, informe. Ctrl+Z lo deshace.",
        "Models a plant room from its linked CAD in the active floor plan: equipment (tanks, pump sets, panels, meters…) " +
        "with its volume, and its pipes or cable trays. Automatic; a report at the end. Ctrl+Z undoes it.");
    public string TechRoomSteps => T(
        " Abra la planta con el DWG de la sala vinculado (si hay varios, pinche el de la sala) y pulse: cada contorno cerrado " +
        "con un rótulo dentro o al lado (o en una capa de la instalación) se convierte en el equipo que dice el rótulo, con su forma " +
        "(círculo → cilindro, resto → caja) y alto habitual (o el del rótulo «H=…»). Al repetirlo sustituye solo lo que creó este botón. " +
        "Claves y alturas editables en Documentos\\RevitAutomation\\SalasTecnicas. Informe en …\\SalasTecnicas\\output. Ctrl+Z lo deshace.",
        " Open the floor plan with the room's DWG linked (if there are several, pick the room's one) and click: each closed outline " +
        "with a label inside or next to it (or on a layer of the service) becomes the equipment named by the label, with its shape " +
        "(circle → cylinder, otherwise box) and usual height (or the one in an «H=…» label). Re-running replaces only what this button created. " +
        "Keys and heights can be edited in Documents\\RevitAutomation\\SalasTecnicas. Report in …\\SalasTecnicas\\output. Ctrl+Z undoes it.");
    public string RoomWaterMeters => T("1 · Contadores de agua", "1 · Water Meters");
    public string RoomWaterMetersTip => T(
        "Cuarto de contadores de agua: batería de contadores, contadores, armarios y grupo, con sus tuberías (eje a 1,00 m).",
        "Water meter room: meter manifold, meters, cabinets and booster set, with their pipes (axis at 1.00 m).");
    public string RoomElectrical => T("2 · Electricidad", "2 · Electrical");
    public string RoomElectricalTip => T(
        "Cuarto eléctrico: transformador, celdas, CGBT y cuadros, centralización de contadores, SAI, baterías, grupo electrógeno y racks, con sus bandejas (a 2,70 m).",
        "Electrical room: transformer, MV switchgear, main LV switchboard and panels, meter bank, UPS, batteries, generator set and racks, with their cable trays (at 2.70 m).");
    public string RoomFire => T("3 · PCI", "3 · Fire Protection");
    public string RoomFireTip => T(
        "Sala de bombas de PCI: aljibe, grupo de bombeo (principal, jockey, diésel), calderín y cuadro, con sus tuberías (a 2,70 m) bajando a los equipos.",
        "Fire pump room: water storage tank, pump set (main, jockey, diesel), pressure vessel and control panel, with their pipes (at 2.70 m) dropping to the equipment.");
    public string RoomPlumbing => T("4 · Fontanería", "4 · Plumbing");
    public string RoomPlumbingTip => T(
        "Sala de fontanería: depósitos AFS, acumuladores ACS, grupo de presión, vaso de expansión, tratamiento y cuadro, con sus tuberías (a 2,50 m) bajando a los equipos.",
        "Plumbing room: cold water tanks, DHW storage tanks, booster pump set, expansion vessel, water treatment and control panel, with their pipes (at 2.50 m) dropping to the equipment.");

    // ── Instalaciones: fontanería ──
    public string Plumbing => T("Fontanería", "Plumbing");
    public string PlumbingTip => T(
        "Patinillo de fontanería, aislamiento de tuberías según el RITE y llaves de local húmedo.",
        "Plumbing shaft, pipe insulation to the RITE (Spanish building services regulation) and wet room shut-off valves.");
    public string Shaft => T("Patinillo de fontanería", "Plumbing Shaft");
    public string ShaftTip => T(
        "Modela el patinillo vertical de fontanería: las tuberías de agua fría y ACS suben desde los contadores de planta baja " +
        "y en cada planta salen bajo el forjado, en peine, las de sus viviendas. Seleccione el patinillo (habitación o contorno de " +
        "líneas) o dibújelo; todos los valores se editan en el diálogo y se guardan. Muestra la matriz antes de modelar, crea una " +
        "vista 3D y un alzado, y deja el informe y las desviaciones en Documentos\\RevitAutomation\\Patinillo\\output. Ctrl+Z lo deshace entero.",
        "Models the vertical plumbing shaft: the cold water and DHW pipes rise from the ground-floor meters and, on each floor, " +
        "the pipes to its dwellings branch off below the slab side by side. Select the shaft (room or line outline) or draw it; " +
        "every value is edited in the dialog and saved. Shows the matrix before modelling, creates a 3D view and an elevation, " +
        "and saves the report and deviations in Documents\\RevitAutomation\\Patinillo\\output. Ctrl+Z undoes all of it.");
    public string Insulation => T("Aislamiento RITE", "RITE Insulation");
    public string InsulationTip => T(
        "Aísla automáticamente las tuberías seleccionadas (o las que elija con el ratón), con sus piezas y accesorios, según el RITE " +
        "(IT 1.2.4.2.1.2, procedimiento simplificado): identifica por el sistema de Revit el ACS, el agua fría, la calefacción, el " +
        "agua fría de clima y las líneas frigoríficas, calcula el espesor según diámetro, temperatura y conductividad del aislante y lo " +
        "redondea al espesor comercial. Solo pregunta si van por el interior o el exterior del edificio; nunca reduce un aislamiento " +
        "existente y deja informe y desviaciones en Documentos\\RevitAutomation\\Aislamiento\\output. Ctrl+Z lo deshace entero.",
        "Automatically insulates the selected pipes (or the ones you pick), with their fittings and accessories, to the Spanish RITE " +
        "(IT 1.2.4.2.1.2, simplified method): identifies DHW, cold water, heating, chilled water and refrigerant lines from the Revit " +
        "system, works out the thickness from diameter, temperature and insulation conductivity, and rounds it up to a commercial " +
        "thickness. It only asks whether they run inside or outside the building; it never reduces existing insulation, and saves the " +
        "report and deviations in Documents\\RevitAutomation\\Aislamiento\\output. Ctrl+Z undoes all of it.");
    public string WetRoomValves => T("Llaves de local húmedo", "Wet Room Shut-off Valves");
    public string WetRoomValvesTip => T(
        "Coloca las llaves en las marcas del CAD vinculado: elija bloque y capa, familia del modelo, unidades, altura y giro. " +
        "Comprueba la posición del vínculo, omite posiciones ocupadas y genera un informe. Solo colocación, sin conexión hidráulica. Ctrl+Z deshace el lote.",
        "Places the shut-off valves on the marks of the linked CAD: choose block and layer, model family, units, height and rotation. " +
        "Checks the link position, skips occupied positions and writes a report. Placement only, no pipe connection. Ctrl+Z undoes the batch.");

    // ── Etiquetado ──
    public string Tagging => T("Etiquetado", "Tagging");
    public string TaggingTip => T(
        "Etiquetado automático de instalaciones con las etiquetas cargadas en el modelo, sin solapes y con informe de resultados.",
        "Automatic tagging of building services with the tags loaded in the model, without overlaps and with a results report.");
    private string RunSteps => T(
        ": solo tramos rectos de más de 15 cm, con una etiqueta del propio modelo, con su cabeza 20 cm por encima del eje; " +
        "si ahí taparía otra etiqueta o cualquier tubería, conducto o bandeja, se sube lo justo (hasta 100 cm, con directriz) o se pone debajo del eje. " +
        "Si no cabe en ningún sitio, se informa. Al terminar muestra el listado de etiquetados y de desviaciones.",
        ": only straight segments longer than 15 cm, with a tag from the model itself, its head 20 cm above the axis; " +
        "if it would cover another tag or any pipe, duct or cable tray there, it moves up just enough (up to 100 cm, with a leader) or goes below the axis. " +
        "If it fits nowhere, it is reported. At the end it lists what was tagged and the deviations.");
    public string TagPipes => T("1 · Tuberías seleccionadas", "1 · Selected Pipes");
    public string TagPipesTip => T(
        "Etiqueta las tuberías seleccionadas en la vista activa (no codos, tes ni accesorios)",
        "Tags the selected pipes in the active view (not elbows, tees or accessories)") + RunSteps;
    public string TagDucts => T("2 · Conductos seleccionados", "2 · Selected Ducts");
    public string TagDuctsTip => T(
        "Etiqueta los conductos seleccionados en la vista activa (no codos, tes, transiciones ni accesorios)",
        "Tags the selected ducts in the active view (not elbows, tees, transitions or accessories)") + RunSteps;
    public string TagTrays => T("3 · Bandejas seleccionadas", "3 · Selected Cable Trays");
    public string TagTraysTip => T(
        "Etiqueta las bandejas de cables seleccionadas en la vista activa (no curvas, tes, cruces ni reducciones)",
        "Tags the selected cable trays in the active view (not elbows, tees, crosses or reducers)") + RunSteps;
    public string TagFamilies => T("4 · Familias seleccionadas (luminarias, extintores…)", "4 · Selected Families (light fixtures, extinguishers…)");
    public string TagFamiliesTip => T(
        "Etiqueta las familias seleccionadas en la vista activa (luminarias, extintores, equipos, mecanismos…) con las etiquetas del propio modelo, " +
        "eligiendo una por categoría. Cada etiqueta va junto a su símbolo sin taparlo ni pisar otra; si no cabe, se aparta con directriz o se informa.",
        "Tags the selected families in the active view (lighting fixtures, extinguishers, equipment, wiring devices…) with the model's own tags, " +
        "choosing one per category. Each tag goes next to its symbol without covering it or another tag; if it does not fit, it is moved away with a leader or reported.");
    public string TagLuminaires => T("5 · Luminarias seleccionadas", "5 · Selected Lighting Fixtures");
    public string TagLuminairesTip => T(
        "Etiqueta solo las luminarias seleccionadas en la vista activa, una etiqueta por luminaria (las que ya tienen etiqueta se saltan), sin tapar " +
        "ninguna luminaria, etiqueta o texto; si no cabe, se aparta con directriz o se informa. Lo que no es luminaria se descarta solo.",
        "Tags only the selected lighting fixtures in the active view, one tag per fixture (those already tagged are skipped), without covering " +
        "any fixture, tag or text; if it does not fit, it is moved away with a leader or reported. Anything that is not a lighting fixture is skipped.");

    // ── Documentación: planos ──
    public string Sheets => T("Planos", "Sheets");
    public string SheetsTip => T(
        "Genera los planos técnicos del modelo: vistas en planta por nivel y disciplina, colores por sistema, etiquetas, cuadros, " +
        "leyendas y láminas con cajetín. Muestra un resumen antes de crear nada y no modifica los elementos del modelo.",
        "Generates the model's technical drawings: floor plans per level and discipline, colours by system, tags, schedules, " +
        "legends and sheets with a title block. Shows a summary before creating anything and does not modify model elements.");
    public string SheetsSteps => T(
        " Muestra antes un resumen (vistas, láminas, niveles, etiquetas disponibles y datos que faltan). Crea vistas y láminas " +
        "nativas de Revit; al repetirlo sustituye solo lo que generó antes. Al terminar guarda en el Escritorio un PDF combinado con las láminas. " +
        "No modifica los elementos del modelo.",
        " First shows a summary (views, sheets, levels, available tags and missing data). Creates native Revit views and sheets; " +
        "re-running replaces only what it generated before. At the end it saves a combined PDF of the sheets to the Desktop. " +
        "Does not modify model elements.");
    public string SheetsPlumbing => T("Fontanería (agua y saneamiento)", "Plumbing (Water and Drainage)");
    public string SheetsPlumbingTip => T(
        "Planos de fontanería por nivel: agua fría y ACS, saneamiento y evacuación, con aparatos sanitarios y equipos.",
        "Plumbing drawings per level: cold water and DHW, sanitary and drainage, with plumbing fixtures and equipment.");
    public string SheetsHvac => T("Climatización", "HVAC");
    public string SheetsHvacTip => T(
        "Planos de climatización por nivel: conductos de impulsión, retorno y extracción, difusores, tuberías de clima y equipos.",
        "HVAC drawings per level: supply, return and exhaust ducts, diffusers, HVAC piping and equipment.");
    public string SheetsElectrical => T("Electricidad", "Electrical");
    public string SheetsElectricalTip => T(
        "Planos eléctricos por nivel: bandejas, tubos, cuadros, tomas y dispositivos, con cuadros de equipos y circuitos.",
        "Electrical drawings per level: cable trays, conduits, panels, receptacles and devices, with equipment and circuit schedules.");
    public string SheetsLighting => T("Iluminación", "Lighting");
    public string SheetsLightingTip => T(
        "Planos de iluminación por nivel: luminarias y mandos, con cuadro de tipos de luminaria.",
        "Lighting drawings per level: lighting fixtures and controls, with a lighting fixture type schedule.");
    public string SheetsGeneric => T("Familias genéricas y PCI", "Generic Families and Fire Protection");
    public string SheetsGenericTip => T(
        "Planos de modelos genéricos y de protección contra incendios (rociadores, extintores, BIE, alarma y sus tuberías).",
        "Drawings of generic models and fire protection (sprinklers, extinguishers, fire hose reels, alarm and their pipes).");
    public string SheetsAll => T("Conjunto completo", "Complete Set");
    public string SheetsAllTip => T(
        "Primero elija qué generar (todas las disciplinas o una) y cómo se ven las vistas (estilo visual, detalle, 3D).",
        "First choose what to generate (all disciplines or one) and how the views look (visual style, detail level, 3D).");

    // ── Documentación: exportar ──
    public string Export => T("Exportar", "Export");
    public string ExportTip => T(
        "Exporta láminas y vistas a PDF combinado o a CAD (DWG, DXF o DGN).",
        "Exports sheets and views to a combined PDF or to CAD (DWG, DXF or DGN).");
    public string ExportPdf => T("Exportar PDF", "Export PDF");
    public string ExportPdfTip => T(
        "Exporta conjuntos o vistas seleccionadas a un PDF combinado.",
        "Exports sets or selected views to a combined PDF.");
    public string ExportCad => T("Exportar CAD", "Export CAD");
    public string ExportCadTip => T(
        "Exporta planos y vistas a DWG, DXF o DGN con selección de formato y configuración.",
        "Exports sheets and views to DWG, DXF or DGN, choosing the format and export setup.");

    // ── Región ──
    public string Region => T("Región", "Region");
    public string RegionMenuTip => T(
        "Regiones rellenadas calcadas de las zonas de colores del CAD vinculado (sectorización).",
        "Filled regions traced from the coloured zones of the linked CAD (fire compartmentation).");
    public string RegionButton => T("Región de sectorización", "Fire Compartment Regions");
    public string RegionButtonTip => T(
        "Calca en la vista en planta activa las zonas del CAD vinculado: cada polilínea cerrada se convierte en una región rellenada " +
        "con el color de su capa, y cada capa en un tipo «REG - <capa>». Automático: usa el CAD seleccionado o el único de la vista; si hay varios, " +
        "pide que lo pinche. Al terminar muestra un informe por capa. Al repetirlo sustituye solo las regiones que creó. Ctrl+Z lo deshace.",
        "Traces the zones of the linked CAD in the active floor plan: each closed polyline becomes a filled region with the colour of its layer, " +
        "and each layer a type «REG - <layer>». Automatic: uses the selected CAD or the only one in the view; if there are several, it asks you " +
        "to pick one. At the end it shows a report per layer. Re-running replaces only the regions it created. Ctrl+Z undoes it.");

    // ── Error al crear la cinta ──
    public string StartupError(string tab, string detail) => T(
        $"No se pudo crear la pestaña «{tab}» en la cinta.\n\n" +
        "Cómo corregirlo: cierre Revit, vuelva a ejecutar Instalar_RevitAutomation.exe y abra Revit de nuevo.\n\nDetalle: " + detail,
        $"The «{tab}» ribbon tab could not be created.\n\n" +
        "How to fix it: close Revit, run Instalar_RevitAutomation.exe again and reopen Revit.\n\nDetails: " + detail);
}
