# Conductos: reducciones a doble línea, cambio de alto y capas redondas (29-11-2026)

## 1. Motivo

En la oficina las reducciones de conductos no salían bien. Se revisó la sección de conductos con un plano sintético
**a doble línea** (como los de climatización), en el analizador fuera de Revit y en Revit 2027.4 con la plantilla mecánica.

## 2. Plano de prueba `ejemplos/conductos/conductos_dificiles.dxf`

Lo genera `tests/CadMepRevit.Tests/DuctCaseTests.cs`: bordes a inglete, reducciones dibujadas como trapecio de 300 mm,
rótulos «600x300» y «Ø300» en una capa común de textos (`CLIMA_TEXTOS`). Capas `CLIMA_IMPULSION` (rectangular) y
`CLIMA_REDONDO`.

| Caso | Antes (Revit 2027.4) | Ahora (Revit 2027.4) |
|---|---|---|
| 1 Codo 90° 600x300 | Creado | Creado |
| 2 Reducción concéntrica 600x300 → 400x300 | Creada | Creada |
| 3 Reducción EXCÉNTRICA (un lado recto) | Tramo de 400 TORCIDO 100 mm en 3 m; «failed to insert transition» | Los dos conductos rectos; reducción excéntrica creada |
| 4 Cambio solo de alto 400x300 → 400x200 | Un solo conducto de 6 m, todo 400x200 (alto SUPUESTO de la capa) | Partido entre los rótulos; reducción creada |
| 5 Rectangular → redondo 400x300 → Ø300 | Creada («M_Transición de rectangular a redondo») | Igual |
| 6 Codo con cambio de tamaño 600 → 400 | Creado | Igual |
| 7 Te con reducción del principal 800 → 500 | Te y reducción creadas | Igual |
| 8 Reducción a 250 mm de un codo | El trozo de 250 mm se toma por cuerpo de pieza: codo 600 → 400 | Igual (ver 5) |
| 9 Codo 45° | Creado | Igual |
| 10 Giro de 135° | Dos codos de 67,5° | Igual |
| 11 Redondo Ø300 → Ø200 + codo | El tramo sin rótulo tras el codo salía RECTANGULAR (y su codo) | Todo redondo («M_Codo redondo») |

Resultado: 7 codos, 1 te y 7 reducciones creadas, 0 fallidas (antes 5 reducciones y 1 fallida).

## 3. Cambios

1. **Reducción excéntrica** (`OutlineDetector`, unión de extremos enfrentados): si el otro eje está desplazado de lado
   (más que la tolerancia), cada eje sigue RECTO y los dos extremos quedan a la misma altura del recorrido, separados lo
   que se desplaza el eje. Antes el extremo del tramo corto se llevaba al eje del largo y el tramo entero se torcía.
   `NetworkBuilder.LinkEccentricEnds` junta esos dos extremos libres en un encuentro (tramos paralelos y enfrentados,
   de distinto ancho, a la misma altura ±tolerancia y desplazados como mucho la mitad de la diferencia de anchos) y
   `Classify` lo hace transición. Revit 2027 crea la reducción excéntrica con la familia del tipo. Vale también para
   tuberías a doble línea.
2. **Cambio de medida que solo dicen los rótulos** (`AutoPlanner.SplitAtLabelChanges`, solo botón Conductos): si un
   tramo tiene rótulos de dos medidas y los de cada medida están a un lado (sin mezclarse a lo largo del eje), se parte a
   mitad entre ellos (`NetworkBuilder.SplitSegment`). Después cada trozo toma su rótulo y queda una reducción. Con tres
   medidas o rótulos mezclados, como antes (contradictorios, no se aplican).
3. **Capas de conductos redondos** (`AutoPlanner.LooksRoundDuct`): además de las piezas y de los rótulos de su capa, si
   no hay ninguno cuentan los rótulos de tamaño de cualquier capa a menos de 600 mm (`RoundDuctLabelNearMm`) de sus líneas.
4. **Analizador** `tests/CadMepRevit.PlanComparison/Analizar-Codos.ps1 -Boton Tuberias|Conductos|Bandejas`: tramos con su
   medida y su origen, codos, reducciones (con la separación de sus extremos), huecos y encuentros no admitidos.

## 4. Verificación

| Comprobación | Resultado | Dónde |
|---|---|---|
| Compilación 2023–2027 | 0 errores, 0 avisos | Fuera de Revit |
| Pruebas del motor | 416 superadas (nuevas: reducción concéntrica, excéntrica recta, partir tramo); la de la excéntrica falla sin la corrección | Fuera de Revit |
| Comparación de planes (todos los ejemplos, los cinco botones) | Solo cambia `conductos_dificiles.dxf` (casos 3, 4 y 11); los otros 119 casos idénticos | Fuera de Revit |
| `conductos_dificiles.dxf`, botón Conductos | 7 codos, 1 te, 7 reducciones, 0 fallidas; excéntrica con un lado recto en planta | Revit 2027.4 (plantilla mecánica) |

## 5. Pendiente

- Planos reales y Revit 2023–2026.
- Caso 8: un trozo de conducto de menos de 3 × su ancho entre una reducción y un codo se toma por cuerpo de pieza
  (`NetworkBuilder.StubLimit`) y queda un codo con cambio de tamaño. Revit lo crea; si en obra el trozo importa, habrá
  que distinguirlo de los cuerpos de pieza.
- El alto de los conductos sin rótulo sigue siendo el de la capa (SUPUESTO, 200 mm).
