# Plano pegado como bloque («A$C…»), bloques de dentro de un bloque explotado y tuberías frigoríficas (30-11-2026)

## 1. Motivo

En la oficina, CAD-REV › Tuberías con un plano real de un cliente (plantilla de fontanería) daba:

> En este plano no hay nada que modele el botón «Tuberías» (o el proyecto no tiene los tipos necesarios).
> Bloque 'A$C…': no se reconoce su función…

Todo el plano estaba dentro de un único bloque anónimo «A$C…», el que crea AutoCAD con **Pegar como bloque**
(Ctrl+Mayús+V). CAD-REV solo lee las líneas sueltas del espacio modelo, así que no veía ninguna tubería. Se podía
salvar descomponiendo el bloque en AutoCAD; ahora se lee directamente.

## 2. Cambios

1. `CadReader.Walk`: un INSERT del espacio modelo cuyo bloque se llama «A$C…» y es un **trozo de plano** (20 entidades
   o más, o 6 m o más, `PastedDrawingMinEntities` y `PlanDefaults.MaxApplianceFootprintMm`) no se toma como bloque:
   su contenido se lee como si estuviera suelto (tramos, curvas, círculos de bajantes, rótulos, directrices, flechas,
   bloques de dentro, luminarias), cada entidad con su número en el inventario. Un símbolo pequeño pegado así (pocas
   entidades y pequeño) sigue siendo un bloque, como antes. Varios niveles de «A$C» dentro de «A$C» también.
   - Si está insertado tal cual (en su punto base, sin giro ni escala) se leen sus entidades sin copiarlas.
   - Si no, se explota (`ExplodeBlock`, punto 3).
   - Aviso en «Lectura del CAD» del informe: «Dibujo pegado como bloque (…): sus N entidades se leen como si estuvieran
     sueltas en el plano (no hace falta descomponerlo)». En el cuadre, el bloque «A$C» cuenta como no modelado con ese
     motivo (`ModelInventory.ReasonPasted`) y su contenido entidad a entidad.
2. Círculos de un bloque explotado: ACadSharp los devuelve como elipses redondas; ahora se leen como los círculos que
   son (bajantes) y cuentan como CIRCLE en el inventario.
3. `CadReader.ExplodeBlock` sustituye a `Insert.Explode()` de ACadSharp en todo el lector (plano pegado, luminarias en
   bloques de planta o de habitación, huellas, flechas, textos de bloque, «leer líneas dentro de bloques»). ACadSharp
   transforma bien líneas, arcos, polilíneas y textos, pero:
   - a los **bloques de dentro** girados les cambia las escalas (girado 30°: −0,37 y 1,37 en vez de 1 y 1; girado
     90°: −1 y −1) y a los de normal invertida les mueve el punto al revés. Ahora su punto, giro y escala se calculan a
     partir del bloque sin explotar (normal hacia arriba; la simetría queda como escala Y negativa);
   - las **directrices múltiples** (MLEADER) no las mueve: ahora su texto y sus flechas se llevan al plano;
   - los bloques copiados pierden el enlace al documento: el nombre real de los bloques dinámicos («*U…») se resuelve
     al empezar a leer (`DynamicNames`).
   Con esto, por ejemplo, una zona tipo girada 30° con luminarias lineales dentro las da con su medida (1200 × 100) y a
   30° y 60°.

## 3. Verificación

| Comprobación | Resultado | Dónde |
|---|---|---|
| Pruebas del motor (`PastedBlockTests`, nuevas) | 548 superadas, 0 fallidas | Fuera de Revit |
| 7 planos de prueba (tuberías con codos y curvas, bajantes con círculos, rótulos, directrices LEADER y MLEADER, flecha de bloque, luminarias en bloques con simetrías, dinámico y habitaciones) metidos enteros en un bloque «A$C», insertado tal cual y desplazado (5 m, 3 m) | Se leen igual que el plano suelto: tramos, círculos, textos, flechas, directrices, cotas, luminarias y bloques (con su huella y su simetría) | Fuera de Revit |
| `Analizar-Codos.ps1` (Tuberías, Conductos, Luminarias) con el plano suelto y el pegado | Idéntico tal cual; mismos recuentos desplazado (p. ej. codos difíciles: 25 tramos, 13 codos) | Fuera de Revit |
| Comparación de planes (65 planos, cinco botones, 340 combinaciones) | Solo cambian los planos pegados (antes no se leía nada de ellos); los demás, idénticos | Fuera de Revit |
| `ejemplos/pegado_como_bloque/codos_pegados_como_bloque.dxf` en Revit | Pendiente: deben salir los mismos 13 codos que con `codos_dificiles.dxf`, desplazados 5 m en X y 3 m en Y | Revit |

## 4. El plano real: tuberías frigoríficas de un programa de climatización

El plano que lo destapó (planta de cubierta, exportado de un programa de diseño de climatización VRF y pegado como
bloque en otro DWG) tiene además:

- Dibujado en **metros** con la cabecera en milímetros: ya se corregía solo (`LayerPlanning.FixImplausibleUnits`).
- Tuberías frigoríficas en `…_PIPE_REFRIGERANT`: cada línea es el par de tubos (líquido y gas), con un rótulo en
  pulgadas «3/8:5/8» (o «1/2:3/4:7/8», líquido, aspiración y descarga) y su línea de referencia en la capa
  `…_PIPE_REFRIGERANT_INDEX`.
- 16 unidades exteriores (`…_ODU_…`) y 16 huecos de montante.

Cambios (30-11-2026, segunda parte):

1. `MepKinds` (`LayerMapping.cs`): las capas con la palabra `INDEX`, `IDX`, `LABEL` o `LABELS` son de rótulos (no
   tramos). Antes las líneas de referencia salían como 16 trocitos de tubería de 290 mm con 12 huecos sin cerrar.
2. `SizeAnnotations.RefrigerantSizesMm`: «a:b» o «a:b:c» con fracciones de pulgada (1/2, 1/4, 1/8, 1/16, también
   «1 1/8», con o sin Ø y comillas) es un rótulo de tubería frigorífica: diámetros EXTERIORES del tubo de cobre
   (3/8" → 9,53 mm, 5/8" → 15,88 mm). La línea se modela como UN tubo con el mayor (el de gas); el informe lo dice
   («Tuberías frigoríficas: …»). «1:50», «E 1:100», «1/50» o una hora no son rótulos. Los rótulos se unen a su tubo por
   su línea de referencia, como cualquier otro.
3. `BlockNames.IsOutdoorUnit`: «ODU», «UNIDAD EXTERIOR», «CONDENSADORA», «OUTDOOR UNIT» son equipos (antes «no se
   reconoce su función»); los coloca **Tuberías** (como bombas y depósitos, `ModelScopes.IsWaterEquipment`) y, si no
   quedan unidos a un extremo de su tubería, a cota 0 (apoyados en el suelo o la cubierta, SUPUESTA).

Resultado del plano real con el botón Tuberías (analizador, sin Revit): 55 tramos (antes 71, con los trocitos de las
líneas de referencia), 39 codos, todos los tramos con la medida de su rótulo (Ø16, Ø19 y Ø22), 16 unidades exteriores
unidas a su tubería, 1 esquina sin cerrar (un hueco de casi 2 m en el propio dibujo). Plano sintético equivalente,
sin nada del real: `ejemplos/pegado_como_bloque/frigorificas_pegadas.dxf` (`RefrigerantCaseTests`). Comparación de
planes: solo cambian ese plano, el real y la clasificación de la capa de rótulos `…_LUMKEY_IDX` de un plano de DIALux
(de «desconocida» a «rótulos»; su plan no cambia). Pruebas: 557 superadas.

## 5. Pendiente

- Probarlo en Revit con el plano real que lo destapó y con los de ejemplo.
- Tuberías frigoríficas: modelar los dos tubos (líquido y gas) en paralelo, y un sistema de tubería frigorífica en el
  proyecto (la plantilla de fontanería no lo trae: se usa el que proponga el plan). En una cubierta, los tubos van a la
  altura por defecto y las unidades exteriores unidas a ellos, a esa altura.
- Bloques CON NOMBRE que contienen el plano entero (no «A$C»): siguen sin leerse por dentro, salvo sus luminarias
  (`LooseFixtures`). Si aparecen en planos reales, se puede ampliar la regla (por tamaño).
- Un bloque pegado con escala distinta en X e Y y bloques girados dentro (cizalla) no se puede representar con giro y
  escala: esos bloques quedan como los deja ACadSharp. No es lo que hace «Pegar como bloque».
