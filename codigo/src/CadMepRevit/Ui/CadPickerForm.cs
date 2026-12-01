using System.Drawing;
using System.Windows.Forms;
using CadMepRevit.Revit;
using Form = System.Windows.Forms.Form;
using Control = System.Windows.Forms.Control;

namespace CadMepRevit.Ui;

/// <summary>
/// «¿Qué plano modelar?»: lista de los CAD vinculados e importados del proyecto, con su nivel o vista y si se ven en la
/// vista activa, la opción de modelar solo una zona y la de elegir otro archivo. Ver ESPEC_PROYECTOS_INICIADOS, fase 2.
/// </summary>
public sealed class CadPickerForm : Form
{
    private readonly ListView _list = new()
    {
        View = System.Windows.Forms.View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false,
        Width = 760, Height = 240, GridLines = true
    };
    private readonly CheckBox _zone = new()
    {
        AutoSize = true, Text = "Modelar solo una zona: al aceptar, dibuje un rectángulo en la vista (dos clics en esquinas opuestas)",
        Margin = new Padding(3, 9, 3, 3)
    };
    private readonly IReadOnlyList<CadPlacement.ProjectCad> _cads;

    /// <summary>CAD elegido (null si se pulsó «Otro archivo…»).</summary>
    public CadPlacement.ProjectCad? Selected { get; private set; }
    /// <summary>El usuario quiere elegir otro archivo del disco.</summary>
    public bool OtherFile { get; private set; }
    /// <summary>Modelar solo una zona (rectángulo en la vista).</summary>
    public bool Zone => _zone.Checked;

    public CadPickerForm(string buttonTitle, IReadOnlyList<CadPlacement.ProjectCad> cads)
    {
        _cads = cads;
        Text = $"CAD-REV · {buttonTitle}: ¿qué plano modelar?";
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
            AutoSize = true, MaximumSize = new Size(760, 0), Margin = new Padding(3, 3, 3, 9),
            Text = $"Hay {cads.Count} plano(s) CAD en el proyecto. Elija el que quiere modelar: todo se coloca encima de él, aunque esté " +
                   "movido o girado. Si el que quiere no está en la lista (o es un CAD importado cuyo archivo no se encuentra), pulse «Otro archivo…»."
        });

        _list.Columns.Add("Plano", 230);
        _list.Columns.Add("Cómo está", 85);
        _list.Columns.Add("Dónde", 190);
        _list.Columns.Add("Se ve en la vista activa", 140);
        _list.Columns.Add("Archivo", 110);
        foreach (var c in cads)
        {
            var item = new ListViewItem(c.Name);
            item.SubItems.Add(c.Linked ? "Vinculado" : "Importado");
            item.SubItems.Add(c.Where);
            item.SubItems.Add(c.VisibleInActiveView ? "Sí" : "No");
            item.SubItems.Add(c.FileExists ? "Encontrado" : c.Linked ? "No se encuentra" : "Se pedirá");
            if (c.Path != null) item.ToolTipText = c.Path;
            _list.Items.Add(item);
        }
        _list.ShowItemToolTips = true;
        if (_list.Items.Count > 0) _list.Items[0].Selected = true;
        layout.Controls.Add(_list);
        layout.Controls.Add(_zone);

        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, Margin = new Padding(0, 9, 0, 0) };
        var ok = new Button { Text = "Modelar este plano", AutoSize = true };
        var other = new Button { Text = "Otro archivo…", AutoSize = true };
        var cancel = new Button { Text = "Cancelar", AutoSize = true, DialogResult = DialogResult.Cancel };
        buttons.Controls.AddRange(new Control[] { ok, other, cancel });
        layout.Controls.Add(buttons);
        Controls.Add(layout);
        AcceptButton = ok;
        CancelButton = cancel;

        ok.Click += (_, _) => Accept();
        _list.DoubleClick += (_, _) => Accept();
        other.Click += (_, _) => { OtherFile = true; Selected = null; DialogResult = DialogResult.OK; Close(); };
    }

    private void Accept()
    {
        if (_list.SelectedIndices.Count == 0)
        {
            MessageBox.Show(this, "Elija un plano de la lista o pulse «Otro archivo…».", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        Selected = _cads[_list.SelectedIndices[0]];
        OtherFile = false;
        DialogResult = DialogResult.OK;
        Close();
    }
}
