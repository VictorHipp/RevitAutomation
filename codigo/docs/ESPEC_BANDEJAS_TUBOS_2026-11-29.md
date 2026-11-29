# Bandejas y tubos eléctricos: plano de casos difíciles y cambio de medida por rótulo (29-11-2026)

## 1. Motivo

Revisión del botón **Bandejas** con el mismo método que tuberías y conductos: un plano sintético con los casos típicos de
un plano de electricidad, el analizador fuera de Revit y Revit 2027.4 con la plantilla eléctrica.

## 2. Plano de prueba `ejemplos/bandejas/bandejas_dificiles.dxf`

Lo genera `tests/CadMepRevit.Tests/TrayCaseTests.cs` con `DoubleLineDrawing` (el dibujo a doble línea que comparte con el
plano de conductos). Capas `ELEC_BANDEJA` (doble línea), `ELEC_TUBO_ELEC` (eje) y `ELEC_TEXTOS` (rótulos «300x60», «Ø25»).

| Caso | Antes | Ahora (Revit 2027.4) |
|---|---|---|
| B1 Codo 90° a inglete · B2 curva con dos arcos · B8 45° | Codos | «M_Codo horizontal de canal» |
| B3 Te · B4 Cruz | Te y cruz | «M_Te / M_Cruz horizontal de canal» |
| B5 Reducción concéntrica 400 → 200 | Reducción | «M_Reductor de canal» |
| B6 Reducción excéntrica 400 → 200 | Recta y desplazada gracias al arreglo de conductos (29-11) | «M_Reductor de canal» con un lado recto |
| B7 Cambio solo de alto 300x60 → 300x100 | Una bandeja de 6 m, todo 300x60 | Partida entre los rótulos; «M_Reductor de canal» |
| B9 Giro de 135° | Dos codos (arreglo de tuberías, 28-11) | Dos codos |
| B10 Codo con cambio de ancho 400 → 300 | Codo | Codo |
| C1 Codo · C2 Te · C3 Cruz · C5 45° (tubo) | Creados | «M_Codo de tubo», «M_Caja de conexiones de tubo - Te / Cruz» |
| C4 Tubo Ø32 → Ø25 en línea | Un tubo de 6 m, todo Ø25 (el de la capa) | Partido entre los rótulos; «M_Caja de conexiones de tubo - Transición» |

Resultado en Revit: 8 codos, 2 tes, 2 cruces y 4 reducciones, 0 fallidas.

## 3. Cambios

1. `AutoPlanner.SplitAtLabelChanges` también en el botón Bandejas (bandejas y tubos eléctricos): un tramo con rótulos de
   dos medidas, cada una a un lado, se parte entre ellos (ver `ESPEC_CONDUCTOS_REDUCCIONES_2026-11-29.md`).
2. `MepBuilder.BuildFittings`: en los empalmes en línea de **bandeja** también se mira la medida real de Revit y, si
   difiere, se crea la reducción (antes: «los conectores reales no coinciden en sección y dirección»). Tuberías, conductos y
   tubos eléctricos ya lo hacían. El plan sigue sin reclasificar los empalmes de bandeja por rótulo salvo junto a huecos
   cerrados (`ReclassifySizes`, como antes).
3. `tests/CadMepRevit.Tests/DoubleLineDrawing.cs`: dibujo a doble línea compartido; curvas de 90° con dos arcos.

## 4. Verificación

| Comprobación | Resultado | Dónde |
|---|---|---|
| Compilación 2023–2027 | 0 errores, 0 avisos | Fuera de Revit |
| Pruebas del motor | 417 superadas | Fuera de Revit |
| Comparación de planes (todos los ejemplos, los cinco botones) | Solo cambian B7 y C4 del plano de bandejas; los otros 124 casos idénticos (también `samples/bandejas_uniones.dxf`) | Fuera de Revit |
| `bandejas_dificiles.dxf`, botón Bandejas | 8 codos, 2 tes, 2 cruces, 4 reducciones, 0 fallidas | Revit 2027.4 (plantilla eléctrica) |

## 5. Pendiente

- Planos reales y Revit 2023–2026.
- En las tes y cruces de tubo eléctrico el diámetro no se propaga a los ramales sin rótulo (toman el de la capa), como en
  las tuberías.
- Bandejas de escalera («Ladder»): no hay caso en el plano de prueba; `FittingSetup` busca sus familias aparte.
