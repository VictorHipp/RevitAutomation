# ISO-REV · Del isométrico a Revit (02-12-2026)

Panel nuevo **ISO-REV** con su desplegable y dos botones, **Tuberías** y **Conductos** (decisión del usuario del
02-12-2026: «como CAD-REV, pues ISO-REV, solo esos dos»). Modela en Revit la red dibujada en un **isométrico CAD**;
cada botón lee solo las capas de su instalación (`IsometricReader.Read(drawing, kind => …)`), así que un plano con
isométricos de saneamiento y de clima se modela por separado. Pedido por la oficina: «pasar del
isométrico al modelo de Revit». Decisiones del usuario (02-12-2026):

- Lo importante son las **tuberías**; los aparatos son lo de menos.
- Se modela **la vivienda que se elija o todas** las iguales.
- Tiene que valer para **cualquier instalación**, no depender de que exista un plano de la red en planta.
- **Colocar con un clic en la bajante** y elegir el giro (0/90/180/270°) con vista previa.
- Las líneas **horizontales en el papel** son tubos **a 45° en planta** (isométrico puro).
- **Los textos mandan**: «z=-0,45» fija la cota, «h=0,45 m» la altura de cada desagüe, «2 %» la pendiente y «Ø» el diámetro; lo dibujado solo da la forma.
- La **bajante** se modela **solo en la planta**: el trozo de esa planta (al repetir en todas, queda continua).

## 1. Lectura (`src/CadMepRevit.Core/IsometricReader.cs`, sin Revit)

1. Toma las líneas de las capas de instalaciones (las que `MepKinds.Suggest` reconoce como tubería, conducto, bandeja
   o tubo) y descarta las marcas cortas en direcciones raras (el corte de una bajante), las líneas repetidas y los
   trocitos sueltos de menos de 100 mm.
2. **Uniones en T**: una línea se parte donde otra acaba en su interior si el extremo la toca (≤ 1 mm) o si es un
   extremo suelto a menos de 10 mm. No se parte en un vértice intermedio de polilínea (una línea que pasa por delante
   de otra en el papel) ni entre líneas paralelas solapadas (dos tramos a distinta profundidad).
3. **Componentes**: las que tienen al menos un 15 % de su longitud en los ejes isométricos (30° y 150°) son
   isométricos; las plantas (0° y 90°) se ignoran. Cada componente va con el título «ISOMÉTRICO …» más cercano; las
   del mismo título forman un isométrico (sus **partes**).
4. **Dirección de cada línea del papel**: 90° (±4°) = vertical con su longitud; 30°/210° = eje X; 150°/330° = eje Y
   (ajustadas al eje exacto); horizontal del papel = diagonal a 45° en planta; cualquier otra se convierte igual
   (proyección inversa con Z constante) y se avisa. Escala real (unidades del dibujo).
5. **Bajantes**: verticales en una capa de bajantes (VERTICAL, BAJANTE, MONTANTE…) o verticales de 1 m o más con un
   rótulo «BF-1», «BAJANTE» cerca; cada una toma el rótulo más cercano libre (nombre y Ø). La parte principal es la de
   la bajante de número más bajo; su llegada más baja es el origen (0, 0).
6. **Recorrido**: desde la llegada de cada parte, posición 3D «del dibujo» de cada nudo. Las partes sin unir a la
   principal se colocan suponiendo su llegada a la misma altura (el papel no da la profundidad): SUPUESTO, y al
   colocar se pide un clic en su bajante.
7. **Rótulos**: «Ø» y «%» al tramo más cercano (preferido el paralelo al texto); valen para su recorrido entre
   bifurcaciones. Aparatos: rótulos con «h=» unidos por su directriz al extremo alto de su bajada (o al extremo alto
   libre más cercano); su nombre es el texto de encima («INODORO»). El Ø del desagüe vale para su ramal si no tiene
   rótulo, y un ramal nunca es más pequeño que su desagüe. Sin rótulo ni vecino: Ø50 SUPUESTO. Material («PVC»…).
8. **Cotas (los textos mandan)**: en redes por gravedad (capa de saneamiento o rótulos con «%»), desde la llegada a la
   bajante se sube con la pendiente de cada tramo (la más repetida si no tiene, o 2 % por defecto: SUPUESTO); las
   verticales con su longitud dibujada. Después cada parte se sube o baja para que su «z=» quede a su cota (si está
   junto a la bajante, es la de la llegada); sin «z=», la del primer aparato con «h=»; sin ninguna, 0 SUPUESTO. Cada
   aparato queda a su «h=» (la bajada se alarga o acorta; el informe dice cuánto se diferenciaba del dibujo).
9. Notas para el informe: bote sifónico, arquetas o válvulas rotuladas (se modela la tubería, no la pieza), lo que el
   plano dice de la bajante arriba y abajo, tramos diagonales o en direcciones raras, anillos que no cierran.

## 2. Revit (`Commands/IsometricCommand.cs`, `Ui/IsometricForm.cs`, `ModelFromCadCommand.BuildFromIsometric`)

1. Vista activa: una **planta** (en ella se hace clic). Se elige el DWG/DXF y el isométrico (lista con lo leído y lo
   SUPUESTO), los **niveles** donde se repite (por defecto el de la vista) y el giro inicial.
2. **Clic en la bajante** → vista previa en planta (líneas de detalle provisionales, se deshacen) con «Colocar aquí»,
   «Girar 90°», «Elegir otro punto» y Cancelar (termina). Después, clic en las demás bajantes (partes sueltas) o Esc
   para dejarlas donde las estima el papel. Se repite para cada vivienda igual; Esc termina.
3. Por cada colocación y nivel: un dibujo «de mentira» en mm con los tramos 3D (todos en la capa de la red) y el trozo
   de bajante de la planta (desde 300 mm bajo la llegada más baja, de la altura hasta el nivel de encima; 3000 mm
   SUPUESTO si no hay), y el motor de siempre: `PrepareProject`, `AutoPlanner.Create(..., fromIsometric: true)`
   (conserva la Z, sin dobles líneas, huecos ni escalones), sin pendientes calculadas ni techo, diámetros por tramo del
   isométrico, tipo de tubería por el material si hay uno con ese nombre, uniones de los tipos y `MepBuilder.Build`.
4. Todo en un **TransactionGroup**: un Ctrl+Z. Informe en `%LOCALAPPDATA%\CadMepRevit\ultimo_informe_isometrico.txt`.

## 3. Lo que se sabe del primer isométrico real (saneamiento de 3 viviendas tipo)

Fuera de Revit: 3 isométricos (1A, 2A, 2B), 21–23 tramos y 13–14 m cada uno, 6 aparatos cada uno con su altura del
texto, llegada a la bajante a −450 mm, pendientes 2 % hacia los aparatos, Ø40–Ø110; la 2B tiene dos bajantes (BF-1 y
BF-2) en dos partes. El motor de uniones ve 10–13 codos y 3–5 tes por vivienda. Quedan sin pieza (el informe los
lista): el **bote sifónico** (3–4 tubos en un punto) y, en 1A y 2A, **dos colectores que llegan al mismo punto de la
bajante** (haría falta un injerto doble). El DWG de agua fría y caliente del mismo proyecto no lo puede abrir el lector
(su DXF sí); además, ese plano está dibujado en planta (0°/90°), no en isométrico: se modela con el botón Tuberías.

## 4. Pruebas

`tests/CadMepRevit.Tests/IsometricTests.cs` dibuja (y `RunDucts`, un isométrico de conductos junto a uno de saneamiento) proyectando una red 3D conocida (dos viviendas, una sin «z=») y una
planta en el mismo plano, y comprueba ejes, títulos, bajantes, aparatos, Ø, pendientes, cotas, trozo de bajante y uniones
(2 tes, 3 codos). Escribe `ejemplos/isometrico/isometrico_saneamiento.dxf` para probarlo en Revit. 609 pruebas superadas.
La comparación de planes (cinco botones) no cambia: el parámetro `fromIsometric` es falso por defecto.

## 4b. Conductos (botón Conductos)

- Medidas «400x300» / «400 × 300» (ancho x alto) o «Ø250» (redondo); cada tramo toma el tipo de conducto de su forma
  (rectangular o redondo) del proyecto. Sin rótulo ni vecino: 200x200 SUPUESTO.
- Sin pendiente (los textos «%» no inclinan los conductos); «z=» fija la cota; «h=» la de las rejillas y difusores,
  que pueden estar al final de una bajada hacia abajo.
- Montantes por su capa (MONTANTE, VERTICAL…) o por su rótulo «M-1», «MT-2», «MONTANTE…», «SHUNT…», con su medida.
- Probado solo con `ejemplos/isometrico/isometrico_conductos.dxf` (sintético). **Faltan isométricos reales de
  conductos** (el usuario los enviará): puede que vengan a doble línea, que hoy no se lee.

## 4c. Colocación automática (02-12-2026, pedida por el usuario tras la primera prueba en Revit)

`Core/IsoPlanMatcher.cs`: los aparatos del isométrico (por su nombre: inodoro, lavabo, ducha = bañera, fregadero, bidé…)
se emparejan con los aparatos sanitarios de la planta del mismo dibujo (`CadDrawing.SanitaryFixtures`, también dentro
de la arquitectura exportada de Revit): cada pareja posible como ancla, con giros de 0/90/180/270° y en simetría
(penalizada), traslado ajustado por el centro de las parejas, aparatos a menos de 1,5 m. Se acepta con al menos 2 y el
60 % de los emparejables y desvío medio ≤ 900 mm. Si el título dice «TIPO 1A» y los aparatos de la planta lo llevan,
solo se buscan esos (2A y 2B tienen el mismo baño). Las partes sueltas (BF-2) se encajan con el mismo giro por sus
aparatos. Se repite en las demás viviendas iguales si encajan igual de bien. En Revit, la red pasa a coordenadas del
dibujo y `CadPlacement.Find` la lleva encima del DWG vinculado; si no encaja, se coloca con clic como antes.
Con el isométrico real: 1A → planta 1A (giro 0°, 4 aparatos, 452 mm), 2A → 2A (90°, 354 mm), 2B → 2B (90°, 387 mm,
y BF-2 por el fregadero).

Primera prueba en Revit 2024 (02-12-2026): sin uniones porque el proyecto solo tenía el tipo «Por defecto» sin
familias; ahora ISO-REV ofrece «Preparar proyecto» antes de colocar (el usuario lo confirmó cargando las familias).

## 5. Pendiente

- **Probar dentro de Revit** (2023–2027): vista previa, giro, clics en las bajantes, uniones reales, pendientes y
  bajadas, repetición en varios niveles y que el trozo de bajante enlaza entre plantas.
- Pieza del bote sifónico y llegadas dobles a la bajante (hoy sin unir, en el informe).
- Isométricos en perspectiva caballera (ejes a 0° y 45°): hoy solo isométrico a 30°.
- Colocar los aparatos como familias (hoy solo las tuberías, como pidió el usuario).
