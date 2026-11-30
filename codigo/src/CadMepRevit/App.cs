using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;
using CadMepRevit.Commands;

namespace CadMepRevit;

/// <summary>
/// Botones de CAD-REV (del plano CAD a Revit). La pestaña única «RevitAutomation» (src\RevitAutomation) los pone en su
/// desplegable «CAD-REV». Este DLL ya no crea pestaña propia.
/// </summary>
public static class CadRevRibbon
{
    public const string Name = "CAD-REV";

    /// <summary>
    /// Los cinco botones, uno por instalación. <paramref name="assemblyPath"/> es el DLL que contiene los comandos
    /// (<paramref name="commands"/>: tuberías, conductos, bandejas, luminarias y equipos) y la clase de disponibilidad.
    /// <paramref name="texts"/> da, en el mismo orden, el nombre y las descripciones corta y larga en el idioma de Revit;
    /// <paramref name="steps"/> (pasos comunes) se añade a cada descripción larga. Los textos están en
    /// src\RevitAutomation\RibbonTexts.cs.
    /// </summary>
    public static IReadOnlyList<PushButtonData> Buttons(string assemblyPath, IReadOnlyList<Type> commands, string availabilityClass,
        IReadOnlyList<(string Text, string Tip, string What)> texts, string steps)
    {
        if (commands.Count != 5) throw new ArgumentException("Hacen falta los cinco comandos de CAD-REV.", nameof(commands));
        if (texts.Count != 5) throw new ArgumentException("Hacen falta los textos de los cinco botones de CAD-REV.", nameof(texts));
        // Un botón por instalación, sin campos ni medidas: cada uno lee el plano y modela solo lo suyo. El antiguo
        // «Modelar desde CAD» (ModelFromCadCommand, todo a la vez) y los comandos anteriores (ImportCadCommand,
        // HelpCommand) siguen en el código pero no se muestran en la cinta.
        PushButtonData Button(int i, string id, string icon, Color color) =>
            new(id, texts[i].Text, assemblyPath, commands[i].FullName)
            {
                ToolTip = texts[i].Tip,
                LongDescription = texts[i].What + " " + steps,
                AvailabilityClassName = availabilityClass,
                LargeImage = Icon(icon, color, 32),
                Image = Icon(icon, color, 16)
            };
        return new[]
        {
            Button(0, "CadMep_ModelPipes", "TUB", Color.FromRgb(0x1F, 0x6F, 0xC5)),
            Button(1, "CadMep_ModelDucts", "CON", Color.FromRgb(0x6A, 0x3D, 0xB8)),
            Button(2, "CadMep_ModelTrays", "BAN", Color.FromRgb(0xD3, 0x6B, 0x00)),
            Button(3, "CadMep_ModelLighting", "LUM", Color.FromRgb(0xC9, 0xA2, 0x00)),
            Button(4, "CadMep_ModelEquipment", "PCI", Color.FromRgb(0xC0, 0x39, 0x2B)),
        };
    }

    /// <summary>Icono sencillo generado en memoria (sin archivos de imagen externos).</summary>
    public static BitmapSource Icon(string text, Color color, int size)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRoundedRectangle(new SolidColorBrush(color), null, new Rect(0, 0, size, size), size / 6.0, size / 6.0);
            var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
                text.Length > 2 ? size * 0.36 : size * 0.6, Brushes.White, 1.0);
            dc.DrawText(ft, new Point((size - ft.Width) / 2, (size - ft.Height) / 2));
        }
        var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        bmp.Freeze();
        return bmp;
    }
}
