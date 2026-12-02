using RevitAutomation.Addin.Commands.PipeTagging;

// Pure-logic checks for "Etiquetar tuberías seleccionadas". No Revit API: Revit behaviour still needs a manual test.
internal static class Program
{
    private static int _pass, _fail;

    private static void Check(bool condition, string name)
    {
        if (condition) { _pass++; Console.WriteLine("PASS: " + name); }
        else { _fail++; Console.WriteLine("FAIL: " + name); }
    }

    // A tag box 1.0 x 0.25 ft whose centre sits 0.2 ft above its head (like a label written above the pipe).
    private static PipeTagRequest Request(string key, double x0, double y0, double x1, double y1, double w = 1.0, double h = 0.25, double above = 0.2)
    {
        var mid = new TagPoint((x0 + x1) / 2, (y0 + y1) / 2);
        var centre = mid + new TagPoint(0, above);
        return new PipeTagRequest
        {
            Key = key,
            Start = new TagPoint(x0, y0),
            End = new TagPoint(x1, y1),
            MeasuredHead = mid,
            MeasuredBox = new TagBox(centre.X - w / 2, centre.Y - h / 2, centre.X + w / 2, centre.Y + h / 2)
        };
    }

    private static bool NoOverlap(IReadOnlyList<PipeTagPlacement> placed, IReadOnlyList<TagBox> obstacles, double gap)
    {
        for (int i = 0; i < placed.Count; i++)
        {
            foreach (var o in obstacles) if (placed[i].Box.Overlaps(o, gap * 0.999)) return false;
            for (int j = i + 1; j < placed.Count; j++)
                if (placed[i].Box.Overlaps(placed[j].Box, gap * 0.999)) return false;
        }
        return true;
    }

    // A luminaire symbol 0.6 x 0.6 ft centred at (x, y) and its tag (1.0 x 0.25) first created on top of it.
    private static FamilyTagRequest Fixture(string key, double x, double y, double w = 1.0, double h = 0.25)
    {
        var centre = new TagPoint(x, y);
        return new FamilyTagRequest
        {
            Key = key,
            Target = new TagBox(x - 0.3, y - 0.3, x + 0.3, y + 0.3),
            Anchor = centre,
            MeasuredHead = centre,
            MeasuredBox = new TagBox(x - w / 2, y - h / 2, x + w / 2, y + h / 2)
        };
    }

    private static bool SamePlacements(IReadOnlyList<PipeTagPlacement> a, IReadOnlyList<PipeTagPlacement> b)
        => a.Count == b.Count && a.Zip(b).All(pair =>
            pair.First.Key == pair.Second.Key && pair.First.Head == pair.Second.Head && pair.First.Box == pair.Second.Box
            && pair.First.Kind == pair.Second.Kind && pair.First.LeaderEnd == pair.Second.LeaderEnd
            && pair.First.PipeParameter == pair.Second.PipeParameter && pair.First.Target == pair.Second.Target
            && pair.First.AxisOffset == pair.Second.AxisOffset);

    private static void SpatialChecks(double gap)
    {
        var random = new Random(46381);
        bool pipesAgree = true, familiesAgree = true, conflictsAgree = true;
        for (int scene = 0; scene < 16; scene++)
        {
            double Coordinate() => random.NextDouble() * 60 - 30;
            var obstacles = Enumerable.Range(0, 50).Select(_ =>
            {
                double x = Coordinate(), y = Coordinate();
                return new TagBox(x, y, x + random.NextDouble() * 3, y + random.NextDouble());
            }).ToList();
            // Overflow buckets and cell boundaries, including geometry too large for the grid.
            obstacles.Add(new TagBox(-10000, -10000, 10000, -9999));
            obstacles.Add(new TagBox(-4, -4, 0, 0));
            obstacles.Add(new TagBox(double.NaN, 0, 1, 1));
            var runs = Enumerable.Range(0, 30).Select(_ => new RunSegment(
                new TagPoint(Coordinate(), Coordinate()), new TagPoint(Coordinate(), Coordinate()), 0.05)).ToList();
            runs.Add(new RunSegment(new TagPoint(-10000, -100), new TagPoint(10000, -100), 0.2));
            var requests = Enumerable.Range(0, 20).Select(i => Request(i.ToString(), Coordinate(), Coordinate(), Coordinate(), Coordinate())).ToList();
            var expected = new List<PipeTagPlacement>();
            var missing = new List<string>();
            foreach (var request in requests.OrderByDescending(r => r.ProjectedLength).ThenBy(r => r.Key, StringComparer.Ordinal))
            {
                var placement = PipeTagLayout.Place(request, obstacles, expected, gap, null, runs);
                if (placement is null) missing.Add(request.Key); else expected.Add(placement);
            }
            var actual = PipeTagLayout.PlaceAll(requests, obstacles, gap, null, runs);
            pipesAgree &= SamePlacements(expected, actual.Placed) && missing.SequenceEqual(actual.Unplaced);

            var fixtures = Enumerable.Range(0, 20).Select(i => Fixture(i.ToString(), Coordinate(), Coordinate())).ToList();
            var familyObstacles = obstacles.Concat(fixtures.Select(f => f.Target)).ToList();
            expected.Clear(); missing.Clear();
            foreach (var request in fixtures.OrderByDescending(r => Math.Round(r.Target.Center.Y, 3))
                .ThenBy(r => r.Target.Center.X).ThenBy(r => r.Key, StringComparer.Ordinal))
            {
                var placement = FamilyTagLayout.Place(request, familyObstacles, expected, gap, null);
                if (placement is null) missing.Add(request.Key); else expected.Add(placement);
            }
            var families = FamilyTagLayout.PlaceAll(fixtures, familyObstacles, gap, null);
            familiesAgree &= SamePlacements(expected, families.Placed) && missing.SequenceEqual(families.Unplaced);

            // Final checking also indexes leaders, and only accepted predecessors may block later tags.
            var measured = families.Placed.Concat(actual.Placed).ToList();
            measured.Add(new PipeTagPlacement { Key = "long-leader", Box = new TagBox(-100, 20, -99, 21), LeaderEnd = new TagPoint(100, -20) });
            var kept = new List<PipeTagPlacement>();
            missing.Clear();
            foreach (var placement in measured)
                if (PipeTagLayout.IsFree(placement, familyObstacles, kept, gap * 0.9, null, runs)) kept.Add(placement);
                else missing.Add(placement.Key);
            conflictsAgree &= missing.SequenceEqual(PipeTagLayout.Conflicts(measured, familyObstacles, gap, runs));
        }
        Check(pipesAgree, "indexed pipe layout matches linear checks exactly (seeded scenes)");
        Check(familiesAgree, "indexed family layout matches linear checks exactly (seeded scenes)");
        Check(conflictsAgree, "indexed final conflict checks match linear checks and predecessor order");
    }

    private static void FamilyChecks(double gap)
    {
        // --- Rules.
        Check(FamilyTagRules.ExclusionReason(FamilyTagElementKind.FamilyInstance, false, true, true) is null, "family: luminaire with a tag type is tagged");
        Check(FamilyTagRules.ExclusionReason(FamilyTagElementKind.LinearRun, false, true, true)!.Contains("botones 1, 2 o 3"), "family: pipes/ducts/trays sent to buttons 1-3");
        Check(FamilyTagRules.ExclusionReason(FamilyTagElementKind.RunFitting, false, true, true) is not null, "family: network fittings excluded");
        Check(FamilyTagRules.ExclusionReason(FamilyTagElementKind.NotLoadableFamily, false, true, true)!.Contains("muro"), "family: walls and system elements excluded");
        Check(FamilyTagRules.ExclusionReason(FamilyTagElementKind.FamilyInstance, true, true, true)!.Contains("Ya tiene"), "family: already tagged not duplicated");
        Check(FamilyTagRules.ExclusionReason(FamilyTagElementKind.FamilyInstance, false, false, true)!.Contains("No hay ninguna etiqueta"), "family: no tag for its category reported");
        Check(FamilyTagRules.ExclusionReason(FamilyTagElementKind.FamilyInstance, false, true, false) is not null, "family: no visible symbol reported");

        // --- Free space: beside the symbol, above and centred, never covering it.
        var f = Fixture("A", 0, 0);
        var obstacles = new List<TagBox> { f.Target };
        var p = FamilyTagLayout.Place(f, obstacles, new List<PipeTagPlacement>(), gap, null)!;
        Check(p.Kind == PipeTagPlacementKind.Beside && p.LeaderEnd is null, "family: free space -> beside, no leader");
        Check(p.Box.MinY > f.Target.MaxY && Math.Abs(p.Box.Center.X) < 1e-9, "family: first choice is above and centred");
        Check(!p.Box.Overlaps(f.Target, gap), "family: tag never covers its own symbol");
        Check((p.Head - f.MeasuredHead) == (p.Box.Center - f.MeasuredBox.Center), "family: head moves with the box (family offset kept)");

        // Above occupied -> right side.
        var above = new TagBox(-2, 0.35, 2, 1.5);
        p = FamilyTagLayout.Place(f, new List<TagBox> { f.Target, above }, new List<PipeTagPlacement>(), gap, null)!;
        Check(p.Kind == PipeTagPlacementKind.Beside && p.Box.MinX > f.Target.MaxX, "family: above occupied -> to the right");

        // Closed ring of texts around the element: any leader would cross it -> not placed, reported.
        var ring = new List<TagBox> { f.Target, new(-3, 0.32, 3, 3), new(-3, -3, 3, -0.32), new(0.32, -3, 3, 3), new(-3, -3, -0.32, 3) };
        Check(FamilyTagLayout.Place(f, ring, new List<PipeTagPlacement>(), gap, null) is null, "family: element enclosed by texts -> reported, nothing crossed");

        // An equipment box around the symbol, 3,7 mm wide on every side: no room beside -> leader across the equipment.
        var around = new List<TagBox> { new(-0.9, -0.9, 0.9, 0.9) };
        p = FamilyTagLayout.Place(f, obstacles, new List<PipeTagPlacement>(), gap, null, null, around);
        Check(p is not null && p.Kind == PipeTagPlacementKind.OffsetWithLeader && p.LeaderEnd == f.Anchor && p.EdgeGapMm == 5, "family: no room within 3 mm -> 5 mm away with a leader across the equipment");
        Check(p is not null && !p.Box.Overlaps(around[0], gap) && PipeTagLayout.Conflicts(new[] { p }, obstacles, gap, null, around).Count == 0, "family: the text never covers the equipment; the leader may cross it");
        // A pipe passing just above the symbol: the text goes elsewhere, never on the pipe.
        var pipeAbove = new List<RunSegment> { new(new TagPoint(-5, 0.6), new TagPoint(5, 0.6), 0.05) };
        p = FamilyTagLayout.Place(f, obstacles, new List<PipeTagPlacement>(), gap, null, pipeAbove);
        Check(p is not null && p.Kind == PipeTagPlacementKind.Beside && !PipeTagLayout.CoversRun(p.Box, pipeAbove, gap), "family: a pipe just above -> beside on another side, never on the pipe");

        // Another luminaire right next to it: a leader must not cross its symbol.
        var other = Fixture("B", 0, 1.0);
        var withOther = new List<TagBox> { f.Target, other.Target };
        p = FamilyTagLayout.Place(f, withOther, new List<PipeTagPlacement>(), gap, null)!;
        Check(!p.Box.Overlaps(other.Target, gap) && (PipeTagLayout.Leader(p) is not { } l2 || !other.Target.IntersectsSegment(l2.From, l2.To, 0)), "family: tag and leader never cover a neighbouring element");

        // --- Stress: dense ceiling grid of luminaires plus existing texts.
        var rnd = new Random(7);
        var fixtures = new List<FamilyTagRequest>();
        for (int i = 0; i < 12; i++)
            for (int j = 0; j < 12; j++)
                fixtures.Add(Fixture($"L{i}-{j}", i * 2.4 + rnd.NextDouble() * 0.2, j * 1.8 + rnd.NextDouble() * 0.2, 0.9 + rnd.NextDouble() * 0.5, 0.22));
        var all = fixtures.Select(x => x.Target).ToList();
        all.AddRange(Enumerable.Range(0, 15).Select(_ => { double x = rnd.NextDouble() * 26, y = rnd.NextDouble() * 20; return new TagBox(x, y, x + 1.1, y + 0.3); }));
        var (placed, unplaced) = FamilyTagLayout.PlaceAll(fixtures, all, gap, null);
        Check(placed.Count + unplaced.Count == fixtures.Count, "family stress: every element placed once or reported");
        Check(NoOverlap(placed, all, gap), $"family stress: no tag covers a tag, text or symbol ({placed.Count} placed, {unplaced.Count} reported)");
        bool leadersOk = placed.All(a => PipeTagLayout.Leader(a) is not { } ld
            || (all.Where(o => o != a.Target).All(o => !o.IntersectsSegment(ld.From, ld.To, 0)) && placed.All(o => ReferenceEquals(o, a) || !o.Box.IntersectsSegment(ld.From, ld.To, 0))));
        Check(leadersOk, "family stress: leaders only enter their own element");
        Check(PipeTagLayout.Conflicts(placed, all, gap).Count == 0, "family stress: final verification accepts the layout (own symbol allowed for the leader)");
        Check(placed.Count(x => x.Kind == PipeTagPlacementKind.Beside) >= placed.Count * 0.8, "family stress: most tags sit beside their symbol without leader");
    }

    // --- One tag per run: aligned pieces of the same type and size form one run (plans converted from CAD are cut in pieces).
    private static void RunChecks()
    {
        var n = MepTagNouns.Pipe;
        Check(PipeTagRuns.SameLine((0, 0, 0), (1, 0, 0), (1.02, 0.01, 0), (3, 0.01, 0)), "runs: piece in line 3 mm off the axis is the same run");
        Check(!PipeTagRuns.SameLine((0, 0, 0), (1, 0, 0), (1, 0, 0), (1, 2, 0)), "runs: a piece at 90 deg (after an elbow) is another run");
        Check(!PipeTagRuns.SameLine((0, 0, 0), (1, 0, 0), (1, 0.5, 0), (3, 0.5, 0)), "runs: a parallel pipe 15 cm away is another run");
        Check(!PipeTagRuns.SameLine((0, 0, 0), (1, 0, 0), (1, 0, 0), (3, 0, 0.3)), "runs: a piece that rises (slope) is another run");

        // Ten pieces of 20 cm in a line (a CAD run cut in pieces), all selected → one tag, on one piece.
        var pieces = Enumerable.Range(0, 10).Select(i => new RunPiece("p" + i, 0.20 + (i == 6 ? 0.01 : 0), 0.7, true, false)).ToList();
        var links = Enumerable.Range(0, 9).Select(i => ("p" + i, "p" + (i + 1))).ToList();
        var runs = PipeTagRuns.Decide(pieces, links, n);
        Check(runs.Count == 1 && runs[0].Chosen?.Key == "p6" && Math.Abs(runs[0].LengthMetres - 2.01) < 1e-9,
            "runs: 10 pieces in line → 1 run, 1 tag on its longest piece, length of the whole run");

        // Pieces of 10 cm: each is too short, the run (40 cm) is not.
        var shortPieces = Enumerable.Range(0, 4).Select(i => new RunPiece("s" + i, 0.10, 0.3, true, false)).ToList();
        var shortRuns = PipeTagRuns.Decide(shortPieces, new[] { ("s0", "s1"), ("s1", "s2"), ("s2", "s3") }, n);
        Check(shortRuns.Count == 1 && shortRuns[0].Chosen is not null, "runs: the 15 cm minimum applies to the run, not to each piece");

        // Already tagged on another (even unselected) piece of the run → not duplicated.
        var tagged = new List<RunPiece> { new("a", 1, 3, true, false), new("b", 1, 3, false, true) };
        var taggedRuns = PipeTagRuns.Decide(tagged, new[] { ("a", "b") }, n);
        Check(taggedRuns.Count == 1 && taggedRuns[0].Chosen is null && taggedRuns[0].Reason!.Contains("otra de sus piezas"),
            "runs: run already tagged on another piece → no second tag, explained");

        // Two separate runs (not linked) → two tags; a run with only unselected pieces is ignored.
        var two = new List<RunPiece> { new("x", 2, 6, true, false), new("y", 3, 9, true, false), new("z", 3, 9, false, false) };
        var twoRuns = PipeTagRuns.Decide(two, Array.Empty<(string, string)>(), n);
        Check(twoRuns.Count == 2 && twoRuns.All(r => r.Chosen is not null), "runs: separate runs get one tag each; unselected runs are not tagged");

        // Single piece: same wording as before.
        var single = PipeTagRuns.Decide(new[] { new RunPiece("o", 1, 3, true, true) }, Array.Empty<(string, string)>(), n);
        Check(single[0].Reason == "Ya tiene una etiqueta de tubería en esta vista; no se duplica.", "runs: single tagged piece keeps the original message");
    }

    private static int Main(string[] args)
    {
        RunChecks();
        // --- Rule: straight runs longer than 15 cm only.
        Check(!PipeTagRules.IsLongEnough(0.15), "exactly 15 cm is not tagged (must be longer)");
        Check(!PipeTagRules.IsLongEnough(0.15 + 1e-9), "15 cm plus conversion noise is not tagged");
        Check(PipeTagRules.IsLongEnough(0.151), "15.1 cm is tagged");
        Check(!PipeTagRules.IsLongEnough(0.10), "10 cm is not tagged");
        Check(!PipeTagRules.IsLongEnough(double.NaN), "unreadable length is not tagged");
        Check(PipeTagRules.ExclusionReason(PipeTagElementKind.Pipe, 1.0, false, 1.0) is null, "1 m pipe visible in length: tagged");
        Check(PipeTagRules.ExclusionReason(PipeTagElementKind.PipeFitting, 1.0, false, 1.0)!.Contains("codo"), "elbow/tee/fitting excluded");
        Check(PipeTagRules.ExclusionReason(PipeTagElementKind.PipeAccessory, 1.0, false, 1.0) is not null, "accessory excluded");
        Check(PipeTagRules.ExclusionReason(PipeTagElementKind.FlexPipe, 1.0, false, 1.0) is not null, "flex pipe excluded");
        Check(PipeTagRules.ExclusionReason(PipeTagElementKind.PipePlaceholder, 1.0, false, 1.0) is not null, "placeholder excluded");
        Check(PipeTagRules.ExclusionReason(PipeTagElementKind.Other, 1.0, false, 1.0) is not null, "non-pipe excluded");
        Check(PipeTagRules.ExclusionReason(PipeTagElementKind.Pipe, 0.12, false, 1.0)!.Contains("12 cm"), "short run excluded with its length");
        Check(PipeTagRules.ExclusionReason(PipeTagElementKind.Pipe, 1.0, true, 1.0)!.Contains("Ya tiene"), "already tagged: not duplicated");
        Check(PipeTagRules.ExclusionReason(PipeTagElementKind.Pipe, 1.0, false, 0.0)!.Contains("de punta"), "pipe seen end-on: excluded");
        Check(Math.Abs(PipeTagRules.PaperGapFeet(100) - 100.0 / 304.8) < 1e-12, "1 mm paper gap at 1:100 = 100 mm model");

        // --- Ducts: same rule, duct wording; pipe wording unchanged by default.
        var duct = MepTagNouns.Duct;
        Check(PipeTagRules.ExclusionReason(PipeTagElementKind.Pipe, 2.0, false, 1.0, duct) is null, "2 m duct visible in length: tagged");
        Check(PipeTagRules.ExclusionReason(PipeTagElementKind.Pipe, 0.15, false, 1.0, duct) is not null, "duct of exactly 15 cm is not tagged");
        Check(PipeTagRules.ExclusionReason(PipeTagElementKind.PipeFitting, 2.0, false, 1.0, duct)!.Contains("codo"), "duct fitting (elbow, tee, transition) excluded");
        Check(PipeTagRules.ExclusionReason(PipeTagElementKind.PipeAccessory, 2.0, false, 1.0, duct)!.Contains("accesorio de conducto (compuerta"), "duct accessory excluded with duct wording");
        Check(PipeTagRules.ExclusionReason(PipeTagElementKind.FlexPipe, 2.0, false, 1.0, duct)!.Contains("conducto flexible"), "flex duct excluded with duct wording");
        Check(PipeTagRules.ExclusionReason(PipeTagElementKind.PipePlaceholder, 2.0, false, 1.0, duct)!.Contains("no un conducto real"), "duct placeholder excluded");
        Check(PipeTagRules.ExclusionReason(PipeTagElementKind.Other, 2.0, false, 1.0, duct)!.Contains("No es un conducto"), "non-duct (e.g. air terminal) excluded");
        Check(PipeTagRules.ExclusionReason(PipeTagElementKind.Pipe, 2.0, true, 1.0, duct)!.Contains("etiqueta de conducto"), "duct already tagged: not duplicated");
        Check(!PipeTagRules.ExclusionReason(PipeTagElementKind.Other, 2.0, false, 1.0, duct)!.Contains("tubería"), "duct messages never mention pipes");
        Check(PipeTagRules.ExclusionReason(PipeTagElementKind.FlexPipe, 1.0, false, 1.0) == "Es una tubería flexible: solo se etiquetan tramos rectos.", "pipe wording unchanged by default");
        Check(PipeTagRules.ExclusionReason(PipeTagElementKind.Pipe, 1.0, true, 1.0) == "Ya tiene una etiqueta de tubería en esta vista; no se duplica.", "pipe 'already tagged' wording unchanged");

        // --- Cable trays: same rule, tray wording.
        var tray = MepTagNouns.CableTray;
        Check(PipeTagRules.ExclusionReason(PipeTagElementKind.Pipe, 3.0, false, 1.0, tray) is null, "3 m cable tray visible in length: tagged");
        Check(PipeTagRules.ExclusionReason(PipeTagElementKind.Pipe, 0.15, false, 1.0, tray) is not null, "cable tray of exactly 15 cm is not tagged");
        Check(PipeTagRules.ExclusionReason(PipeTagElementKind.PipeFitting, 3.0, false, 1.0, tray)!.Contains("codo"), "cable tray fitting (bend, tee, cross) excluded");
        Check(PipeTagRules.ExclusionReason(PipeTagElementKind.Other, 3.0, false, 1.0, tray) == "No es una bandeja de cables: solo se etiquetan tramos rectos de bandeja de cables.", "non-tray excluded with tray wording");
        Check(PipeTagRules.ExclusionReason(PipeTagElementKind.Pipe, 3.0, true, 1.0, tray) == "Ya tiene una etiqueta de bandeja de cables en esta vista; no se duplica.", "tray already tagged: not duplicated");
        Check(PipeTagRules.ExclusionReason(PipeTagElementKind.Pipe, 3.0, false, 0.0, tray)!.Contains("de punta"), "vertical tray seen end-on in plan: excluded");
        Check(new[] { MepTagNouns.Pipe, MepTagNouns.Duct, MepTagNouns.CableTray }.Select(x => x.DefinitePlural).SequenceEqual(new[] { "las tuberías", "los conductos", "las bandejas de cables" }), "articles agree in gender for each discipline");

        // --- Orientation.
        Check(PipeTagRules.Orthogonality(new TagPoint(1, 0)) == 0, "horizontal pipe -> horizontal tag");
        Check(PipeTagRules.Orthogonality(new TagPoint(-3, 0.01)) == 0, "almost horizontal (0.2 deg), reversed -> horizontal");
        Check(PipeTagRules.Orthogonality(new TagPoint(0, -2)) == 1, "vertical pipe -> vertical tag");
        Check(PipeTagRules.Orthogonality(new TagPoint(1, 1)) == -1, "45 deg pipe -> model direction");
        Check(PipeTagRules.Orthogonality(new TagPoint(1, 0.05)) == -1, "2.9 deg pipe -> model direction");
        var n1 = PipeTagLayout.UpperNormal(new TagPoint(0, 0), new TagPoint(5, 0));
        var n2 = PipeTagLayout.UpperNormal(new TagPoint(5, 0), new TagPoint(0, 0));
        Check(n1 == new TagPoint(0, 1) && n2 == new TagPoint(0, 1), "upper side of a horizontal pipe is +Y in both directions");
        var nv = PipeTagLayout.UpperNormal(new TagPoint(0, 0), new TagPoint(0, 5));
        Check(Math.Abs(nv.X + 1) < 1e-12 && Math.Abs(nv.Y) < 1e-12, "upper side of a vertical pipe is -X (left)");

        // --- Geometry primitives.
        var b = new TagBox(0, 0, 1, 1);
        Check(b.Overlaps(new TagBox(0.5, 0.5, 2, 2), 0), "overlapping boxes");
        Check(!b.Overlaps(new TagBox(1.2, 0, 2, 1), 0.1), "boxes 0.2 apart are clear with 0.1 gap");
        Check(b.Overlaps(new TagBox(1.05, 0, 2, 1), 0.1), "boxes 0.05 apart collide with 0.1 gap");
        Check(b.IntersectsSegment(new TagPoint(-1, 0.5), new TagPoint(2, 0.5), 0), "segment crossing the box");
        Check(!b.IntersectsSegment(new TagPoint(-1, 2), new TagPoint(2, 2), 0), "segment passing above the box");
        Check(!b.IntersectsSegment(new TagPoint(2, 0), new TagPoint(3, 1), 0), "segment beside the box");

        double gap = PipeTagRules.PaperGapFeet(50);
        double mm = PipeTagRules.FeetPerPaperMm(50);
        Check(Math.Abs(mm - gap) < 1e-12, "1 mm of paper at 1:50 = the gap");

        // --- Text size by scale, copies of the tag family.
        Check(new[] { 20, 50, 75, 100, 150, 200, 500 }.Select(PipeTagRules.TextPaperMm).SequenceEqual(new[] { 2.5, 2.5, 2.0, 2.0, 1.8, 1.8, 1.8 }),
            "text size: up to 1:50 -> 2,5 mm; up to 1:100 -> 2 mm; smaller scales -> 1,8 mm");
        Check(PipeTagRules.MmText(1.5) == "1,5 mm" && PipeTagRules.MmText(2) == "2 mm", "paper sizes written with decimal comma");
        Check(PipeTagRules.SizedFamilyName("M_Etiqueta tubería", 2.5) == "M_Etiqueta tubería (RA 2,5 mm)", "copy name: family name + (RA 2,5 mm)");
        Check(PipeTagRules.SizedFamilyName("M_Etiqueta tubería (RA 2,5 mm)", 2) == "M_Etiqueta tubería (RA 2 mm)", "copy of a copy keeps one suffix");
        Check(PipeTagRules.SizedFamilyName("Tag: A/B", 1.8) == "Tag- A-B (RA 1,8 mm)", "characters not allowed in family names are replaced");
        Check(PipeTagRules.ScaledTextSizes(new[] { 2.5, 1.25, 0 }, 2).SequenceEqual(new[] { 2.0, 1.0, 0 }), "texts of the family keep their proportion; the largest gets the target");
        Check(PipeTagRules.SameTextSize(2.0, 2.04) && !PipeTagRules.SameTextSize(2.0, 2.1), "text already at the size (± 0,05 mm) -> family used as it is");

        // --- Distances on paper: closest first, leader only beyond 3 mm, never beyond 15 mm.
        var gaps = PipeTagRules.EdgeGapsMm(PipeTagRules.FirstEdgeGapMm).ToList();
        Check(gaps.First() == 1.5 && gaps.Last() == 15 && gaps.Count == 28, "gaps tried: 1,5, 2 … 15 mm of paper");
        Check(PipeTagRules.EdgeGapText(1.5, 1, false) == "a 1,5 mm del tramo (en el plano), encima"
              && PipeTagRules.EdgeGapText(2, -1, true) == "a 2 mm del tramo (en el plano), a la derecha", "report text of the placement");

        // --- Free drawing: 1,5 mm above the run, centred, family offset kept.
        var r = Request("A", 0, 0, 10, 0);
        var p = PipeTagLayout.Place(r, new List<TagBox>(), new List<PipeTagPlacement>(), gap, null)!;
        Check(p.Kind == PipeTagPlacementKind.OnPipe && p.LeaderEnd is null && Math.Abs(p.Box.Center.X - 5) < 1e-12 && Math.Abs(p.Box.MinY - 1.5 * mm) < 1e-12,
            "free space: text 1,5 mm (paper) above the run, centred, no leader");
        Check((p.Box.Center - p.Head) == (r.MeasuredBox.Center - r.MeasuredHead) && p.EdgeGapMm == 1.5, "the family offset between head and text is kept");
        Check(PipeTagLayout.IsAtAxisOffset(p.Head, r.Start, r.End, p.AxisOffset), "recorded axis offset matches the head");
        var big = Request("A100", 0, 0, 10, 0) is var q100 ? new PipeTagRequest { Key = "A100", Start = q100.Start, End = q100.End, MeasuredHead = q100.MeasuredHead, MeasuredBox = q100.MeasuredBox, FeetPerPaperMm = PipeTagRules.FeetPerPaperMm(100) } : null!;
        var p100 = PipeTagLayout.Place(big, new List<TagBox>(), new List<PipeTagPlacement>(), PipeTagRules.PaperGapFeet(100), null)!;
        Check(Math.Abs(p100.Box.MinY - 1.5 * 100 / 304.8) < 1e-12, "at 1:100 the same 1,5 mm of paper is twice as far in the model");

        // Vertical run: to its left; diagonal: nearest corner of the text 1,5 mm from the axis.
        var pv = PipeTagLayout.Place(Request("V", 0, 0, 0, 10, 0.25, 1.0, 0), new List<TagBox>(), new List<PipeTagPlacement>(), gap, null)!;
        Check(Math.Abs(pv.Box.MaxX + 1.5 * mm) < 1e-12 && Math.Abs(pv.Box.Center.Y - 5) < 1e-12, "vertical run: text 1,5 mm to its left");
        var rd = Request("D", 0, 0, 7, 7);
        var pd = PipeTagLayout.Place(rd, new List<TagBox>(), new List<PipeTagPlacement>(), gap, null)!;
        double nearest = new[] { new TagPoint(pd.Box.MinX, pd.Box.MinY), new TagPoint(pd.Box.MaxX, pd.Box.MinY), new TagPoint(pd.Box.MinX, pd.Box.MaxY), new TagPoint(pd.Box.MaxX, pd.Box.MaxY) }
            .Min(c => PipeTagLayout.DistanceAboveAxis(c, rd.Start, rd.End));
        Check(Math.Abs(nearest - 1.5 * mm) < 1e-9, "diagonal run: nearest corner of the text 1,5 mm above the axis");

        // Wide duct: the gap counts from its edge, not from its axis.
        var wideRequest = new PipeTagRequest { Key = "W", Start = r.Start, End = r.End, MeasuredHead = r.MeasuredHead, MeasuredBox = r.MeasuredBox, HalfWidth = 1.0 };
        var wide = new List<RunSegment> { new(new TagPoint(0, 0), new TagPoint(10, 0), 1.0) };
        p = PipeTagLayout.Place(wideRequest, new List<TagBox>(), new List<PipeTagPlacement>(), gap, null, wide)!;
        Check(Math.Abs(p.Box.MinY - (1.0 + 1.5 * mm)) < 1e-12 && !PipeTagLayout.CoversRun(p.Box, wide, gap), "wide duct: text 1,5 mm from its edge, never on it");

        // --- Middle occupied: slides along the run at the same 1,5 mm.
        var middleText = new List<TagBox> { new(4.2, 0.2, 5.8, 1.2) };
        p = PipeTagLayout.Place(r, middleText, new List<PipeTagPlacement>(), gap, null)!;
        Check(p.Kind == PipeTagPlacementKind.AlongPipe && p.EdgeGapMm == 1.5 && !p.Box.Overlaps(middleText[0], gap), "middle occupied: slides along the run, still 1,5 mm away");

        // --- Close spots full above and below, a hole in the texts above: just far enough, with a leader through the hole.
        var row = new List<TagBox> { new(-1, 0.2, 4.7, 0.9), new(5.3, 0.2, 11, 0.9), new(-1, -3, 11, -0.05) };
        p = PipeTagLayout.Place(r, row, new List<PipeTagPlacement>(), gap, null);
        Check(p is not null && p.Kind == PipeTagPlacementKind.OffsetWithLeader && p.LeaderEnd is { } le && Math.Abs(le.Y) < 1e-12, "close spots full: further away with a leader to the run");
        Check(p is not null && p.EdgeGapMm == 6.5, "just enough: 6,5 mm, the first step that clears the texts");
        var leader = PipeTagLayout.Leader(p!)!.Value;
        Check(row.All(o => !o.IntersectsSegment(leader.From, leader.To, 0) && !o.Overlaps(p!.Box, gap)), "leader and text clear every text");

        // Band above occupied: 1,5 mm below, no leader (closer than going far above).
        var band = new List<TagBox> { new(-1, 0.03, 11, 1.2) };
        p = PipeTagLayout.Place(r, band, new List<PipeTagPlacement>(), gap, null);
        Check(p is not null && p.LeaderEnd is null && p.AxisOffset < 0 && p.EdgeGapMm == 1.5 && !p.Box.Overlaps(band[0], gap), "band above occupied: 1,5 mm below the run");
        var onLine = new List<TagBox> { new(-1, -0.02, 11, 0.6) };
        p = PipeTagLayout.Place(r, onLine, new List<PipeTagPlacement>(), gap, null);
        Check(p is not null && p.AxisOffset < 0 && p.LeaderEnd is null, "text over the run line: tag below, no leader crossing the text");
        var around = new List<TagBox> { new(-1, -3.6, 11, 3.6) };
        Check(PipeTagLayout.Place(r, around, new List<PipeTagPlacement>(), gap, null) is null, "nothing free within 15 mm above or below: reported");

        // --- Modelled elements (solids): the text never covers them, a leader may cross them; annotations block both.
        var equipment = new List<TagBox> { new(4, 0.1, 6, 1.5) };
        p = PipeTagLayout.Place(r, new List<TagBox>(), new List<PipeTagPlacement>(), gap, null, null, equipment);
        Check(p is not null && p.Kind == PipeTagPlacementKind.AlongPipe && p.EdgeGapMm == 1.5 && !p.Box.Overlaps(equipment[0], gap), "equipment above the middle: the text slides along, never on it");
        var solidBand = new List<TagBox> { new(-1, 0.1, 11, 1.0) };
        var below = new List<TagBox> { new(-1, -3, 11, -0.05) };
        p = PipeTagLayout.Place(r, below, new List<PipeTagPlacement>(), gap, null, null, solidBand);
        Check(p is not null && p.LeaderEnd is not null && p.EdgeGapMm == 7.5 && !p.Box.Overlaps(solidBand[0], gap), "equipment all along: text just beyond it, leader across it");
        Check(PipeTagLayout.Place(r, below.Concat(solidBand).ToList(), new List<PipeTagPlacement>(), gap, null) is null, "the same band as a text: the leader may not cross it -> reported");
        Check(PipeTagLayout.Conflicts(new[] { p! }, below, gap, null, solidBand).Count == 0 && PipeTagLayout.Conflicts(new[] { p! }, below.Concat(solidBand).ToList(), gap).Count == 1,
            "final check: leader across equipment accepted, across a text rejected");

        // --- Modelled runs: never covered (its own or another one).
        double thin = 0.05;
        var thinRequest = new PipeTagRequest { Key = "T", Start = r.Start, End = r.End, MeasuredHead = r.MeasuredHead, MeasuredBox = r.MeasuredBox, HalfWidth = thin };
        var lone = new List<RunSegment> { new(new TagPoint(0, 0), new TagPoint(10, 0), thin) };
        p = PipeTagLayout.Place(thinRequest, new List<TagBox>(), new List<PipeTagPlacement>(), gap, null, lone);
        Check(p is not null && p.Kind == PipeTagPlacementKind.OnPipe && Math.Abs(p.Box.MinY - (thin + 1.5 * mm)) < 1e-12, "lone pipe: 1,5 mm from its edge, centred");
        var withNeighbour = new List<RunSegment>(lone) { new(new TagPoint(0, 0.6), new TagPoint(10, 0.6), thin) };
        p = PipeTagLayout.Place(thinRequest, new List<TagBox>(), new List<PipeTagPlacement>(), gap, null, withNeighbour);
        Check(p is not null && p.AxisOffset < 0 && p.LeaderEnd is null && !PipeTagLayout.CoversRun(p.Box, withNeighbour, gap),
            "pipe 18 cm above: the closer free side (below, 1,5 mm) wins over a far spot with leader");

        // Bundle of 8 parallel pipes 13.7 cm apart.
        var bundleRuns = new List<RunSegment>();
        var bundle = new List<PipeTagRequest>();
        for (int i = 0; i < 8; i++)
        {
            double y = i * 0.45;
            bundleRuns.Add(new RunSegment(new TagPoint(0, y), new TagPoint(10, y), thin));
            var b0 = Request("P" + i, 0, y, 10, y);
            bundle.Add(new PipeTagRequest { Key = b0.Key, Start = b0.Start, End = b0.End, MeasuredHead = b0.MeasuredHead, MeasuredBox = b0.MeasuredBox, HalfWidth = thin });
        }
        var (bPlaced, bUnplaced) = PipeTagLayout.PlaceAll(bundle, new List<TagBox>(), gap, null, bundleRuns);
        Check(bPlaced.Count + bUnplaced.Count == 8, $"bundle: every pipe placed or reported ({bPlaced.Count} placed, {bUnplaced.Count} reported)");
        Check(bPlaced.All(x => !PipeTagLayout.CoversRun(x.Box, bundleRuns, gap)), "bundle: no tag covers any modelled pipe");
        Check(NoOverlap(bPlaced, new List<TagBox>(), gap), "bundle: no tag overlaps another");
        Check(bPlaced.All(x => x.EdgeGapMm >= 1.5 && x.EdgeGapMm <= 15 && (x.LeaderEnd is null) == (x.EdgeGapMm <= 3)), "bundle: 1,5-15 mm, leader only beyond 3 mm");
        Check(bPlaced.All(a => PipeTagLayout.Leader(a) is not { } bl || bPlaced.All(o => ReferenceEquals(o, a) || !o.Box.IntersectsSegment(bl.From, bl.To, 0))), "bundle: leaders cross no other tag");
        Check(bPlaced.Single(x => x.Key == "P7") is { LeaderEnd: null, EdgeGapMm: 1.5 } top && top.AxisOffset > 0, "bundle: top pipe 1,5 mm above");
        Check(bPlaced.Single(x => x.Key == "P0") is { LeaderEnd: null, EdgeGapMm: 1.5 } bottom && bottom.AxisOffset < 0, "bundle: bottom pipe 1,5 mm below");
        Check(bPlaced.Where(x => x.LeaderEnd is null).All(x =>
            {
                var q = bundle.Single(b => b.Key == x.Key);
                var anchor = q.Start.Lerp(q.End, x.PipeParameter);
                return bundleRuns.All(run => PipeTagLayout.DistanceToSegment(anchor, run.A, run.B) <= run.HalfWidth + 1e-6
                                             || PipeTagLayout.DistanceBetweenSegments(anchor, x.Box.Center, run.A, run.B) > run.HalfWidth);
            }), "bundle: a tag without leader never has another pipe between it and its own pipe");
        Check(bPlaced.All(x => PipeTagLayout.IsAtAxisOffset(x.Head, bundle.Single(q => q.Key == x.Key).Start, bundle.Single(q => q.Key == x.Key).End, x.AxisOffset)),
            "bundle: recorded distance matches the head position");

        // --- No room anywhere: not created, reported.
        var everywhere = new List<TagBox> { new(-100, -100, 100, 100) };
        Check(PipeTagLayout.Place(r, everywhere, new List<PipeTagPlacement>(), gap, null) is null, "no free position: tag is not created");

        // --- Crop region: tags must stay inside it.
        var crop = new TagBox(-1, -1, 11, 1.2);
        p = PipeTagLayout.Place(r, new List<TagBox>(), new List<PipeTagPlacement>(), gap, crop);
        Check(p is not null && crop.Contains(p.Box) && p.EdgeGapMm == 1.5, "tag stays inside the crop region");
        Check(PipeTagLayout.Place(r, new List<TagBox>(), new List<PipeTagPlacement>(), gap, new TagBox(-1, -0.1, 11, 0.45)) is null, "crop too tight: reported, not placed outside");

        // --- Two close parallel pipes: both tagged, no overlap.
        var (placed, unplaced) = PipeTagLayout.PlaceAll(new[] { Request("low", 0, 0, 10, 0), Request("high", 0, 0.3, 10, 0.3) }, new List<TagBox>(), gap, null);
        Check(placed.Count == 2 && unplaced.Count == 0 && NoOverlap(placed, new List<TagBox>(), gap), "close parallel pipes: both tagged, no overlap");

        // --- Stress: dense grid of horizontal, vertical and diagonal pipes with existing annotations.
        var rnd = new Random(12345);
        var requests = new List<PipeTagRequest>();
        for (int i = 0; i < 400; i++)
        {
            double x = rnd.NextDouble() * 60, y = rnd.NextDouble() * 60, len = 0.6 + rnd.NextDouble() * 8;
            int dir = rnd.Next(3);
            var (dx, dy) = dir == 0 ? (len, 0.0) : dir == 1 ? (0.0, len) : (len * 0.7, len * 0.7);
            double w = 0.8 + rnd.NextDouble() * 0.8, h = 0.2 + rnd.NextDouble() * 0.1;
            requests.Add(dir == 1
                ? Request("P" + i, x, y, x + dx, y + dy, h, w, 0)   // vertical tag: box rotated
                : Request("P" + i, x, y, x + dx, y + dy, w, h, 0.15));
        }
        var existing = Enumerable.Range(0, 60).Select(_ => { double x = rnd.NextDouble() * 60, y = rnd.NextDouble() * 60; return new TagBox(x, y, x + 1.2, y + 0.3); }).ToList();
        (placed, unplaced) = PipeTagLayout.PlaceAll(requests, existing, gap, null);
        Check(placed.Count + unplaced.Count == requests.Count && placed.Select(x => x.Key).Distinct().Count() == placed.Count, "stress: every pipe placed once or reported");
        Check(NoOverlap(placed, existing, gap), $"stress: no tag overlaps another tag or annotation ({placed.Count} placed, {unplaced.Count} reported)");
        bool leadersClear = placed.All(a =>
        {
            if (PipeTagLayout.Leader(a) is not { } l) return true;
            return existing.All(o => !o.IntersectsSegment(l.From, l.To, 0)) && placed.All(o => ReferenceEquals(o, a) || !o.Box.IntersectsSegment(l.From, l.To, 0));
        });
        Check(leadersClear, "stress: no leader crosses a tag or annotation");
        var byKey = requests.ToDictionary(x => x.Key);
        Check(placed.All(x => PipeTagLayout.IsAtAxisOffset(x.Head, byKey[x.Key].Start, byKey[x.Key].End, x.AxisOffset)), "stress: recorded distance matches every head");
        Check(placed.All(x => (x.LeaderEnd is null) == (x.EdgeGapMm <= 3) && x.EdgeGapMm <= 15), "stress: leader only beyond 3 mm, never beyond 15 mm");
        Check(placed.Count(x => x.LeaderEnd is null) >= placed.Count * 0.8, $"stress: most tags sit close without leader ({placed.Count(x => x.LeaderEnd is null)} of {placed.Count})");
        Check(PipeTagLayout.Conflicts(placed, existing, gap).Count == 0, "stress: final verification finds no conflict in a clean layout");

        // Same dense drawing with the 400 pipes as modelled runs and 80 equipment boxes that no text may cover.
        var stressRuns = requests.Select(q => new RunSegment(q.Start, q.End, 0.05)).ToList();
        var stressSolids = Enumerable.Range(0, 80).Select(_ => { double x = rnd.NextDouble() * 60, y = rnd.NextDouble() * 60; return new TagBox(x, y, x + 0.8, y + 0.8); }).ToList();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var (rPlaced, rUnplaced) = PipeTagLayout.PlaceAll(requests, existing, gap, null, stressRuns, stressSolids);
        sw.Stop();
        Check(rPlaced.Count + rUnplaced.Count == requests.Count, $"stress with runs and equipment: every pipe placed or reported ({rPlaced.Count} placed, {rUnplaced.Count} reported, {sw.ElapsedMilliseconds} ms)");
        Check(rPlaced.All(x => !PipeTagLayout.CoversRun(x.Box, stressRuns, gap) && !PipeTagLayout.CoversSolid(x.Box, stressSolids, gap)) && NoOverlap(rPlaced, existing, gap),
            "stress with runs and equipment: no text covers a pipe, equipment, tag or text");
        Check(PipeTagLayout.Conflicts(rPlaced, existing, gap, stressRuns, stressSolids).Count == 0, "stress with runs and equipment: final verification agrees");

        // --- Final verification: if Revit moved a tag onto another, the later one is flagged, the first kept.
        var a1 = new PipeTagPlacement { Key = "first", Box = new TagBox(0, 0, 1, 0.3) };
        var a2 = new PipeTagPlacement { Key = "second", Box = new TagBox(0.5, 0.1, 1.5, 0.4) };
        var a3 = new PipeTagPlacement { Key = "third", Box = new TagBox(5, 5, 6, 5.3) };
        var conflicts = PipeTagLayout.Conflicts(new[] { a1, a2, a3 }, new List<TagBox>(), gap);
        Check(conflicts.SequenceEqual(new[] { "second" }), "verification removes only the later overlapping tag");
        Check(PipeTagLayout.Conflicts(new[] { a3 }, new List<TagBox> { new(5.5, 5.1, 7, 6) }, gap).SequenceEqual(new[] { "third" }), "verification catches overlap with an existing annotation");

        SpatialChecks(gap);
        FamilyChecks(gap);

        Console.WriteLine($"PIPE_TAG_TOTAL={_pass + _fail} PASS={_pass} FAIL={_fail}; pure logic, not Revit API.");
        return _fail == 0 ? 0 : 1;
    }
}
