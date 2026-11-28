# Diagnóstico de codos de tubería y te de bajante en mitad de tubo (28-11-2026)

## 1. Motivo

En las pruebas en la oficina los codos de tubería no salían bien, y el informe no bastaba para saber por qué. Antes de
cambiar reglas de geometría hace falta saber **qué falla y dónde**. Por eso este cambio no modifica lo que se modela
(salvo el punto 4): añade diagnóstico dentro de Revit, una herramienta para analizar los codos de un plano sin Revit y
la corrección de un fallo encontrado con ella.

## 2. Informe dentro de Revit (`MepBuilder.Fittings.cs`, `MepBuilder.cs`, `ModelReport.cs`)

| Cambio | Para qué |
|---|---|
| Cada línea de codo del DIAGNÓSTICO lleva su **giro** («giro 90°»). | Ver los codos casi rectos o de más de 90°. |
| Cada unión **no creada** lleva entre corchetes: giro, tramos tal como quedaron en Revit (largo y tamaño), riesgo del codo (`ElbowRisks`) y las familias que el tipo tiene para esa unión en sus preferencias de enrutamiento, con su rango de tamaños. | Distinguir «no hay familia», «la familia no cubre ese diámetro», «tramo corto» y «ángulo raro» sin abrir Revit. |
| **Comprobación tras confirmar.** Revit no revisa los errores al cerrar cada subtransacción, sino al confirmar la transacción entera; ahí `WarningDismisser` aplica la solución de Revit, que a veces es borrar la pieza. Ahora, ya confirmado, se comprueba que cada unión contada como creada sigue en el modelo: si no, se descuenta, pasa a «no creada» con el error de Revit que la señalaba, y si queda con un extremo sin conectar se avisa. | Antes el informe podía decir «CREADA» de un codo que ya no existía. |
| `WarningDismisser` anota los elementos que señala cada error de Revit. | Relacionar el error con la unión borrada. |
| En «UNIONES»: cuántas borró Revit al confirmar, cuántas quedan sueltas y los **motivos más frecuentes** de las no creadas. | Ver de un vistazo la causa principal. |

## 3. Analizar los codos sin Revit (`tests/CadMepRevit.PlanComparison/Analizar-Codos.ps1`)

Pasa el plano por el planificador real (`AutoPlanner`, botón Tuberías) con el catálogo simulado de la comparación de planes
y escribe en la consola: recuentos de uniones, giro de los codos por intervalos, codos con riesgo (con su posición),
esquinas sin cerrar y encuentros no admitidos con sus tramos. No guarda nada del plano. Ver `docs/es/06-pruebas.md` § 6.4.

Riesgos (`Core/ElbowRisks.cs`, orientativos, no cambian el modelado):

| Riesgo | Regla |
|---|---|
| Casi recto | giro < 5° (`NearlyStraightDeg`) |
| Giro de más de 90° | giro > 91° (`SharpTurnDeg`) |
| Tramo corto para la pieza | algún tramo < máx(150 mm, 3 × Ø) (`LegMinMm`, `LegDiameterFactor`) |

## 4. Corrección: bajante en mitad de un tubo sin te (`PipeRisers.AddJunction`)

Con el analizador, el ejemplo sintético `ejemplos/bajantes/red_colgada_*.dxf` mostró una bajante en mitad de un tubo recto
que quedaba «no admitida» («La bajante y los tramos del nudo no forman un codo ni una te…»), aunque los dos trozos del tubo
están alineados. Causa: cuando no había unión previa en ese punto, la lista de extremos era **la misma lista** que la de
tramos contiguos; al añadir la bajante a una se añadía a las dos y la condición «dos tramos contiguos» dejaba de cumplirse.
Ahora se copia la lista y se forma la te (principal: los dos trozos; derivación: la bajante).

## 5. Verificación

| Comprobación | Resultado | Dónde |
|---|---|---|
| Compilación 2023, 2024, 2025, 2026 y 2027 | 0 errores, 0 avisos | Fuera de Revit (API de NuGet) |
| Pruebas del motor | 400 superadas, 0 fallidas (3 nuevas de giro y riesgos, 2 de la te de bajante) | Fuera de Revit |
| Las pruebas de la te de bajante sin la corrección | 2 fallan (detectan el fallo) | Fuera de Revit |
| Comparación de planes antes/después con los DXF de `ejemplos` y `samples` | Solo cambia el plano con bajante: 2 → 3 uniones (la te nueva), 0 cambios geométricos | Fuera de Revit |
| Informe nuevo dentro de Revit | Verificado (ver 7) | Revit 2027.4 |

## 7. Codos de más de 90° y quiebros casi rectos (probado en Revit 2027.4)

Plano sintético `ejemplos/codos/codos_dificiles.dxf` (lo genera `tests/CadMepRevit.Tests/ElbowCaseTests.cs`): 11 casos de
codo difícil. Proyecto con la plantilla española de fontanería (codo «M_Codo - Soldado - Genérico»).

| Caso | Antes | Ahora |
|---|---|---|
| Giro de 135° | Revit lo rechaza: «the angle between them is too small or too large» | Dos codos de 67,5° con 300 mm entre ellos (`NetworkBuilder.SplitSharpTurns`): creados |
| Quiebro de 3° (línea algo torcida) | Revit lo rechaza (mismo mensaje) | Unión directa sin codo (`Classify`: < 5° y mismo ancho → `EnLinea`): enlazados |
| 90°, 45°, 30°, extremos a 8 mm, curva dibujada, cambio de diámetro, saneamiento al 2 % | Creados | Creados (pendiente 2 % → 2 %) |
| Tramos cortos (120 mm con Ø50, 400 mm con Ø160) | «Creados», pero los codos quedan pegados o solapados en 3D | Igual, y el informe los lista en «Codos con riesgo por su geometría» |

Resultado: 11 → 13 codos creados, 2 → 0 no creados. Reglas (constantes con nombre):

- `NetworkBuilder.MaxSingleElbowDeg` = 90,5°: por encima, la esquina se parte en dos codos iguales; no se parte por
  encima de `MaxSplitTurnDeg` = 170° (casi vuelta atrás) ni si algún tramo es más corto que el recorte + `MinLengthMm`.
  Entre los dos codos quedan al menos `SplitTurnMinMm` = 300 mm y 3 × ancho. No se aplica a muros.
- `ElbowRisks.NearlyStraightDeg` = 5°: un quiebro menor del mismo ancho se une sin codo; con cambio de ancho sigue siendo
  reducción.
- Después de confirmar, si Revit quita, deja sin longitud o invierte un tramo al encajar las piezas de sus extremos, se
  lista en «UNIONES» (en esta prueba, ninguno).

Comparación de planes con todos los ejemplos y los cinco botones: solo cambia la esquina de 135° del plano de codos
difíciles (2 tramos → 3). Pendiente: los tramos cortos solo se avisan (no se corrige la geometría) y no se ha probado en
Revit 2023–2026.

## 6. Cómo verificarlo dentro de Revit

1. Ejecute **Tuberías** con un plano y abra `%LOCALAPPDATA%\CadMepRevit\ultimo_informe.txt`.
2. En «UNIONES» mire los motivos más frecuentes; en DIAGNÓSTICO, las líneas «NO creada → … [giro …; tramos en Revit …;
   tipo '…', Codo en sus preferencias de enrutamiento: …]».
3. Si aparece «creada, pero Revit la borró al confirmar», compare con la línea «Error de Revit» de PROBLEMAS.
