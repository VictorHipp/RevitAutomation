using ACadSharp;
using ACadSharp.Entities;
using ACadSharp.IO;
using ACadSharp.Tables;
using ACadSharp.XData;
using CadMepRevit.Core;
using CSMath;

/// <summary>
/// Plano sintético de luminarias COMO BLOQUES, con lo que suele haber en un plano de alumbrado de oficina u hotel: giros,
/// escala, bloques en simetría (escala X negativa y normal invertida), emergencias y apliques de pared, un interruptor,
/// un bloque DINÁMICO estirado (AutoCAD lo guarda como «*U…» enlazado a su bloque original) y habitaciones tipo (bloques
/// de habitación con sus luminarias dentro, insertados varias veces). Escribe «luminarias_dificiles.dxf» (copia en
/// ejemplos/luminarias para probarlo dentro de Revit con el botón Luminarias). Coordenadas en mm.
/// </summary>
public static class LuminaireCaseTests
{
    private const string Lum = "E-ILUMINACION";

    public static string Write(string folder)
    {
        Directory.CreateDirectory(folder);
        var doc = new CadDocument();
        doc.Header.InsUnits = ACadSharp.Types.Units.UnitsType.Millimeters;
        var lum = new Layer(Lum); var walls = new Layer("A-MUROS");
        doc.Layers.Add(lum); doc.Layers.Add(walls);
        BlockRecord Block(string name, params Entity[] entities)
        {
            var b = new BlockRecord(name);
            foreach (var e in entities) b.Entities.Add(e);
            doc.BlockRecords.Add(b);
            return b;
        }
        static LwPolyline Rect(double x1, double y1, double x2, double y2)
        {
            var p = new LwPolyline { IsClosed = true };
            foreach (var (x, y) in new[] { (x1, y1), (x2, y1), (x2, y2), (x1, y2) }) p.Vertices.Add(new LwPolyline.Vertex(new XY(x, y)));
            return p;
        }
        static Line Seg(double x1, double y1, double x2, double y2) => new(new XYZ(x1, y1, 0), new XYZ(x2, y2, 0));
        Insert Put(BlockRecord b, double x, double y, double rotDeg = 0, double sx = 1, Layer? layer = null)
        {
            var i = new Insert(b) { InsertPoint = new XYZ(x, y, 0), Rotation = rotDeg * Math.PI / 180, XScale = sx, Layer = layer ?? lum };
            doc.Entities.Add(i);
            return i;
        }

        var panel = Block("LUM_PANEL_600", Rect(-300, -300, 300, 300), Seg(-300, -300, 300, 300), Seg(-300, 300, 300, -300));
        var linear = Block("LUM_LINEAL_1200", Rect(-600, -50, 600, 50));
        var down = Block("DOWNLIGHT_D200", new Circle { Center = new XYZ(0, 0, 0), Radius = 100 });
        var emergency = Block("EMERGENCIA_300", Rect(0, 0, 300, 120));               // inserción en una esquina (pared)
        var sconce = Block("APLIQUE_PARED", Rect(-150, 0, 150, 100));                // inserción en la cara de la pared
        var sw = Block("INTERRUPTOR", new Circle { Center = new XYZ(0, 0, 0), Radius = 40 }, Seg(0, 0, 80, 80));

        // 1-2) Panel 600 sin girar y girado 30°.
        Put(panel, 0, 0); Put(panel, 4000, 0, 30);
        // 3) Lineal 1200 con escala 1,5 (1800 mm), girada 90°.
        Put(linear, 8000, 0, 90, 1.5);
        // 4) Lineal en SIMETRÍA (escala X negativa).
        Put(linear, 12000, 0, 0, -1);
        // 5) Downlight. 6) Emergencia girada 180°.
        Put(down, 16000, 0); Put(emergency, 20000, 0, 180);
        // 7) Aplique en simetría por NORMAL INVERTIDA (0,0,-1): el punto de inserción va en el sistema del objeto (OCS),
        //    donde X = -X del mundo. En el mundo está en (24000, 0).
        doc.Entities.Add(new Insert(sconce) { InsertPoint = new XYZ(-24000, 0, 0), Normal = new XYZ(0, 0, -1), Layer = lum });
        // 8) Interruptor (mando de alumbrado).
        Put(sw, 28000, 0);
        // 9) Bloque DINÁMICO estirado: AutoCAD inserta una copia anónima «*U23» enlazada a su original por la XData
        //    «AcDbBlockRepBTag» (un entero 1 y el identificador del bloque original).
        var dynamic = Block("LUM_LINEAL_DIN", Rect(-600, -50, 600, 50));
        var stretched = Block("*U23", Rect(-900, -50, 900, 50));
        if (!doc.AppIds.Contains(AppId.BlockRepBTag)) doc.AppIds.Add(new AppId(AppId.BlockRepBTag));
        stretched.ExtendedData.Add(doc.AppIds[AppId.BlockRepBTag], new ExtendedDataRecord[]
        {
            ExtendedDataRecord.Create(GroupCodeValueType.Int16, (short)1),
            ExtendedDataRecord.Create(GroupCodeValueType.Handle, dynamic.Handle)
        });
        Put(stretched, 32000, 0);
        // 10) Habitaciones tipo: «HAB TIPO A» (2 paneles y sus muros) insertada dos veces (la segunda girada 90°) y
        //     «HAB TIPO B» (1 downlight) una vez. Son zonas de ESTA planta: van todas, no se pregunta «qué planta».
        var roomA = Block("HAB TIPO A", new Insert(panel) { InsertPoint = new XYZ(1000, 1000, 0), Layer = lum },
            new Insert(panel) { InsertPoint = new XYZ(3000, 1000, 0), Layer = lum },
            new Line(new XYZ(0, 0, 0), new XYZ(4000, 0, 0)) { Layer = walls }, new Line(new XYZ(0, 2000, 0), new XYZ(4000, 2000, 0)) { Layer = walls });
        var roomB = Block("HAB TIPO B", new Insert(down) { InsertPoint = new XYZ(1000, 1000, 0), Layer = lum },
            new Line(new XYZ(0, 0, 0), new XYZ(2000, 0, 0)) { Layer = walls });
        Put(roomA, 0, 8000, layer: walls); Put(roomA, 10000, 8000, 90, layer: walls); Put(roomB, 14000, 8000, layer: walls);

        string path = Path.Combine(folder, "luminarias_dificiles.dxf");
        DxfWriter.Write(path, doc, false);
        return path;
    }

    /// <summary>Dos plantas enteras metidas en bloques (30 m), cada una insertada una vez: aquí SÍ se elige una por nivel.</summary>
    public static string WriteFloors(string folder)
    {
        Directory.CreateDirectory(folder);
        var doc = new CadDocument();
        doc.Header.InsUnits = ACadSharp.Types.Units.UnitsType.Millimeters;
        var lum = new Layer(Lum); var walls = new Layer("A-MUROS");
        doc.Layers.Add(lum); doc.Layers.Add(walls);
        var down = new BlockRecord("DOWNLIGHT_D200");
        down.Entities.Add(new Circle { Center = new XYZ(0, 0, 0), Radius = 100 });
        doc.BlockRecords.Add(down);
        foreach (var (name, x, lights) in new[] { ("PLANTA BAJA", 0.0, 3), ("PLANTA PRIMERA", 40000.0, 2) })
        {
            var floor = new BlockRecord(name);
            floor.Entities.Add(new Line(new XYZ(0, 0, 0), new XYZ(30000, 0, 0)) { Layer = walls });
            floor.Entities.Add(new Line(new XYZ(0, 20000, 0), new XYZ(30000, 20000, 0)) { Layer = walls });
            for (int i = 0; i < lights; i++) floor.Entities.Add(new Insert(down) { InsertPoint = new XYZ(5000 + 5000 * i, 10000, 0), Layer = lum });
            doc.BlockRecords.Add(floor);
            doc.Entities.Add(new Insert(floor) { InsertPoint = new XYZ(x, 0, 0), Layer = walls });
        }
        string path = Path.Combine(folder, "luminarias_plantas.dxf");
        DxfWriter.Write(path, doc, false);
        return path;
    }

    public static void Run(Action<bool, string> check, string folder)
    {
        Console.WriteLine("2x) Luminarias difíciles (plano sintético luminarias_dificiles.dxf, bloques)");
        var drawing = CadReader.Read(Write(folder));
        CadBlockRef? At(double x, double y) => drawing.Blocks.Where(b => b.EntityIndex >= 0)
            .FirstOrDefault(b => Math.Abs(b.Position.X - x) < 1 && Math.Abs(b.Position.Y - y) < 1);
        static double Deg(double rad) { double d = rad * 180 / Math.PI % 360; return d < 0 ? d + 360 : d; }
        static bool Near(double a, double b, double tol = 1) => Math.Abs(a - b) <= tol;
        // El giro de una luminaria simétrica vale igual con media vuelta: se compara módulo 180°.
        static bool SameLine(double rad, double wantDeg) { double d = (Deg(rad) - wantDeg) % 180; if (d < 0) d += 180; return d < 0.5 || d > 179.5; }
        string Show(CadBlockRef? b) => b is null ? "(no está)" :
            $"'{b.BlockName}' en ({b.Position.X:0}, {b.Position.Y:0}), giro {Deg(b.RotationRadians):0.#}°, simetría {b.Mirrored}, " +
            (b.Footprint is { } f ? $"huella {f.SizeX:0}x{f.SizeY:0} centro ({f.CenterX:0}, {f.CenterY:0}) a {Deg(f.AngleRad):0.#}°" : "sin huella");

        var panel = At(0, 0);
        check(panel is { BlockName: "LUM_PANEL_600", Role: BlockRole.Luminaria } && panel.Footprint is { } pf &&
              Near(pf.SizeX, 600) && Near(pf.SizeY, 600) && Near(pf.CenterX, 0) && Near(pf.CenterY, 0),
            "Luminarias: panel 600 en su sitio, con su huella → " + Show(panel));
        var turned = At(4000, 0);
        check(turned is not null && SameLine(turned.RotationRadians, 30) && turned.Footprint is { } tf &&
              Near(tf.SizeX, 600) && Near(tf.SizeY, 600) && (SameLine(tf.AngleRad, 30) || SameLine(tf.AngleRad, 120)),
            "Luminarias: panel girado 30° → " + Show(turned));
        var scaled = At(8000, 0);
        check(scaled is { Mirrored: false } && SameLine(scaled.RotationRadians, 90) && scaled.Footprint is { } sf &&
              Near(Math.Max(sf.SizeX, sf.SizeY), 1800) && Near(Math.Min(sf.SizeX, sf.SizeY), 100) && Near(sf.CenterX, 8000) && Near(sf.CenterY, 0),
            "Luminarias: lineal con escala 1,5 girada 90° (1800 mm a lo largo de Y) → " + Show(scaled));
        var mirrored = At(12000, 0);
        check(mirrored is { Mirrored: true, BlockName: "LUM_LINEAL_1200" } && SameLine(mirrored.RotationRadians, 0) && mirrored.Footprint is { } mf &&
              Near(Math.Max(mf.SizeX, mf.SizeY), 1200) && Near(mf.CenterX, 12000) && Near(mf.CenterY, 0),
            "Luminarias: lineal en simetría (escala X negativa) en su sitio y sin girar → " + Show(mirrored));
        var emergency = At(20000, 0);
        check(emergency is { Role: BlockRole.Luminaria } && SameLine(emergency.RotationRadians, 180) && emergency.Footprint is { } ef &&
              Near(ef.CenterX, 19850) && Near(ef.CenterY, -60),
            "Luminarias: emergencia girada 180° con la huella al otro lado de la inserción → " + Show(emergency));
        var sconce = At(24000, 0);
        check(sconce is { Mirrored: true, Role: BlockRole.Luminaria } && sconce.Footprint is { } af &&
              Near(af.CenterX, 24000) && Near(af.CenterY, 50) && SameLine(sconce.RotationRadians, 0),
            "Luminarias: aplique con la normal invertida (0,0,-1): punto de inserción pasado a coordenadas generales → " +
            Show(sconce) + (At(-24000, 0) is { } wrong ? $" (leído en ({wrong.Position.X:0}, {wrong.Position.Y:0}))" : ""));
        var sw = At(28000, 0);
        check(sw is { Role: BlockRole.MandoIluminacion } && sw.Footprint is { } wf && Math.Min(wf.SizeX, wf.SizeY) >= 79,
            "Luminarias: interruptor como mando de alumbrado, con su huella (círculo y palanca, no una raya) → " + Show(sw));
        var downlight = At(16000, 0);
        check(downlight is { Role: BlockRole.Luminaria } && downlight.Footprint is { } dlf && Near(dlf.SizeX, 200) && Near(dlf.SizeY, 200) &&
              Near(dlf.CenterX, 16000) && Near(dlf.CenterY, 0), "Luminarias: downlight Ø200 con huella 200x200 → " + Show(downlight));
        var dynamic = At(32000, 0);
        check(dynamic is { BlockName: "LUM_LINEAL_DIN", SourceBlockName: "*U23", Role: BlockRole.Luminaria } && dynamic.Footprint is { } df &&
              Near(Math.Max(df.SizeX, df.SizeY), 1800),
            "Luminarias: bloque dinámico estirado («*U23») reconocido por el nombre de su bloque original → " + Show(dynamic));

        // Habitaciones tipo: sus luminarias, en cada inserción y en su sitio (también la girada).
        double k = DrawingUnits.ToMillimeters(drawing.HeaderUnit ?? DrawingUnit.Milimetros);
        var fixtures = LooseFixtures.Find(drawing, k);
        var inRooms = fixtures.Where(f => f.Group.Length > 0).ToList();
        bool Has(double x, double y) => inRooms.Any(f => Near(f.CenterX, x) && Near(f.CenterY, y));
        check(inRooms.Count == 5 && Has(1000, 9000) && Has(3000, 9000) && Has(9000, 9000) && Has(9000, 11000) && Has(15000, 9000),
            $"Luminarias: habitaciones tipo, 5 luminarias en su sitio (2 + 2 girada + 1) → {inRooms.Count}: " +
            string.Join(", ", inRooms.Select(f => $"{f.Name} ({f.CenterX:0}, {f.CenterY:0}) en '{f.Group}'")));
        var groups = LooseFixtures.ClassifyGroups(drawing, fixtures, k);
        check(groups.Count == 2 && groups.All(g => !g.IsFloor),
            "Luminarias: las habitaciones tipo no se toman por plantas (no se pregunta cuál) → " +
            string.Join("; ", groups.Select(g => $"'{g.Name}' {(g.IsFloor ? "planta" : "zona")} ({g.Reason})")));
        var asked = Unrecognized.Blocks(drawing, k);
        check(!asked.Any(b => b.Block.StartsWith("HAB", StringComparison.Ordinal)),
            "Luminarias: no se pregunta «¿Qué es esto?» por los bloques de habitación (sus luminarias se colocan una a una) → " +
            (asked.Count == 0 ? "no se pregunta nada" : string.Join(", ", asked.Select(b => b.Block))));
        var kept = LooseFixtures.Keep(fixtures, groups, LooseFixtures.FloorForLevel(groups, "Planta baja"));
        check(kept.Count(f => f.Group.Length > 0) == 5 && !groups.Any(g => g.IsFloor),
            $"Luminarias: se colocan las 5 de las habitaciones tipo ({kept.Count(f => f.Group.Length > 0)})");

        // Plantas enteras en bloques: se elige la del nivel (y solo esa).
        var floors = CadReader.Read(WriteFloors(folder));
        var ff = LooseFixtures.Find(floors, 1);
        var fg = LooseFixtures.ClassifyGroups(floors, ff, 1);
        check(fg.Count == 2 && fg.All(g => g.IsFloor), "Luminarias: dos plantas enteras en bloques se reconocen como plantas → " +
            string.Join("; ", fg.Select(g => $"'{g.Name}' {(g.IsFloor ? "planta" : "zona")} ({g.Reason})")));
        string? chosen = LooseFixtures.FloorForLevel(fg, "PLANTA PRIMERA");
        var first = LooseFixtures.Keep(ff, fg, chosen);
        check(chosen == "PLANTA PRIMERA" && first.Count == 2, $"Luminarias: en el nivel «PLANTA PRIMERA» solo las de esa planta ({first.Count}, '{chosen}')");
        check(LooseFixtures.FloorForLevel(fg, "Nivel 1") is null && LooseFixtures.Keep(ff, fg, null).Count == 5,
            "Luminarias: con un nivel que no dice qué planta es, se pregunta (y «todas» las deja todas)");
    }
}
