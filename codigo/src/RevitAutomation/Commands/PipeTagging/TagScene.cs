using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using View = Autodesk.Revit.DB.View;

namespace RevitAutomation.Addin.Commands.PipeTagging;

/// <summary>
/// Everything seen in the view that the text of a new tag must not cover (read-only):
/// <list type="bullet">
/// <item><see cref="Annotations"/>: tags, room/space tags, texts, dimensions and annotation symbols. Neither the text nor
/// the leader of a new tag may cross them.</item>
/// <item><see cref="Lines"/>: pipes, ducts, trays, conduits, walls (in plan), detail and model lines and diagonal beams,
/// as segments with half their drawn width. The text may not cover them; a leader may cross them.</item>
/// <item><see cref="Solids"/>: boxes of the other modelled elements (fittings, accessories, equipment, terminals,
/// luminaires, columns, doors…) and, in sections and elevations, walls seen edge-on and slabs. Same rule as lines.</item>
/// </list>
/// Elements of linked Revit models shown in the view are included (walls, columns, equipment, pipes…). Floors and ceilings
/// in plans, CAD drawings (linked or imported), grids, levels and filled regions are not obstacles: they cover the whole view.
/// </summary>
internal sealed class TagScene
{
    internal List<TagBox> Annotations { get; } = new();
    internal List<RunSegment> Lines { get; } = new();
    internal List<TagBox> Solids { get; } = new();
    /// <summary>Linked models read (for the report).</summary>
    internal int LinkedModels { get; private set; }

    /// <summary>Categories never treated as obstacles: they are not drawn as symbols or would cover the whole view.</summary>
    private static readonly BuiltInCategory[] Ignored =
    {
        BuiltInCategory.OST_Mass, BuiltInCategory.OST_Site, BuiltInCategory.OST_Topography, BuiltInCategory.OST_Floors,
        BuiltInCategory.OST_Ceilings, BuiltInCategory.OST_Roofs, BuiltInCategory.OST_RvtLinks
    };

    /// <summary>
    /// Reads the view. <paramref name="skip"/>: elements that are not obstacles (the new tags) or that the caller adds
    /// itself (the symbols of the families being tagged).
    /// </summary>
    internal static TagScene Collect(Document doc, View view, ViewProjector projector, ISet<ElementId> skip)
    {
        var scene = new TagScene();
        bool plan = view is ViewPlan;
        scene.Annotations.AddRange(MepCurveTagEngine.AnnotationBoxes(doc, view, new HashSet<ElementId>(skip), projector));
        scene.Lines.AddRange(MepCurveTagEngine.RunSegments(doc, view, projector));
        var ignored = new HashSet<long>(Ignored.Select(c => (long)c));

        // Family instances of the host model: equipment, fittings, accessories, terminals, luminaires, columns, doors…
        foreach (var instance in SafeList(() => new FilteredElementCollector(doc, view.Id).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>().ToList()))
        {
            if (skip.Contains(instance.Id) || instance.SuperComponent is not null || instance.Category is not { } category) continue;
            if (ignored.Contains(CategoryValue(category))) continue;
            BoundingBoxXYZ? box = Safe(() => instance.get_BoundingBox(view));
            if (box is null) continue;
            var projected = projector.ProjectBox(box);
            if (!projected.IsValid) continue;
            if (category.CategoryType == CategoryType.Annotation) scene.Annotations.Add(projected);
            else scene.AddInstance(instance, projected, projector, null);
        }

        // Walls: their axis with half their width in plans; in sections and elevations only when seen edge-on.
        foreach (var wall in SafeList(() => new FilteredElementCollector(doc, view.Id).OfClass(typeof(Wall)).Cast<Wall>().ToList()))
            scene.AddWall(wall, view, projector, null, plan ? null : Safe(() => wall.get_BoundingBox(view)));

        // Slabs seen in sections and elevations (a strip across the view): the text must not sit on them.
        if (!plan)
            foreach (var slab in SafeList(() => new FilteredElementCollector(doc, view.Id).WherePasses(Slabs()).WhereElementIsNotElementType().ToList()))
                if (Safe(() => slab.get_BoundingBox(view)) is { } box && projector.ProjectBox(box) is { IsValid: true } b) scene.Solids.Add(b);

        // Detail and model lines drawn in the view.
        var lines = new ElementId(BuiltInCategory.OST_Lines);
        foreach (var curve in SafeList(() => new FilteredElementCollector(doc, view.Id).OfClass(typeof(CurveElement)).Cast<CurveElement>().ToList()))
            if (curve.Category?.Id.Equals(lines) == true && Safe(() => curve.GeometryCurve) is { } geometry)
                scene.AddCurve(geometry, 0, projector, null);

        scene.AddLinks(doc, view, projector);
        return scene;
    }

    // ---------------------------------------------------------------- linked models

    private void AddLinks(Document doc, View view, ViewProjector projector)
    {
        if (Hidden(view, new ElementId(BuiltInCategory.OST_RvtLinks))) return;
        bool plan = view is ViewPlan;
        var zone = HostZone(doc, view);
        var ignored = new HashSet<long>(Ignored.Select(c => (long)c));
        var hiddenCache = new Dictionary<long, bool>();
        bool CategoryHidden(Category c)
        {
            long key = CategoryValue(c);
            if (!hiddenCache.TryGetValue(key, out bool hidden)) hiddenCache[key] = hidden = Hidden(view, c.Id);
            return hidden;
        }

        foreach (var link in SafeList(() => new FilteredElementCollector(doc, view.Id).OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>().ToList()))
        {
            if (MepCurveTagEngine.SafeIsHidden(link, view)) continue;
            Document? linked = Safe(() => link.GetLinkDocument());
            if (linked is null) continue;
            Transform transform = link.GetTotalTransform();
            var collector = new FilteredElementCollector(linked).WhereElementIsNotElementType();
            if (ToLink(zone, transform) is { } outline) collector = collector.WherePasses(new BoundingBoxIntersectsFilter(outline));
            LinkedModels++;
            foreach (var element in SafeList(() => collector.ToList()))
            {
                if (element.Category is not { } category || category.CategoryType != CategoryType.Model) continue;
                long value = CategoryValue(category);
                if (CategoryHidden(category)) continue;
                switch (element)
                {
                    case Wall wall:
                        AddWall(wall, view, projector, transform, plan ? null : Safe(() => wall.get_BoundingBox(null)));
                        break;
                    case MEPCurve run when run.Location is LocationCurve location:
                        AddCurve(location.Curve, MepCurveTagEngine.HalfWidth(run), projector, transform);
                        break;
                    case FamilyInstance instance when instance.SuperComponent is null && !ignored.Contains(value):
                        if (Safe(() => instance.get_BoundingBox(null)) is { } box && ProjectBox(box, transform, projector) is { IsValid: true } projected)
                            AddInstance(instance, projected, projector, transform);
                        break;
                    case Floor or RoofBase or Ceiling when !plan:
                        if (Safe(() => element.get_BoundingBox(null)) is { } slab && ProjectBox(slab, transform, projector) is { IsValid: true } strip)
                            Solids.Add(strip);
                        break;
                }
            }
        }
    }

    /// <summary>
    /// Part of the host model shown by the view (host coordinates): the crop box if active and, in plans, the height
    /// between the view depth and the cut plane (ceiling plans: between the cut plane and the top). Null = unlimited.
    /// </summary>
    private static (XYZ Min, XYZ Max)? HostZone(Document doc, View view)
    {
        const double Far = 1e6;
        double minX = -Far, minY = -Far, minZ = -Far, maxX = Far, maxY = Far, maxZ = Far;
        bool limited = false;
        try
        {
            if (view.CropBoxActive)
            {
                var corners = Corners(view.CropBox, view.CropBox.Transform ?? Transform.Identity).ToList();
                minX = corners.Min(p => p.X); minY = corners.Min(p => p.Y); minZ = corners.Min(p => p.Z);
                maxX = corners.Max(p => p.X); maxY = corners.Max(p => p.Y); maxZ = corners.Max(p => p.Z);
                limited = true;
            }
        }
        catch (Exception) { /* no crop box: unlimited */ }
        if (view is ViewPlan plan)
        {
            minZ = -Far; maxZ = Far;
            try
            {
                PlanViewRange range = plan.GetViewRange();
                double? Elevation(PlanViewPlane p)
                {
                    try { return doc.GetElement(range.GetLevelId(p)) is Level level ? level.ProjectElevation + range.GetOffset(p) : null; }
                    catch (Exception) { return null; }
                }
                double? low, high;
                if (plan.ViewType == ViewType.CeilingPlan) { low = Elevation(PlanViewPlane.CutPlane); high = Elevation(PlanViewPlane.TopClipPlane); }
                else { low = Elevation(PlanViewPlane.ViewDepthPlane) ?? Elevation(PlanViewPlane.BottomClipPlane); high = Elevation(PlanViewPlane.CutPlane); }
                if (low is { } l) { minZ = l - 0.01; limited = true; }
                if (high is { } h) { maxZ = h + 0.01; limited = true; }
            }
            catch (Exception) { /* view range unreadable: unlimited height */ }
        }
        return limited ? (new XYZ(minX, minY, minZ), new XYZ(maxX, maxY, maxZ)) : null;
    }

    /// <summary>The host zone in the linked model's coordinates (box enclosing its transformed corners).</summary>
    private static Outline? ToLink((XYZ Min, XYZ Max)? zone, Transform linkTransform)
    {
        if (zone is not { } z) return null;
        Transform inverse = linkTransform.Inverse;
        var corners = Corners(new BoundingBoxXYZ { Min = z.Min, Max = z.Max }, inverse).ToList();
        return new Outline(new XYZ(corners.Min(p => p.X), corners.Min(p => p.Y), corners.Min(p => p.Z)),
            new XYZ(corners.Max(p => p.X), corners.Max(p => p.Y), corners.Max(p => p.Z)));
    }

    // ---------------------------------------------------------------- adding elements

    /// <summary>
    /// A family instance: its box, except linear ones (beams, braces…) drawn diagonally in the view, whose box would cover
    /// a large empty triangle: those become a segment with the width deduced from their box.
    /// </summary>
    private void AddInstance(FamilyInstance instance, TagBox projected, ViewProjector projector, Transform? transform)
    {
        if (instance.Location is LocationCurve { Curve: Line line })
        {
            TagPoint a = projector.Project(Apply(transform, line.GetEndPoint(0))), b = projector.Project(Apply(transform, line.GetEndPoint(1)));
            var d = b - a;
            double length = d.Length;
            if (length > 1e-6 && PipeTagRules.Orthogonality(d) == -1)
            {
                double c = Math.Abs(d.X) / length, s = Math.Abs(d.Y) / length;
                double width = Math.Max(0, Math.Min((projected.Width - length * c) / s, (projected.Height - length * s) / c));
                Lines.Add(new RunSegment(a, b, width / 2));
                return;
            }
        }
        Solids.Add(projected);
    }

    private void AddWall(Wall wall, View view, ViewProjector projector, Transform? transform, BoundingBoxXYZ? sectionBox)
    {
        if (wall.Location is not LocationCurve location) return;
        double half = Safe(() => wall.Width) / 2;
        if (view is ViewPlan)
        {
            AddCurve(location.Curve, half, projector, transform);
            return;
        }
        // Section or elevation: a wall seen edge-on is a strip; a wall seen face-on is the background of the view.
        if (sectionBox is null || location.Curve is not Line line) return;
        XYZ direction = Apply(transform, line.GetEndPoint(1)) - Apply(transform, line.GetEndPoint(0));
        if (direction.GetLength() < 1e-9) return;
        if (Math.Abs(direction.Normalize().DotProduct(view.ViewDirection)) < 0.7) return;
        var projected = transform is null ? projector.ProjectBox(sectionBox) : ProjectBox(sectionBox, transform, projector);
        if (projected.IsValid) Solids.Add(projected);
    }

    private void AddCurve(Curve curve, double halfWidth, ViewProjector projector, Transform? transform)
    {
        IList<XYZ> points;
        try { points = curve is Line line ? new[] { line.GetEndPoint(0), line.GetEndPoint(1) } : curve.Tessellate(); }
        catch (Exception) { return; }
        for (int i = 0; i + 1 < points.Count; i++)
            Lines.Add(new RunSegment(projector.Project(Apply(transform, points[i])), projector.Project(Apply(transform, points[i + 1])), Math.Max(0, halfWidth)));
    }

    // ---------------------------------------------------------------- helpers

    private static ElementMulticategoryFilter Slabs() => new(new List<BuiltInCategory>
        { BuiltInCategory.OST_Floors, BuiltInCategory.OST_Roofs, BuiltInCategory.OST_Ceilings, BuiltInCategory.OST_StructuralFoundation });

    private static XYZ Apply(Transform? transform, XYZ point) => transform is null ? point : transform.OfPoint(point);

    private static IEnumerable<XYZ> Corners(BoundingBoxXYZ box, Transform transform)
    {
        foreach (double x in new[] { box.Min.X, box.Max.X })
            foreach (double y in new[] { box.Min.Y, box.Max.Y })
                foreach (double z in new[] { box.Min.Z, box.Max.Z })
                    yield return transform.OfPoint(new XYZ(x, y, z));
    }

    /// <summary>Box of a linked element (its own coordinates) projected on the host view.</summary>
    private static TagBox ProjectBox(BoundingBoxXYZ box, Transform linkTransform, ViewProjector projector)
        => TagBox.FromPoints(Corners(box, linkTransform.Multiply(box.Transform ?? Transform.Identity)).Select(projector.Project));

    private static long CategoryValue(Category category) => long.TryParse(category.Id.ToString(), out long v) ? v : 0;

    private static bool Hidden(View view, ElementId categoryId)
    {
        try { return view.GetCategoryHidden(categoryId); }
        catch (Exception) { return false; }
    }

    private static T? Safe<T>(Func<T> read) where T : class
    {
        try { return read(); } catch (Exception) { return null; }
    }

    private static List<T> SafeList<T>(Func<List<T>> read)
    {
        try { return read(); } catch (Exception) { return new List<T>(); }
    }

    private static double Safe(Func<double> read)
    {
        try { double v = read(); return double.IsFinite(v) ? v : 0; } catch (Exception) { return 0; }
    }
}
