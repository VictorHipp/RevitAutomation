# familias_uniones — familias de uniones de reserva

[English](README.md) · **Español**

El instalador copia los `.rfa` de esta carpeta en la carpeta `Familias` del complemento. CAD-REV los usa como **última biblioteca** para codos, tes, cruces y transiciones cuando ni el proyecto ni las bibliotecas de la oficina tienen ninguna (si no, Revit no puede crear las uniones).

## Por qué no están en Git

Son familias de la **biblioteca de contenido de Autodesk Revit** (biblioteca métrica de España): pertenecen a Autodesk y no están cubiertas por la licencia MIT de este proyecto. El `.gitignore` de la raíz las excluye (`codigo/familias_uniones/*.rfa`). Vea [Propiedad intelectual](../../docs/es/08-propiedad-intelectual.md).

## Qué tiene que haber aquí antes de ejecutar `CREAR_INSTALADOR.cmd`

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

## Cómo conseguirlas

Revit 2023–2027 no las instala, y el paquete de contenido «España» de la cuenta de Autodesk tampoco las trae. Se consiguen **desde Revit**, una sola vez. Instrucciones completas: [Descarga e instalación § 2.4](../../docs/es/02-instalacion.md#24-conseguir-las-12-familias-de-uniones). En resumen:

1. En la **versión de Revit más antigua** que vaya a usar: **Archivo › Nuevo › Proyecto** (plantilla **Ninguno**, **Métrico**).
2. **Insertar › Cargar familia de Autodesk** → busque y cargue las 12.
3. **Archivo › Guardar como › Biblioteca › Familia** → **«Todas las familias»** → una carpeta vacía.
4. `CREAR_INSTALADOR.cmd -Familias '<esa carpeta>'` las copia aquí. Para no indicarla más, ponga la carpeta en la variable `REVITAUTOMATION_FAMILIAS`.

También valen **familias equivalentes** con otros nombres: CAD-REV reconoce las familias de unión por el significado de su nombre (`Core/FittingNames.cs`) y comprueba su categoría y su tipo de pieza al cargarlas.

Después, genere el instalador: [Descarga e instalación § 2.5](../../docs/es/02-instalacion.md#25-crear-el-instalador).
