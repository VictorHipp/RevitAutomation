using System.Drawing;
using System.Windows.Forms;
using CadMepRevit.Core;
using Form = System.Windows.Forms.Form;
using Control = System.Windows.Forms.Control;

namespace CadMepRevit.Ui;

/// <summary>
/// «¿Qué planta del plano?»: el CAD trae varias plantas dibujadas en el mismo espacio modelo. Se elige una (o «Todas»,
/// si son partes de la misma planta) y dónde colocarla: donde está dibujada o encima de la planta que está sobre el
/// edificio en Revit (alineada por los ejes o el marco). Ver DrawingFloors y ESPEC_PROYECTOS_INICIADOS, apartado 5.
/// </summary>
public sealed class FloorPickerForm : Form
{
    private readonly ListBox _list = new() { Width = 560, Height = 170, IntegralHeight = false };
    private readonly RadioButton _asDrawn = new() { AutoSize = true, Text = "Donde está dibujada en el CAD (el vínculo ya está movido para esta planta)" };
    private readonly RadioButton _aligned = new() { AutoSize = true, Text = "Encima de la planta que está sobre el edificio en Revit:" };
    private readonly ComboBox _reference = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly IReadOnlyList<DrawingGroup> _floors;

    /// <summary>Planta elegida; null = todas.</summary>
    public DrawingGroup? Selected { get; private set; }
    /// <summary>Colocar alineada encima de <see cref="Reference"/>.</summary>
    public bool Aligned => _aligned.Checked;
    public DrawingGroup? Reference => _reference.SelectedIndex >= 0 ? _floors[_reference.SelectedIndex] : null;

    public FloorPickerForm(string cadFile, string levelName, IReadOnlyList<DrawingGroup> floors, int otherDrawings,
                           DrawingGroup? proposed, bool alignedBefore, DrawingGroup? referenceBefore)
    {
        _floors = floors;
        Text = "CAD-REV · ¿Qué planta del plano va en este nivel?";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = new Font("Segoe UI", 9F);
        Padding = new Padding(12);

        var layout = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        layout.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new Size(560, 0), Margin = new Padding(3, 3, 3, 9),
            Text = $"El plano '{cadFile}' tiene {floors.Count} plantas dibujadas" +
                   (otherDrawings > 0 ? $" y {otherDrawings} dibujos aparte (esquemas, leyendas, cuadros…), que no se modelan" : "") +
                   $". Elija la planta que va en el nivel '{levelName}'" +
                   (proposed != null ? $" (propuesta: '{proposed.Name}', por su nombre)." : ".")
        });
        foreach (var f in floors) _list.Items.Add($"{f.Name}   ({f.Segments} líneas, {f.Blocks} bloques)");
        _list.Items.Add("Todas: son partes de la misma planta");
        _list.SelectedIndex = proposed != null ? floors.ToList().IndexOf(proposed) : 0;
        layout.Controls.Add(_list);

        var place = new GroupBox { Text = "Dónde colocarla", AutoSize = true, Margin = new Padding(3, 9, 3, 3), Padding = new Padding(9) };
        var inner = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Dock = DockStyle.Fill };
        inner.Controls.Add(_asDrawn);
        var row = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        row.Controls.Add(_aligned);
        row.Controls.Add(_reference);
        inner.Controls.Add(row);
        inner.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new Size(540, 0), ForeColor = SystemColors.GrayText,
            Text = "Use la segunda si el CAD está vinculado una sola vez para todo el edificio: la planta elegida se lleva encima de la " +
                   "de referencia alineándola por los ejes de la rejilla o por su marco."
        });
        place.Controls.Add(inner);
        layout.Controls.Add(place);
        foreach (var f in floors) _reference.Items.Add(f.Name);
        var refIdx = referenceBefore != null ? floors.ToList().IndexOf(referenceBefore) : -1;
        if (refIdx < 0) refIdx = floors.ToList().FindIndex(f => f.Order == 0);
        _reference.SelectedIndex = refIdx >= 0 ? refIdx : 0;
        _aligned.Checked = alignedBefore;
        _asDrawn.Checked = !alignedBefore;
        void Sync()
        {
            bool all = _list.SelectedIndex == floors.Count;
            place.Enabled = !all;
            _reference.Enabled = _aligned.Checked;
        }
        _aligned.CheckedChanged += (_, _) => Sync();
        _list.SelectedIndexChanged += (_, _) => Sync();
        Sync();

        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, Margin = new Padding(0, 9, 0, 0) };
        var ok = new Button { Text = "Aceptar", AutoSize = true };
        var cancel = new Button { Text = "Cancelar", AutoSize = true, DialogResult = DialogResult.Cancel };
        buttons.Controls.AddRange(new Control[] { ok, cancel });
        layout.Controls.Add(buttons);
        Controls.Add(layout);
        AcceptButton = ok;
        CancelButton = cancel;
        ok.Click += (_, _) =>
        {
            if (_list.SelectedIndex < 0) return;
            Selected = _list.SelectedIndex < floors.Count ? floors[_list.SelectedIndex] : null;
            DialogResult = DialogResult.OK;
            Close();
        };
        _list.DoubleClick += (_, _) => ok.PerformClick();
    }
}
