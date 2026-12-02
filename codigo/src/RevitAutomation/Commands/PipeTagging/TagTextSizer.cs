using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;

namespace RevitAutomation.Addin.Commands.PipeTagging;

/// <summary>
/// Makes the text of the tags the size agreed for the view scale (<see cref="PipeTagRules.TextPaperMm"/>). In Revit the
/// text size lives inside the tag family, so when the chosen tag has another size a copy of its family is made with the
/// texts at that size, named "&lt;family&gt; (RA 2 mm)", and the new tags use the copy. The original family and the tags
/// that already exist are never changed. A copy made by an earlier run is reused.
/// <para>Two phases, because Revit only edits a family while the project has no open transaction:
/// <see cref="Prepare"/> before the transaction group (reads the family, writes the copy to a temporary file) and
/// <see cref="Load"/> inside it (loads the copy, so one Ctrl+Z also removes it).</para>
/// </summary>
internal sealed class TagTextSizer : IDisposable
{
    private readonly Document _doc;
    private readonly Dictionary<string, Plan> _plans = new(StringComparer.Ordinal);
    private string? _folder;

    internal TagTextSizer(Document doc, int viewScale)
    {
        _doc = doc;
        TargetMm = PipeTagRules.TextPaperMm(viewScale);
    }

    /// <summary>Height of the text on paper for this view (mm).</summary>
    internal double TargetMm { get; }

    /// <summary>What was done with each tag family, for the report.</summary>
    internal List<string> Notes { get; } = new();

    private sealed class Plan
    {
        internal FamilySymbol Original = null!;
        internal FamilySymbol? Use;
        internal string? CopyPath, CopyName;
    }

    /// <summary>Phase 1, outside any transaction: decides what to use for <paramref name="symbol"/>.</summary>
    internal void Prepare(FamilySymbol symbol)
    {
        string key = symbol.Id.ToString();
        if (_plans.ContainsKey(key)) return;
        var plan = new Plan { Original = symbol };
        _plans[key] = plan;
        Family family = symbol.Family;
        string size = PipeTagRules.MmText(TargetMm);
        string copyName = PipeTagRules.SizedFamilyName(family.Name, TargetMm);
        try
        {
            if (family.Name == copyName) { plan.Use = symbol; return; }
            // A copy made by an earlier run: reuse it as it is.
            if (FindFamily(copyName) is { } existing && SymbolNamed(existing, symbol.Name) is { } reuse)
            {
                plan.Use = reuse;
                Notes.Add($"«{family.Name}»: se usa la copia «{copyName}» que ya estaba en el proyecto (texto a {size}).");
                return;
            }
            if (!family.IsEditable)
            {
                plan.Use = symbol;
                Notes.Add($"«{family.Name}»: Revit no permite editar esta familia, así que su texto queda con el tamaño que tenga. " +
                          $"Para {size}, cambia el tamaño de texto de sus etiquetas en el editor de familias.");
                return;
            }

            Document familyDoc = _doc.EditFamily(family);
            try
            {
                var texts = TextSizes(familyDoc);
                if (texts.Count == 0)
                {
                    plan.Use = symbol;
                    Notes.Add($"«{family.Name}»: la familia no tiene textos con tamaño legible; se usa tal cual.");
                    return;
                }
                var current = texts.Select(t => t.AsDouble() * 304.8).ToList();
                double largest = current.Max();
                if (PipeTagRules.SameTextSize(largest, TargetMm))
                {
                    plan.Use = symbol;
                    Notes.Add($"«{family.Name}»: ya tiene el texto a {size}; se usa tal cual.");
                    return;
                }
                var sizes = PipeTagRules.ScaledTextSizes(current, TargetMm);
                using (var transaction = new Transaction(familyDoc, "Tamaño del texto de la etiqueta"))
                {
                    transaction.Start();
                    for (int i = 0; i < texts.Count; i++) texts[i].Set(sizes[i] / 304.8);
                    transaction.Commit();
                }
                _folder ??= Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "RevitAutomation_etiquetas", Guid.NewGuid().ToString("N"))).FullName;
                string path = Path.Combine(_folder, copyName + ".rfa");
                familyDoc.SaveAs(path, new SaveAsOptions { OverwriteExistingFile = true });
                plan.CopyPath = path;
                plan.CopyName = copyName;
                Notes.Add($"«{family.Name}»: su texto mide {PipeTagRules.MmText(Math.Round(largest, 1))}; las etiquetas nuevas usan la copia «{copyName}» " +
                          $"con el texto a {size}. La familia original y las etiquetas que ya había no se han tocado.");
            }
            finally
            {
                familyDoc.Close(false);
            }
        }
        catch (Exception ex)
        {
            plan.Use = symbol;
            plan.CopyPath = null;
            Notes.Add($"«{family.Name}»: no se pudo ajustar el tamaño del texto ({ex.Message}); se usa la etiqueta tal cual. " +
                      $"Para {size}, cambia el tamaño de texto de sus etiquetas en el editor de familias.");
        }
    }

    /// <summary>Phase 2, inside the transaction group: the symbol to place (loads the copy if one was prepared).</summary>
    internal FamilySymbol Load(FamilySymbol symbol)
    {
        if (!_plans.TryGetValue(symbol.Id.ToString(), out var plan)) return symbol;
        if (plan.Use is not null) return plan.Use;
        plan.Use = symbol;
        try
        {
            using var transaction = new Transaction(_doc, "Cargar etiqueta con el tamaño de texto de la vista");
            var options = transaction.GetFailureHandlingOptions();
            options.SetFailuresPreprocessor(new CadWarningSwallower());
            transaction.SetFailureHandlingOptions(options);
            transaction.Start();
            _doc.LoadFamily(plan.CopyPath!, new OverwriteFamily(), out Family? loaded);
            loaded ??= FindFamily(plan.CopyName!);
            FamilySymbol? copy = loaded is null ? null : SymbolNamed(loaded, symbol.Name);
            if (copy is null)
            {
                transaction.RollBack();
                Notes.Add($"«{symbol.FamilyName}»: la copia «{plan.CopyName}» no se pudo cargar con el tipo «{symbol.Name}»; se usa la etiqueta tal cual.");
                return symbol;
            }
            transaction.Commit();
            plan.Use = copy;
        }
        catch (Exception ex)
        {
            Notes.Add($"«{symbol.FamilyName}»: no se pudo cargar la copia «{plan.CopyName}» ({ex.Message}); se usa la etiqueta tal cual.");
        }
        return plan.Use;
    }

    /// <summary>Deletes the temporary copies written to disk.</summary>
    public void Dispose()
    {
        if (_folder is null) return;
        try { Directory.Delete(_folder, true); } catch (Exception) { /* a temporary file left behind is harmless */ }
        _folder = null;
    }

    /// <summary>
    /// The "text size" parameter (writable, in feet) of the types used by the labels and texts of the family; if none can
    /// be identified, of every type that has one.
    /// </summary>
    private static List<Parameter> TextSizes(Document familyDoc)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var element in new FilteredElementCollector(familyDoc).WhereElementIsNotElementType())
            if (element is TextElement text) used.Add(text.GetTypeId().ToString());
        var sizes = new List<Parameter>();
        foreach (var type in new FilteredElementCollector(familyDoc).WhereElementIsElementType())
        {
            if (used.Count > 0 && !used.Contains(type.Id.ToString())) continue;
            Parameter? p = type.get_Parameter(BuiltInParameter.TEXT_SIZE);
            if (p is null || p.IsReadOnly || p.StorageType != StorageType.Double) continue;
            if (p.AsDouble() > 0) sizes.Add(p);
        }
        return sizes;
    }

    private Family? FindFamily(string name)
        => new FilteredElementCollector(_doc).OfClass(typeof(Family)).Cast<Family>()
            .FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.Ordinal));

    private FamilySymbol? SymbolNamed(Family family, string name)
    {
        var symbols = family.GetFamilySymbolIds().Select(id => _doc.GetElement(id)).OfType<FamilySymbol>().ToList();
        return symbols.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.Ordinal)) ?? (symbols.Count == 1 ? symbols[0] : null);
    }

    /// <summary>Loading the copy again (same name) replaces it; the original family is never involved.</summary>
    private sealed class OverwriteFamily : IFamilyLoadOptions
    {
        public bool OnFamilyFound(bool familyInUse, out bool overwriteParameterValues)
        {
            overwriteParameterValues = true;
            return true;
        }

        public bool OnSharedFamilyFound(Family sharedFamily, bool familyInUse, out FamilySource source, out bool overwriteParameterValues)
        {
            source = FamilySource.Family;
            overwriteParameterValues = true;
            return true;
        }
    }
}
