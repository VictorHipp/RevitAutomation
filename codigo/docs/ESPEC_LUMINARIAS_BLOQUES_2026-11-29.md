# Luminarias en bloques: dinámicos, simetrías, habitaciones tipo y huellas con círculos (29-11-2026)

## 1. Motivo

Revisión del botón **Luminarias** con el mismo método que tuberías, conductos y bandejas: un plano sintético con lo que
suele haber en un plano de alumbrado de oficina u hotel, el analizador fuera de Revit y Revit 2027.4 con la plantilla
eléctrica. Las luminarias dibujadas con líneas (DIALux, Litestar) ya tenían sus pruebas (`LuminaireTests`); aquí se miran
las que vienen como **bloques**.

## 2. Plano de prueba `ejemplos/luminarias/luminarias_dificiles.dxf`

Lo genera `tests/CadMepRevit.Tests/LuminaireCaseTests.cs`. Capas `E-ILUMINACION` (luminarias) y `A-MUROS`. Coordenadas
en mm. La misma prueba escribe además `luminarias_plantas.dxf` (dos plantas enteras en bloques), solo en la carpeta temporal.

| Caso | Antes | Ahora |
|---|---|---|
| L1 Panel 600 · L2 panel girado 30° · L3 lineal con escala 1,5 girada 90° | Bien | Igual |
| L4 Lineal en simetría (escala X −1) | En su sitio (es simétrica) | Igual; el informe la cuenta como «en simetría» |
| L5 Downlight Ø200 · L6 emergencia girada 180° | Bien | Igual |
| L7 Aplique con la normal invertida (0,0,−1) | Colocado a 24 m de su sitio: el punto de inserción se leía en el sistema del objeto (X = −X) | En su sitio (24000, 0) y girado para que su frente quede como en el CAD |
| L8 Interruptor (círculo y palanca) | Mando de alumbrado, pero huella 170 × 0 mm (una raya diagonal) | Huella 153 × 80 mm |
| L9 Bloque DINÁMICO estirado (copia anónima «*U23») | «*U23»: no se reconoce, no se coloca | «LUM_LINEAL_DIN» (su bloque original), luminaria de 1800 mm |
| L10 Habitaciones tipo: «HAB TIPO A» ×2 (una girada 90°) y «HAB TIPO B» ×1 | Se toman por PLANTAS: se pregunta cuál y se pierden las de la otra (4 de 5) | Zonas de la misma planta: las 5, cada una en su sitio |
| Dos plantas enteras en bloques («PLANTA BAJA», «PLANTA PRIMERA», 30 m) | Se elige la del nivel | Igual |

## 3. Cambios

1. `CadReader.BlockName` / `EffectiveName`: el nombre de un bloque dinámico modificado es el de su bloque original. AutoCAD
   guarda la copia como «*U…» y la enlaza con la XData `AcDbBlockRepBTag` (un entero 1 y el identificador del original);
   ACadSharp la lee pero no rellena `BlockRecord.Source`. Se usa en los bloques del espacio modelo, en los bloques de
   luminaria dentro de otros bloques y en el nombre de los bloques contenedores. `CadBlockRef.SourceBlockName` guarda el
   nombre anónimo.
2. `CadReader.Placement`: el punto de inserción se pasa del sistema del objeto (OCS) a coordenadas generales, como ya se
   hacía con líneas, polilíneas y círculos. Si el bloque está en simetría (escala X o Y negativa, o normal invertida),
   `CadBlockRef.Mirrored` y el giro es el que deja el eje Y del bloque como en el CAD (Revit no refleja la familia). Sin
   simetría y con la normal hacia arriba, el giro es el del CAD, como antes.
3. Huella de los bloques (`MeasureFootprint`, `Footprint.Fit`): al explotar un bloque, ACadSharp devuelve sus círculos
   como elipses; antes contaban solo dos esquinas opuestas de su caja y un símbolo «círculo con aspa» o con palanca
   quedaba en una raya diagonal. Ahora los círculos se miden en cada dirección y las elipses y arcos de elipse por 16
   puntos de la curva.
4. `LooseFixtures.ClassifyGroups`: un bloque con luminarias dentro es una **planta entera** (se elige la del nivel) o una
   **zona** de la misma planta (se colocan todas, en cada inserción), por este orden:
   - insertado más de una vez → zona (una planta no se repite);
   - nombre de planta (PLANTA, PISO, NIVEL, FLOOR, LEVEL, BAJA, PRIMERA, SÓTANO…) → planta;
   - nombre de habitación o zona (HAB, ROOM, ASEO, BAÑO, DESPACHO, OFICINA, SALA, MÓDULO, VIVIENDA, ZONA, TIPO…) → zona;
   - ocupa 20 m o más → planta; 12 m o menos → zona; entre medias → planta (se pregunta, como antes).
   `FloorForLevel`, `NeedsFloorChoice` y `Keep` sustituyen a la lógica que había en `ModelFromCadCommand`. Si hay varias
   plantas y el nivel no dice cuál, el cuadro de elegir planta tiene además «Todas: son zonas de esta misma planta».
5. Informe: decisiones «Bloques con luminarias dentro que son habitaciones o zonas…», «Bloques dinámicos: …» y «Bloques en
   simetría: …».
6. Los bloques con luminarias dentro ya no salen en «¿Qué es esto?» (`Unrecognized.Blocks`, `LooseFixtures.Containers`)
   ni como «no se reconoce su función»: el informe dice que sus luminarias se colocan una a una. En Luminarias y Equipos y
   PCI no se avisa de que el plano no tiene líneas (esos botones no las usan).
7. Analizador: `Analizar-Codos.ps1 -Boton Luminarias` (o `EquiposPci`) lista cada bloque con su nombre real, punto de
   colocación, giro, simetría y huella; los bloques contenedores (planta o zona y por qué); qué se coloca y qué no.
   `Compare-Plans.ps1` usa la misma clasificación de plantas y zonas (con reflexión, para que la copia «antes» compile).

## 4. Verificación

| Comprobación | Resultado | Dónde |
|---|---|---|
| Pruebas del motor | 433 superadas (16 nuevas), 0 fallidas | Fuera de Revit |
| Comparación de planes (todos los ejemplos y los planos que generan las pruebas, los cinco botones; 255 combinaciones) | Solo cambia `luminarias_dificiles.dxf`: el bloque dinámico pasa a luminaria y se colocan 14 bloques en vez de 12. Las luminarias dibujadas con líneas y las plantas en bloques, idénticas | Fuera de Revit |
| `Analizar-Codos.ps1 -Boton Luminarias` con `luminarias_dificiles.dxf` | 14 bloques (13 luminarias y el interruptor), cada uno en su sitio; 2 en simetría; 1 dinámico; 2 zonas | Fuera de Revit |
| `luminarias_dificiles.dxf`, botón Luminarias | 14 colocados (6 paneles con «M_Luminarias empotradas lisas» y 8 marcadores 3D: el proyecto no tiene familias de esos bloques); el aplique en (24000, 0), las 5 luminarias de las habitaciones tipo en su sitio (también las de la girada) | Revit 2027.4 (plantilla eléctrica) |
| Lo mismo, «¿Qué es esto?» | Preguntaba por «HAB TIPO A» y «HAB TIPO B»; arreglado después (punto 6), comprobado fuera de Revit | Revit 2027.4 / fuera de Revit |

## 5. Pendiente

- Revit 2023–2026 y planos reales de clientes.
- Bloques dinámicos de archivos que no llevan la XData `AcDbBlockRepBTag` (muy antiguos o de otros programas): siguen
  como «*U…».
- Familias de luminaria no simétricas en simetría: se giran, no se reflejan; el informe lo dice.
- Visto de paso, sin cambiar: con la opción «leer las líneas de dentro de los bloques» del asistente de importación (los
  botones CAD-REV no la usan, `PlanDefaults.ReadLinesInsideBlocks = false`), los círculos de dentro de un bloque llegan
  como elipses y no cuentan como círculos (bajantes dibujadas dentro de bloques).
