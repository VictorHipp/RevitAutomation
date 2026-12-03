using Autodesk.Revit.DB;
using CadMepRevit.Core;
using WF = System.Windows.Forms;

namespace CadMepRevit.Ui;

/// <summary>
/// ISO-REV: qué isométrico del plano se modela (con lo que se ha leído de él), en qué niveles se repite y con
/// qué giro se modela (después se gira libremente con Girar de Revit).
/// </summary>
internal sealed class IsometricForm : WF.Form
{
    private readonly WF.ListBox _views = new() { Dock = WF.DockStyle.Fill, IntegralHeight = false };
    private readonly WF.TextBox _details = new() { Dock = WF.DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = WF.ScrollBars.Vertical };
    private readonly WF.CheckedListBox _levels = new() { Dock = WF.DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
    private readonly WF.ComboBox _rotation = new() { DropDownStyle = WF.ComboBoxStyle.DropDownList, Width = 90 };
    private readonly List<IsoView> _isoViews;
    private readonly List<Level> _levelList;

    internal IsoView? SelectedView => _views.SelectedIndex >= 0 ? _isoViews[_views.SelectedIndex] : null;
    internal List<Level> SelectedLevels => _levels.CheckedIndices.Cast<int>().Select(i => _levelList[i]).ToList();
    internal double RotationDegrees => _rotation.SelectedIndex * 90.0;

    internal IsometricForm(List<IsoView> views, List<Level> levels, ElementId activeLevel, string fileName, string title)
    {
        _isoViews = views;
        _levelList = levels;
        Text = title + " · " + fileName;
        Width = 1000;
        Height = 640;
        StartPosition = WF.FormStartPosition.CenterScreen;
        MinimizeBox = false;
        AutoScaleMode = WF.AutoScaleMode.Dpi;

        var header = new WF.Label
        {
            Dock = WF.DockStyle.Top,
            Height = 92,
            Padding = new WF.Padding(10),
            Text = $"El plano tiene {views.Count} isométrico(s) de esta instalación. Elija cuál modelar y en qué niveles. Si el isométrico tiene rejilla de " +
                   "coordenadas («X=…», «Y=…»), se coloca solo en su sitio de la planta (sobre el plano de planta vinculado, si está). Si no, " +
                   "haga clic en su bajante o montante sobre el isométrico del CAD (en cualquier punto de ella) o donde vaya en la planta. La red queda " +
                   "seleccionada para moverla (DE) y girarla (Ctrl + rueda) con el ratón si hace falta.\n" +
                   "Las cotas salen de los textos del isométrico («z=», «h=», «2 %», «Ø»): las alturas son respecto al suelo de cada nivel."
        };

        foreach (var v in views)
            _views.Items.Add($"{v.Title}  ·  {v.Pipes.Count} tramos, {v.TotalLengthMm / 1000:0.0} m, " +
                             $"{(v.HasStack ? string.Join("/", v.Stacks.Select(s => s.Name)) : "sin bajante")}, {v.Fixtures.Count} aparatos" +
                             (v.Grid is not null ? ", con coordenadas" : ""));
        _views.SelectedIndexChanged += (_, _) => ShowDetails();

        for (int i = 0; i < levels.Count; i++)
        {
            _levels.Items.Add($"{levels[i].Name}  ({levels[i].ProjectElevation * 304.8 / 1000:0.00} m)");
            if (levels[i].Id.Equals(activeLevel)) _levels.SetItemChecked(i, true);
        }
        foreach (var r in new[] { "0°", "90°", "180°", "270°" }) _rotation.Items.Add(r);
        _rotation.SelectedIndex = 0;

        var left = new WF.SplitContainer { Dock = WF.DockStyle.Fill, Orientation = WF.Orientation.Horizontal, SplitterDistance = 160 };
        left.Panel1.Controls.Add(_views);
        left.Panel1.Controls.Add(new WF.Label { Text = "Isométricos del plano:", Dock = WF.DockStyle.Top, Height = 20 });
        left.Panel2.Controls.Add(_details);
        left.Panel2.Controls.Add(new WF.Label { Text = "Lo que se ha leído (revise lo SUPUESTO):", Dock = WF.DockStyle.Top, Height = 20 });

        var right = new WF.Panel { Dock = WF.DockStyle.Right, Width = 260, Padding = new WF.Padding(8) };
        var rotationRow = new WF.FlowLayoutPanel { Dock = WF.DockStyle.Bottom, Height = 34 };
        rotationRow.Controls.Add(new WF.Label { Text = "Giro inicial:", AutoSize = true, Padding = new WF.Padding(0, 6, 0, 0) });
        rotationRow.Controls.Add(_rotation);
        right.Controls.Add(_levels);
        right.Controls.Add(new WF.Label { Text = "Niveles donde se repite (misma posición):", Dock = WF.DockStyle.Top, Height = 34 });
        right.Controls.Add(rotationRow);

        var ok = new WF.Button { Text = "Colocar", AutoSize = true };
        ok.Click += (_, _) =>
        {
            if (SelectedView is null) { WF.MessageBox.Show(this, "Elija un isométrico de la lista.", Text); return; }
            if (_levels.CheckedIndices.Count == 0) { WF.MessageBox.Show(this, "Marque al menos un nivel.", Text); return; }
            DialogResult = WF.DialogResult.OK;
            Close();
        };
        var cancel = new WF.Button { Text = "Cancelar", AutoSize = true, DialogResult = WF.DialogResult.Cancel };
        var actions = new WF.FlowLayoutPanel { Dock = WF.DockStyle.Bottom, Height = 46, FlowDirection = WF.FlowDirection.RightToLeft, Padding = new WF.Padding(6) };
        actions.Controls.Add(ok);
        actions.Controls.Add(cancel);

        Controls.Add(left);
        Controls.Add(right);
        Controls.Add(actions);
        Controls.Add(header);
        AcceptButton = ok;
        CancelButton = cancel;
        if (views.Count > 0) _views.SelectedIndex = 0;
    }

    private void ShowDetails()
    {
        if (SelectedView is not { } v) { _details.Text = ""; return; }
        var lines = new List<string>
        {
            $"Capa: {v.Layer} ({MepKinds.Label(v.Kind)}{(v.Gravity ? ", por gravedad: pendiente hacia la bajante" : "")})" + (v.Material.Length > 0 ? $"; material {v.Material}" : ""),
            $"Tramos: {v.Pipes.Count} ({v.TotalLengthMm / 1000:0.00} m); medidas: {string.Join(", ", v.Pipes.Where(p => p.DiameterMm is not null).Select(p => p.HeightMm is double h ? $"{p.DiameterMm:0}x{h:0}" : $"Ø{p.DiameterMm:0}").Distinct().OrderBy(s => s))}",
            v.Grid is not null ? $"Colocación: sola, por la {v.Grid.Describe()} (el giro inicial no se usa)." : "Colocación: con un clic en la bajante (sin rejilla de coordenadas).",
            "Bajantes: " + (v.HasStack ? string.Join(", ", v.Stacks.Select(s => $"{s.Name} Ø{s.DiameterMm?.ToString("0") ?? "?"} (llegada a {s.Point.Z:0} mm){(s.PositionEstimated ? ", posición a fijar con un clic" : "")}")) : "ninguna (se coloca por la salida)"),
        };
        lines.AddRange(v.Fixtures.Select(f => $"Aparato {f.Name}: Ø{f.DiameterMm?.ToString("0") ?? "?"}, desagüe a {f.Point.Z:0} mm"));
        lines.AddRange(v.Notes.Distinct().Select(n => "• " + n));
        lines.AddRange(v.Assumed.Distinct().Select(a => "• SUPUESTO: " + a));
        _details.Text = string.Join(Environment.NewLine, lines);
    }
}
