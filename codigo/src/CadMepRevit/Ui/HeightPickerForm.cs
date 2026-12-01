using System.Drawing;
using System.Windows.Forms;
using Autodesk.Revit.DB;
using Form = System.Windows.Forms.Form;
using Control = System.Windows.Forms.Control;

namespace CadMepRevit.Ui;

/// <summary>
/// «No hay forjado encima»: sin forjado no se puede seguir el techo, así que se pregunta el nivel y la altura de las
/// redes sin cota en el plano: a la cota a la que está el CAD en Revit o a una altura sobre el nivel. Ver
/// ESPEC_PROYECTOS_INICIADOS (altura sin forjado).
/// </summary>
public sealed class HeightPickerForm : Form
{
    private readonly ComboBox _levels = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly RadioButton _atCad = new() { AutoSize = true };
    private readonly RadioButton _atHeight = new() { AutoSize = true, Text = "A esta altura del eje sobre el nivel:" };
    private readonly NumericUpDown _height = new() { Minimum = -20000, Maximum = 50000, Increment = 50, Width = 90, DecimalPlaces = 0 };
    private readonly IReadOnlyList<(string Name, ElementId Id, double ElevationFt)> _levelList;
    private readonly Func<int, double?> _cadAboveLevelMm;

    public (string Name, ElementId Id, double ElevationFt) ChosenLevel => _levelList[Math.Max(0, _levels.SelectedIndex)];
    /// <summary>Altura del eje sobre el nivel elegido (mm).</summary>
    public double HeightMm => _atCad.Checked && _cadAboveLevelMm(_levels.SelectedIndex) is double c ? c : (double)_height.Value;
    public bool AtCad => _atCad.Checked && _atCad.Enabled;

    /// <param name="cadAboveLevelMm">Cota del CAD elegido sobre cada nivel de la lista (null si no se sabe).</param>
    public HeightPickerForm(string levelName, IReadOnlyList<(string Name, ElementId Id, double ElevationFt)> levels,
                            int selectedLevel, Func<int, double?> cadAboveLevelMm, bool atCadBefore, double heightBefore)
    {
        _levelList = levels;
        _cadAboveLevelMm = cadAboveLevelMm;
        Text = "CAD-REV · No hay forjado encima: ¿a qué altura modelar?";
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
            AutoSize = true, MaximumSize = new Size(540, 0), Margin = new Padding(3, 3, 3, 9),
            Text = $"Encima del nivel '{levelName}' no hay ningún forjado (ni en el proyecto ni en los vínculos), así que las redes " +
                   "no pueden ir bajo el techo. Elija el nivel y la altura a la que se modelan las que no tienen cota ni pendiente " +
                   "en el plano (lo que el plano fija se conserva)."
        });
        var levelRow = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, AutoSize = true, WrapContents = false };
        levelRow.Controls.Add(new Label { AutoSize = true, Text = "Nivel:", Margin = new Padding(3, 7, 3, 3) });
        foreach (var l in levels) _levels.Items.Add(l.Name);
        _levels.SelectedIndex = Math.Clamp(selectedLevel, 0, levels.Count - 1);
        levelRow.Controls.Add(_levels);
        layout.Controls.Add(levelRow);

        layout.Controls.Add(_atCad);
        var row = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        row.Controls.Add(_atHeight);
        row.Controls.Add(_height);
        row.Controls.Add(new Label { AutoSize = true, Text = "mm", Margin = new Padding(3, 7, 3, 3) });
        layout.Controls.Add(row);
        layout.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new Size(540, 0), ForeColor = SystemColors.GrayText,
            Text = "Con «a la cota del CAD» las redes quedan en el mismo plano que el CAD vinculado, y se ven en la planta sin cambiar el rango de vista. " +
                   "Lo elegido se recuerda mientras Revit siga abierto."
        });
        _height.Value = (decimal)Math.Clamp(heightBefore, -20000, 50000);
        void Sync()
        {
            var c = _cadAboveLevelMm(_levels.SelectedIndex);
            _atCad.Enabled = c is not null;
            _atCad.Text = c is double v ? $"A la cota a la que está el CAD en Revit ({v:0} mm sobre el nivel)"
                                        : "A la cota del CAD (no disponible: el plano no está vinculado o importado en el proyecto)";
            if (!_atCad.Enabled && _atCad.Checked) _atHeight.Checked = true;
            _height.Enabled = _atHeight.Checked;
        }
        _atCad.Checked = atCadBefore;
        _atHeight.Checked = !atCadBefore;
        _levels.SelectedIndexChanged += (_, _) => Sync();
        _atHeight.CheckedChanged += (_, _) => Sync();
        _atCad.CheckedChanged += (_, _) => Sync();
        Sync();

        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, Margin = new Padding(0, 9, 0, 0) };
        var ok = new Button { Text = "Aceptar", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancelar", AutoSize = true, DialogResult = DialogResult.Cancel };
        buttons.Controls.AddRange(new Control[] { ok, cancel });
        layout.Controls.Add(buttons);
        Controls.Add(layout);
        AcceptButton = ok;
        CancelButton = cancel;
    }
}
