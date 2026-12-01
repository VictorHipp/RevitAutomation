# familias_uniones — familias de uniones de reserva

[English](README.md) · **Español**

El instalador copia los `.rfa` de esta carpeta en la carpeta `Familias` del complemento. CAD-REV los usa como **última biblioteca** para codos, tes, cruces y transiciones cuando ni el proyecto ni las bibliotecas de la oficina tienen ninguna. Son **opcionales**: con la plantilla Sistemas de Revit no hacen falta.

## Por qué no están en Git

Son familias de la **biblioteca de contenido de Autodesk Revit** (biblioteca métrica de España): pertenecen a Autodesk y no están cubiertas por la licencia MIT de este proyecto. El `.gitignore` de la raíz las excluye (`codigo/familias_uniones/*.rfa`). Vea [Propiedad intelectual](../../docs/es/08-propiedad-intelectual.md).

## Las 12 que busca `CREAR_INSTALADOR.cmd`

Si falta alguna, `crear_instalador.ps1` la busca y la copia aquí. Busca en la carpeta `-Familias`, en la variable `REVITAUTOMATION_FAMILIAS` y en las bibliotecas de Revit instaladas. Si no la encuentra, avisa y crea el instalador sin ella. El juego original es:

| Archivo | Pieza |
|---|---|
| `M_Codo - Genérico.rfa` | Codo genérico de tubería |
| `M_Te - Genérica.rfa` | Te genérica de tubería |
| `M_Cruz - Genérica.rfa` | Cruz genérica de tubería |
| `M_Transición - Genérica.rfa` | Transición genérica de tubería |
| `M_Codo rectangular - Radio 1.rfa` | Codo de conducto rectangular |
| `M_Te rectangular - Recto.rfa` | Te de conducto rectangular |
| `M_Cruz rectangular -  Recta.rfa` | Cruz de conducto rectangular (ojo: dos espacios) |
| `M_Transición rectangular - Ángulo 2.rfa` | Transición de conducto rectangular |
| `M_Codo redondo 1.rfa` | Codo de conducto redondo |
| `M_Te redonda - Recto.rfa` | Te de conducto redondo |
| `M_Cruz redonda - Recto.rfa` | Cruz de conducto redondo |
| `M_Transición redonda - Ángulo.rfa` | Transición de conducto redondo |

## ¿Hacen falta?

**Normalmente, no.** Si el proyecto se crea con la plantilla **Sistemas** de Autodesk (viene con Revit), ya trae las uniones de tubería, conducto, bandeja y tubo, y CAD-REV usa esas. Estas familias solo sirven de reserva para proyectos sin ninguna unión. Revit 2023–2027 no las instala como archivos y el paquete de contenido «España» de la cuenta de Autodesk tampoco las trae.

Instrucciones completas, con la tabla de qué trae cada plantilla: [Descarga e instalación § 2.4](../../docs/es/02-instalacion.md#24-uniones-plantilla-sistemas-y-familias-opcionales). Si quiere tenerlas:

1. Abra un proyecto creado con la plantilla **Sistemas**, mejor en la **versión de Revit más antigua** que vaya a usar.
2. **Archivo › Guardar como › Biblioteca › Familia** → **«Todas las familias»** → una carpeta vacía.
3. Copie aquí las familias de unión. `CREAR_INSTALADOR.cmd -Familias '<carpeta>'` solo copia por su nombre exacto las 12 de la tabla; las de las plantillas actuales tienen otros nombres (por ejemplo `M_Codo - Soldado - Genérico`) y se copian a mano. El instalador incluye **todos** los `.rfa` de esta carpeta.

CAD-REV reconoce las familias de unión por el significado de su nombre, en español o en inglés (`Core/FittingNames.cs`), y comprueba su categoría y su tipo de pieza al cargarlas.

Después, genere el instalador: [Descarga e instalación § 2.5](../../docs/es/02-instalacion.md#25-crear-el-instalador).
