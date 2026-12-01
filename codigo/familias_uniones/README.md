# familias_uniones — fallback fitting families

**English** · [Español](LEEME.md)

The installer copies the `.rfa` files in this folder into the add-in's `Familias` folder. CAD-REV uses them as the **last-resort library** for elbows, tees, crosses and transitions when neither the project nor the office libraries have any. They are **optional**: with Revit's Sistemas template they are not needed.

## Why the files are not in Git

They are families from the **Autodesk Revit content library** (Spanish metric library), so they are Autodesk's property and are not covered by this project's MIT licence. They are excluded by the root `.gitignore` (`codigo/familias_uniones/*.rfa`). See [Intellectual property](../../docs/en/08-intellectual-property.md).

## The 12 that `CREAR_INSTALADOR.cmd` looks for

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

## Are they needed?

**Usually not.** If the project is created from Autodesk's **Sistemas** (Systems) template (it ships with Revit), it already has pipe, duct, cable tray and conduit fittings, and CAD-REV uses those. These families are only a fallback for projects with no fittings at all. Revit 2023–2027 does not install them as files, and the «Spain» content pack from the Autodesk Account does not include them either.

Full instructions, with a table of what each template includes: [Download and installation § 2.4](../../docs/en/02-installation.md#24-fittings-systems-template-and-optional-families). If you want them:

1. Open a project created from the **Sistemas** template, preferably in the **oldest Revit version** you will use.
2. **File › Save As › Library › Family** → **«All families»** → an empty folder.
3. Copy the fitting families here. `CREAR_INSTALADOR.cmd -Familias '<folder>'` only copies the 12 in the table, by exact name; current templates use other names (for example `M_Codo - Soldado - Genérico`), so copy those by hand. The installer includes **every** `.rfa` in this folder.

CAD-REV recognises fitting families by the meaning of their name, in Spanish or English (`Core/FittingNames.cs`), and checks their category and part type when loading them.

Then create the installer: [Download and installation § 2.5](../../docs/en/02-installation.md#25-creating-the-installer).
