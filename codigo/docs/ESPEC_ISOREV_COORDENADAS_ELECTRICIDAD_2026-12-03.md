# ISO-REV: rejilla de coordenadas, agua fría y caliente y Electricidad (03-12-2026)

Estado: compilado para Revit 2023–2027, probado fuera de Revit (pruebas sintéticas y con isométricos reales de tres viviendas tipo, que no se guardan). **Sin probar dentro de Revit.**

## 1. Lo que pidió el usuario

- Los isométricos nuevos llevan **coordenadas**: usarlas para colocar.
- Si el plano de planta de la instalación está vinculado, colocar encima de él; si no, por las coordenadas (en metros, que en teoría coinciden con las de Revit).
- Revisar lo que ya había.
- Empezar **Electricidad**, teniendo en cuenta que los dibujos pueden variar:
  - tubos o canalizaciones solo si están en el plano;
  - familias: las del proyecto, o si no las de la biblioteca de Revit o las instaladas;
  - tomas e interruptores en el muro más cercano, a la altura indicada;
  - el circuito, en un parámetro;
  - luminarias a la altura del rótulo;
  - tomas de aparatos con su familia si la hay; si no, una genérica.
- Fontanería: agua fría y caliente en dos sistemas que no se solapen (100 mm de desfase en altura), comprobando que no chocan. Válvulas y bomba de calor: solo la tubería.

## 2. Rejilla de coordenadas (`Core/IsoGrid.cs`)

**Qué hay en el dibujo.** Cada línea de la rejilla lleva un rótulo «X=-25», «Y=40» (o «x=12»), en cualquier capa:
- junto al extremo de la línea, o
- tras una marca corta en su prolongación.

**Cómo se lee.**
- Cada rótulo se asocia a la línea larga (≥ 900 mm) que acaba antes de él.
- Se prefiere la línea que sigue más allá del rótulo y la de su misma capa, así una directriz o un tubo que pasen cerca no ganan.
- Las líneas X que cruzan líneas Y forman una rejilla.
- La rejilla se ajusta por mínimos cuadrados: punto del papel = O + X·Ex + Y·Ey.
- Solo se acepta si los dos pasos son iguales (±2 %) y el error es ≤ 20 mm.

**Qué da.**
- La unidad: |Ex| en mm, normalmente 1000, es decir, coordenadas en metros.
- Desde qué lado está dibujado (+X hacia 30°, 150°, 210° o 330°).
- Si está en simetría.

**Comprobación con dibujos reales** (tres viviendas en saneamiento, fontanería y electricidad):
- las 9 rejillas se leen con un ajuste de ±0,5 mm;
- en saneamiento, la bajante y los 6 aparatos de dos de las viviendas caen a 0–4 cm de los círculos del plano de planta;
- la rejilla está en el **suelo** de la planta: un punto a cota z está dibujado z mm más arriba en el papel.

**Integración en `IsometricReader`.**
- Las líneas de la rejilla no son tramos.
- Las capas con «COORDEN», «CUADRICUL» o «REFERENCIA», o con la palabra «GRID», pasan a `NoImportar`. Esto también vale para CAD-REV: la comparación de planes no cambia.
- Cada isométrico toma la rejilla más cercana (a menos de 3 m).
- Con rejilla, cada parte sin unir se coloca por el punto del suelo bajo su llegada (el papel menos su cota real). Ya no se supone que está a la misma altura que la principal.
- `IsoView.PlanPoint(x, y)` da las coordenadas de la planta en mm de un punto local.

**Colocación en Revit** (`IsometricCommand.CoordinatePlacement`, `CadPlacement.FindByCoordinates`). El usuario confirmó el 03-12-2026 que las coordenadas del isométrico son las de donde está el CAD 2D. Por orden:
1. **Coordenadas del proyecto**: si ≥ 40 % de los puntos caen sobre las líneas o bloques de un CAD tal como está colocado en Revit, se usan tal cual.
2. **Coordenadas del archivo CAD**: los puntos llevados al proyecto con la posición de cada CAD (y su escala, por si se vinculó con otra unidad). Si caen ≥ 40 %, se coloca encima de ese CAD.
3. **Encaje por puntos** (solo Electricidad): ver el apartado 4.
4. Si nada casa, las coordenadas se toman como las del proyecto (origen interno).

No se pide clic ni se usa el giro inicial. La red queda seleccionada para moverla o girarla si hiciera falta.

## 3. Agua fría y caliente (`IsometricReader`)

**Dos redes.**
- Las capas cuyo nombre da agua fría, caliente o retorno (`PipeNetworks.Recognize`) **no se unen entre sí**:
  - ni al fusionar nudos;
  - ni al partir en T, aunque se toquen en el papel.
- Si el isométrico tiene dos o más de esas instalaciones (`IsoView.SeveralServices`), cada tramo conserva su capa y `BuildFromIsometric` lo modela en su sistema.

**Rótulos.**
- Un rótulo «AFS Ø32» solo va a tramos de agua fría.
- Un rótulo «AFS Ø16 / ACS Ø16 h=0,55 m» da una toma por instalación:
  - al pie de la bajada de su capa más cercana a la directriz (a menos de 1,5 m);
  - con su diámetro (`DiametersByService`).
- En agua y conductos la toma es cualquier extremo libre de una vertical. En saneamiento, el de arriba.

**Separación** (`SeparateServices`).
- Si fría y caliente están dibujadas a la misma altura, la caliente sube 100 mm (`ServiceSeparationMm`) y el retorno 200 mm. Las tomas no se mueven.
- Después se mide la distancia 3D entre cada tubo de una instalación y cada tubo de otra, menos los radios.
- Lo que siga tocándose se lista en `IsoView.Clashes` y en el informe, con coordenadas de la planta.
- Resultado real: en las tres viviendas los horizontales estaban a 2300 mm las dos y se tocaban en 33–39 sitios; queda 1 choque en una vivienda (una bajada de caliente junto a un horizontal de fría).

**Precisión de la fontanería.** El isométrico dibuja juntas las dos tuberías paralelas (150 mm en el papel). En la planta van a 50 mm. Las tomas caen a unos 10–15 cm de los codos del plano de fontanería: el isométrico no es más preciso que eso.

## 4. Electricidad (`Core/IsoElectric.cs`, `Commands/IsoElectricCommand.cs`, `Revit/ElectricDevices.cs`)

**Qué se lee.**
- Cada punto es una **vertical del papel desde el suelo** hasta su altura, con un rótulo junto a su extremo de arriba: «TIPO ESTANCIA · Cn · h x,xx».
- El rótulo y la vertical se emparejan por cercanía. Sobre todo cuenta que la longitud de la vertical sea la altura del rótulo; si no, el emparejamiento se penaliza.
- Puede estar en cualquier capa y no hace falta que sea un bloque.
- **El cuadro**: rótulo «CUADRO…» y debajo «… h=1,80 m». Su sitio es el extremo de la directriz menos esa altura, y su altura es SUPUESTA. Sus datos (IGA, ID, circuitos) van al informe.
- **Clasificación** (`Classify`):

  | Rótulo | Clase | Dónde va |
  |---|---|---|
  | PL, DL | luminaria | techo |
  | AP | aplique | pared |
  | I, IC, IX, P | mecanismo | pared |
  | TC | toma | pared |
  | horno, placa, lavadora, campana, termo… | toma de aparato | pared |
  | TV, RJ45 | datos | pared |
  | CUADRO | cuadro | pared |

  El circuito es el trozo «Cn» suelto del rótulo; «C1 10 A» es un dato del cuadro, no un punto.
- **Prueba real**: 48, 54 y 52 puntos en las tres viviendas, con su circuito y su altura.
- **Coordenadas.** Las de electricidad (x=12…19) no son las que lleva escritas el DWG del plano de electricidad: está exportado en coordenadas compartidas (UTM) y girado. El usuario confirmó que son las de donde está el CAD 2D en el proyecto, así que vale el paso 1 del apartado 2 si el plano está vinculado en su sitio.
- Para cuando no, Electricidad hace un **encaje por puntos** (`Core/PointFit.cs`, `fitByPoints`):
  1. búsqueda gruesa de grado en grado con `CadRegistration.FindOffset` (tolerancia 200 mm);
  2. ajuste fino ICP: cada mecanismo con su bloque más cercano y giro y desplazamiento de mínimos cuadrados (Kabsch 2D), estrechando la tolerancia hasta 100 mm;
  3. se acepta con ≥ 40 % de los puntos (y ≥ 6) a menos de 10 cm; el informe da el giro y el error mediano para comprobarlo.
- Con las tres viviendas reales: giros de 89,8°, 58,1° y 58,0° (el giro del norte entre coordenadas compartidas y del proyecto es de unos 31,6°); 30/48, 32/54 y 25/51 mecanismos a menos de 10 cm; error mediano de 6, 7 y 21 cm (el isométrico y el plano no coinciden del todo); menos de 1 s cada una. Sin bloques en el CAD (solo vértices), solo de 90° en 90°.

**Colocación.**
- **Familia** (`ElectricFamilies`):
  1. del proyecto, la de su categoría que más palabras del rótulo lleva en su nombre;
  2. si no, de la biblioteca: por nombre y después las genéricas de Revit (`BlockFamilies.GenericFamiliesFor`);
  3. si no, cualquiera de la categoría, marcada genérica.

  Una toma de aparato exige el nombre del aparato; si no lo encuentra, usa la toma genérica y lo dice.
- **Pared** (`WallFaces`, `ElectricPlacer`):
  - la cara lateral del muro más cercano, propio o de un vínculo, a menos de 700 mm, que mire hacia el punto y cubra su altura;
  - basadas en cara: en la cara, también con referencia de vínculo;
  - alojadas en muro: en el muro propio, con su elevación;
  - basadas en nivel: junto a la cara, giradas mirando a la estancia;
  - sin muro: plano vertical o nivel, SUPUESTO.
- **Techo**: plano horizontal mirando abajo a la altura del rótulo, o nivel con su elevación.
- **Parámetros**:
  - Comentarios = «Cn · rótulo»;
  - el circuito también en cualquier parámetro de texto editable llamado «Circuito…».
- Un TransactionGroup. Lo creado queda seleccionado, con Ctrl + rueda para girar. Informe en `ultimo_informe_isometrico_electricidad.txt`.
- No se modelan tubos ni canalizaciones: el isométrico no los dibuja.
- **Prueba en Revit (04-12-2026, una de las viviendas) y correcciones.**
  - Sin familias eléctricas no se colocaba nada: ahora se ofrece «Preparar proyecto» y lo que siga sin familia es una caja genérica (`ElectricPlacer.Marker`).
  - La posición se comparaba con el propio isométrico vinculado: ahora se excluye (`FindByCoordinates(excludeFile)`).
  - La biblioteca cargaba familias de otras carpetas porque «ProgramData» contiene «DATA»: ahora solo cuenta la ruta por debajo de «Libraries».
  - El plano de arquitectura que va dentro del isométrico está en las mismas coordenadas que su rejilla (bloque a escala 1000), así que con el isométrico vinculado en su sitio los puntos caen sobre sus muros. Pero no hay muros de Revit, y los puntos quedaban todos mirando al mismo lado; los de la cocina, sobre la línea del muro entre la cocina y el dormitorio 2, parecían del dormitorio.
  - Ahora: estancias rotuladas en el suelo del isométrico (`IsoElectricView.Rooms`) y la de cada punto (`IsoElectricReader.RoomOfDevice`); la línea del CAD más cercana (≤ 350 mm, `CadPlacement.CadLines`, `CadWallLines`) hace de muro, el punto va sobre ella y el plano vertical de la familia mira hacia su estancia.
  - En esa vivienda: 34 de 51 puntos con estancia por su rótulo; todas las tomas de la cocina, a la cocina.
  - Interruptores: tipo unipolar, tridireccional o de cuatro direcciones según I, IC o IX.

## 4b. Válvulas, llaves de escuadra y bomba de calor (04-12-2026)

Decisiones del usuario:
- Familias de Autodesk, cargadas solas en «Preparar proyecto», sin nada en el repositorio.
- La misma válvula para todas, porque Autodesk no tiene una distinta por uso.
- La caja empotrada sí se modela.
- Válvulas y bomba de calor sí se colocan.
- Las válvulas cortan la tubería y se conectan.
- Llave de escuadra en cada toma, con la salida perpendicular al muro más cercano y hacia la estancia; la tubería acaba en ella.

**Lectura** (`IsometricReader.FindValvesAndEquipment`):
- **Válvulas.** Cada válvula es un lazo de `WaterInlets.FindBowties`: triángulos rellenos (SOLID) de la capa del tubo más el contorno de la capa de válvulas.
  - El relleno dice si es de fría o de caliente. El tubo bajo el vértice da el punto 3D (interpolado en el tramo del papel), la dirección y el Ø.
  - El rótulo con directriz (y su segunda línea) da el nombre y el uso (`ValveKind`: general, baño, cocina, bomba de calor). Se asigna solo a las instalaciones que nombra («… GENERAL AFS» solo a la fría); la segunda válvula de una pareja tiene que estar a ≤ 500 mm de la primera.
- **Caja.** Una línea horizontal arriba y otra abajo y una vertical a cada lado, en la capa de válvulas, alrededor de la válvula (sea una polilínea o cuatro líneas).
- **Bomba de calor.** Un rótulo con directriz hasta la capa de equipos. Diámetro = 2·ancho/√6 (elipse isométrica). Altura = sus verticales. Base en el suelo (SUPUESTO).
- **Tomas.** `IsoFixture.Layer` dice de qué instalación es cada una.
- **Agua caliente por encima de la fría** (CTE). Si los horizontales de caliente quedan a menos de 100 mm por encima de los de fría, suben hasta 100 mm (el retorno, 200 mm), con sus válvulas de los horizontales. Las tomas no se mueven.
- **Con los tres isométricos reales**: 7 válvulas por vivienda (general en caja, baño ×2, cocina ×2, bomba de calor ×2), en el mismo punto que los bloques de válvula del plano de fontanería (0–12 cm), 11 tomas y 1 bomba de calor. Las tres quedan con 0 choques.

**Familias** (`Revit/IsoPartFamilies.cs`):
- La API de Revit no puede descargar del catálogo de Autodesk de la nube; solo carga .rfa en disco.
- Se buscan por palabras del nombre (válvula de bola o esfera o corte, sin retención, seguridad, mariposa…; válvula de ángulo o llave de escuadra; bomba de calor, calentador, termo, acumulador), por este orden:
  1. en el proyecto;
  2. en la caché `%APPDATA%\CadMepRevit\familias_autodesk`;
  3. en la biblioteca.
- `Harvest` (sin transacción abierta) guarda en la caché las que tenga cada proyecto o la plantilla. Basta con cargarlas una vez desde Insertar › Cargar familia de Autodesk.
- «Preparar proyecto» guarda en la caché, carga lo que falte y, si no hay, dice cómo conseguirlo.
- **Plantillas de Revit** (revisadas las 626 instaladas, 2023–2027, todos los idiomas, descomprimiendo sus bloques internos): en las españolas no hay ninguna válvula de corte, llave de escuadra ni bomba de calor (solo la válvula de descarga del inodoro). La única válvula de corte está en la alemana «BIM_Gebaudetechnik» (2025 y 2027): «Kugelhahn DN 10 - 50 - Gewinde» (válvula de bola). `IsoPartFamilies.CopyFromTemplates` la copia de ahí (esta versión o anteriores, cualquier unidad) si el proyecto y la caché no tienen ninguna; lo hacen «Preparar proyecto» y ISO-REV (dentro de su grupo). Inglesa: válvula de seguridad por temperatura; francesa: válvula de saneamiento PVC; italiana y checa: válvula del inodoro; ninguna sirve.

**Colocación** (`Revit/IsoPartsPlacer.cs`, `MepBuilder.IsoParts.cs`), después de la tubería de cada nivel, en su transacción dentro del mismo grupo:
- **Válvula**: `InsertAccessory` de CAD-REV (orientar, ajustar al Ø, cortar, conectar); si no se puede, queda suelta y el informe lo dice.
- **Caja**: DirectShape de modelo genérico de lado × lado × 100 mm, con el frente al muro o perpendicular al tubo.
- **Llave de escuadra**:
  - el conector vertical de la familia, hacia la tubería;
  - el otro, girado hacia la normal del muro más cercano (≤ 700 mm, también de la arquitectura vinculada);
  - se ajusta al Ø y se conecta al final de la bajada.
- **Bomba de calor**: la familia, en su base sobre el nivel; si no hay, un cilindro genérico con las medidas del dibujo. No se conecta, porque sus conectores no coinciden con los tubos.

## 5. Pruebas

`tests/CadMepRevit.Tests/IsoCoordinatesTests.cs` añade 24 comprobaciones. Escribe tres dibujos sintéticos:

- **`isometrico_coordenadas.dxf`**: saneamiento dibujado desde el otro lado (+X hacia 210°), con rejilla en metros.
  - BF-1, un lavabo y una BF-2 suelta a otra cota caen en sus coordenadas al milímetro.
  - La rejilla no es tubería.
  - 1 m del isométrico = 1 m de la planta.
- **`isometrico_fontaneria.dxf`**: fría y caliente a la misma altura, con un ramal de caliente que cruza la fría.
  - Dos redes.
  - La caliente a 2400 mm.
  - Las dos tomas del lavabo con Ø16 y Ø20.
  - «AFS Ø25» y «ACS Ø25» en su red.
  - 0 choques.
- **`isometrico_electricidad.dxf`**: rejilla con marcas.
  - TC, IC, PL, HORNO, IX y cuadro, cada uno en sus coordenadas, con su altura y su circuito.

- **Fontanería** (`isometrico_fontaneria.dxf`, con rejilla): la llave general de la fría en su caja; la pareja de cocina, fría a 2300 y caliente a 2400, en sus coordenadas con su rótulo; la bomba de calor de Ø600 × 1500 en su sitio; cada toma con su instalación.
- **Encaje por puntos**: 40 mecanismos girados 58,4° y desplazados, con ±6 cm de error, 10 que faltan y 12 bloques de más: se halla el giro (±0,5°) y el desplazamiento (±15 cm); con puntos sin relación no se acepta ningún encaje.

Resultados:
- 645 comprobaciones superadas, 0 fallidas (04-12-2026).
- Comparación de planes con los planos de planta de las tres viviendas (saneamiento, fontanería, electricidad): ninguna diferencia antes/después. Las 6 «discrepancias» son la regla fija de «todas las válvulas y rejillas asociadas», que no cumplen los planos de electricidad (válvula y rejilla sueltas, igual antes).

## 6. Pendiente

- Probar dentro de Revit: válvulas cortando la tubería, caja, llaves de escuadra orientadas al muro y conectadas, bomba de calor, caché de familias de Autodesk;
  - colocación por coordenadas (con y sin plano vinculado);
  - agua fría y caliente con sus sistemas;
  - Electricidad: familias, caras de muro de la arquitectura vinculada, parámetros.
- Cuadro: confirmar si su «h» es la altura de su base o de su eje.
