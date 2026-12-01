# familias_uniones — fallback fitting families

**English** · [Español](LEEME.md)

The installer copies the `.rfa` files in this folder into the add-in's `Familias` folder. CAD-REV uses them as the **last-resort library** for elbows, tees, crosses and transitions when neither the project nor the office libraries have any (otherwise Revit cannot create the fittings).

## Why the files are not in Git

They are families from the **Autodesk Revit content library** (Spanish metric library), so they are Autodesk's property and are not covered by this project's MIT licence. They are excluded by the root `.gitignore` (`codigo/familias_uniones/*.rfa`). See [Intellectual property](../../docs/en/08-intellectual-property.md).

## What must be here before running `CREAR_INSTALADOR.cmd`

If any are missing, `crear_instalador.ps1` looks for them and copies them here. It searches the `-Familias` folder, the `REVITAUTOMATION_FAMILIAS` variable and the installed Revit libraries. If it does not find one, it warns and creates the installer without it. The original set is:

| File | Fitting |
|---|---|
| `M_Codo - Genérico.rfa` | Generic pipe elbow |
| `M_Te - Genérica.rfa` | Generic pipe tee |
| `M_Cruz - Genérica.rfa` | Generic pipe cross |
| `M_Transición - Genérica.rfa` | Generic pipe transition |
| `M_Codo rectangular - Radio 1.rfa` | Rectangular duct elbow |
| `M_Te rectangular - Recto.rfa` | Rectangular duct tee |
| `M_Cruz rectangular -  Recta.rfa` | Rectangular duct cross (note the two spaces) |
| `M_Transición rectangular - Ángulo 2.rfa` | Rectangular duct transition |
| `M_Codo redondo 1.rfa` | Round duct elbow |
| `M_Te redonda - Recto.rfa` | Round duct tee |
| `M_Cruz redonda - Recto.rfa` | Round duct cross |
| `M_Transición redonda - Ángulo.rfa` | Round duct transition |

## How to get them

Revit 2023–2027 does not install them, and the «Spain» content pack from the Autodesk Account does not include them either. You get them **from inside Revit**, once. Full instructions: [Download and installation § 2.4](../../docs/en/02-installation.md#24-getting-the-12-fitting-families). In short:

1. In the **oldest Revit version** you will use: **File › New › Project** (template **None**, **Metric**).
2. **Insert › Load Autodesk Family** → search for and load the 12.
3. **File › Save As › Library › Family** → **«All families»** → an empty folder.
4. `CREAR_INSTALADOR.cmd -Familias '<that folder>'` copies them here. To avoid giving it again, put the folder in the `REVITAUTOMATION_FAMILIAS` variable.

**Equivalent families** with other names also work: CAD-REV recognises fitting families by the meaning of their name (`Core/FittingNames.cs`) and checks their category and part type when loading them.

Then create the installer: [Download and installation § 2.5](../../docs/en/02-installation.md#25-creating-the-installer).
