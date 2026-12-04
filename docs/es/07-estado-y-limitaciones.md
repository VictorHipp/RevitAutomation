# 7. Estado y limitaciones

[← Índice](../../README.es.md) · [English](../en/07-status-and-limitations.md)

Estado a **25-11-2026** (versión 1.0.0).

## 7.1 Verificado

| Comprobación | Resultado | Dónde |
|---|---|---|
| Compilación de RevitAutomation + CAD-REV para Revit 2023, 2024, 2025, 2026 y 2027 contra la API de cada versión | 0 errores, 0 avisos | Fuera de Revit |
| Pruebas del motor (`CadMepRevit.Tests`) | 645 superadas, 0 fallidas (04-12-2026) | Fuera de Revit |
| ISO-REV con rejilla de coordenadas: isométricos reales de saneamiento, fontanería y electricidad de 3 viviendas tipo, comparados con sus planos de planta | Las 9 rejillas leídas (±0,5 mm). Saneamiento: bajantes y aparatos a 0–4 cm de los del plano de planta. Fontanería: agua fría y caliente separadas (100 mm), tomas de las dos, 1 choque listado. Electricidad: 48–54 puntos por vivienda con circuito y altura; encajados por puntos sobre el plano de electricidad (giros de 58–90°, 25–32 mecanismos a menos de 10 cm). En Revit, pendiente | Fuera de Revit (03-12-2026) |
| ISO-REV › Tuberías con un isométrico real de saneamiento de 3 viviendas tipo | Las 3 viviendas leídas en 3D: 21–23 tramos, 6 aparatos a su altura «h=», llegada a la bajante a −0,45, pendientes 2 %, Ø40–Ø110, dos bajantes en una de ellas; 10–13 codos y 3–5 tes por vivienda. En Revit, pendiente | Fuera de Revit (02-12-2026) |
| Plano real de tuberías frigoríficas pegado como bloque (cubierta con 16 unidades exteriores) con el botón Tuberías | Antes «no hay nada que modele»; ahora 55 tramos y 39 codos con la medida de sus rótulos «3/8:5/8» y las 16 unidades exteriores. En Revit, pendiente | Fuera de Revit (30-11-2026) |
| Plano pegado como bloque («A$C…», el que hace «Pegar como bloque» de AutoCAD): 7 planos de prueba metidos enteros en un bloque, tal cual y desplazado | Se leen y planifican igual que el plano suelto; en la comparación de planes solo cambian los pegados. En Revit, pendiente | Fuera de Revit (30-11-2026) |
| CAD-REV › Luminarias con `ejemplos/luminarias/luminarias_dificiles.dxf`: paneles girados y con escala, lineal en simetría, aplique con la normal invertida, emergencia, interruptor, bloque dinámico estirado («*U23») y habitaciones tipo (una girada) | 14 colocados en su sitio (6 familias y 8 marcadores), incluidos el bloque dinámico y las 5 luminarias de las habitaciones | Dentro de Revit 2027.4 (29-11-2026) |
| CAD-REV › Bandejas con `ejemplos/bandejas/bandejas_dificiles.dxf`: bandejas a doble línea (codos a inglete y con arcos, te, cruz, reducciones concéntrica, excéntrica y solo de alto, 45°, 135°) y tubos eléctricos (codo, te, cruz, Ø32 → Ø25) | 8 codos, 2 tes, 2 cruces y 4 reducciones creadas, 0 fallidas | Dentro de Revit 2027.4 (29-11-2026) |
| CAD-REV › Conductos con `ejemplos/conductos/conductos_dificiles.dxf` (doble línea): reducción concéntrica, EXCÉNTRICA, solo de alto, rectangular → redonda, te con reducción, codos, conductos redondos | 7 codos, 1 te y 7 reducciones creadas, 0 fallidas | Dentro de Revit 2027.4 (29-11-2026) |
| CAD-REV › Tuberías con planos sintéticos (`samples`, `ejemplos/codos/codos_dificiles.dxf`): codos, tes, reducción, pendiente 2 %, esquina de 135° en dos codos, quiebro de 3° sin codo, diagnóstico del informe | 13 de 13 codos creados, 0 fallidos | Dentro de Revit 2027.4 (28-11-2026) |
| Bajante en mitad de un tubo: ahora forma su te (antes quedaba «no admitida») | Comparación de planes: solo cambia esa unión, 0 cambios geométricos | Fuera de Revit (28-11-2026) |
| Pruebas de las herramientas (etiquetado, aislamiento, planos, región, PDF, salas, patinillo, llaves) | Todas superadas (≈ 830 comprobaciones de lógica en total con el motor) | Fuera de Revit |
| Instalador en una carpeta de prueba (`/destino:`) | Instala las versiones, quita los complementos antiguos y respeta los ajenos | Fuera de Revit |
| Versiones anteriores de CAD MEP | El complemento carga; se crearon conductos desde un plano real de climatización | Dentro de Revit 2025 (versión antigua) |

## 7.2 Pendiente de comprobar dentro de Revit

Las actualizaciones del 19-11-2026, 25-11-2026 y 27-11-2026 aún deben comprobarse dentro de Revit 2023–2027:

- 04-12-2026: **ISO-REV · fontanería con válvulas**: válvulas de corte cortando la tubería con su rótulo, caja de la llave general, llave de escuadra en cada toma (salida hacia la estancia), bomba de calor, agua caliente por encima de la fría; familias de Autodesk desde una caché local que se llena al cargarlas una vez. Fuera de Revit, las válvulas caen donde las del plano de fontanería; **sin probar dentro de Revit**.
- 03-12-2026: **ISO-REV con coordenadas y Electricidad**: rejilla «X=/Y=» leída y colocación sola (encima del plano de planta vinculado o en las coordenadas del proyecto); fontanería con agua fría y caliente separadas y comprobación de choques; botón nuevo **Electricidad** (tomas, mecanismos y apliques en la cara del muro más cercano, luminarias a su altura, circuito en Comentarios). Compila en 2023–2027, 641 pruebas y comparación de planes sin cambios; **sin probar dentro de Revit**. Detalle en `codigo/docs/ESPEC_ISOREV_COORDENADAS_ELECTRICIDAD_2026-12-03.md`.
- 02-12-2026: panel nuevo **ISO-REV** (Tuberías y Conductos; conductos probados solo con un isométrico sintético): vista previa y giro, clics en las bajantes, uniones, pendientes, bajadas a los aparatos, repetición en varios niveles y bajante continua entre plantas. Compila en 2023–2027 y pasan las pruebas (609) y la comparación de planes; **sin probar dentro de Revit**. Detalle en `codigo/docs/ESPEC_DESDE_ISOMETRICO_2026-12-02.md`.

- Que la pestaña, los desplegables y las herramientas copiadas aparecen y funcionan en todas las versiones.
- Creación real de codos, tes, cruces y reducciones; pendientes intactas tras recortar; aviso de los encuentros de cuatro tubos; cierre de huecos.
- En 3D: que válvulas y compuertas cortan los tramos; rejillas a la cota del conducto, orientadas y conectadas en el extremo o el lateral.
- Uniones de bandeja.
- 27-11-2026: codos, tes, cruces y reducciones de tubos eléctricos; tubos que se cruzan en el plano quedan rectos y sin unir; bajantes con el diámetro de su tubo y líneas «REVISAR» de círculos pequeños sin SUBE/BAJA. Detalle en `codigo/docs/ESPEC_UNIONES_TUBERIAS_Y_TUBOS_2026-11-27.md`.
- 02-12-2026: verificado dentro de Revit 2027 con un plano real de 3 viviendas: la caliente queda 100 mm por encima de la fría y se crean 20 de 21 bajadas. Después: escalones en Z de hasta 75 mm enderezados, trocitos de unión imposibles de hasta 75 mm quitados (dos tuberías a 5 cm junto a la bomba de calor) y reintento de la te de las bajadas; con ese plano, fuera de Revit, ningún codo con riesgo (antes 11); **sin probar de nuevo en Revit**.
- 02-12-2026: **agua fría y caliente**: la caliente 100 mm por encima de la fría; **bajadas** a las tomas de los aparatos (también dentro de la arquitectura exportada de Revit) con codo o te y altura estándar SUPUESTA; **llaves de corte** rellenas como válvula en línea si hay familia. Probado fuera de Revit con un plano real de 3 viviendas (12 aparatos, 21 bajadas, 15 llaves) y con `ejemplos/agua_fria_caliente/agua_fria_caliente.dxf`; 582 pruebas superadas; **sin probar dentro de Revit**. Además, un DWG que el lector no puede interpretar (por ejemplo, de AutoCAD 2000) ya no se confunde con «archivo bloqueado»: el aviso pide guardarlo como DWG 2018 o DXF.
- 01-12-2026: **sin forjado encima**, Tuberías, Conductos y Bandejas preguntan el nivel y la altura (a la cota del CAD en Revit o a una altura sobre el nivel); las redes sin cota y sus bajantes se mueven a esa altura. Y el cálculo con planos grandes ya no tarda minutos (flechas de pendiente: de 390 s a 26 s con un plano real de 7 plantas, mismo resultado). Compila en 2023–2027 y pasan las pruebas; **sin probar dentro de Revit** lo de la altura.
- 01-12-2026: **plano con varias plantas**: se detectan (por el espacio vacío entre ellas), se nombran por su título, se propone la del nivel y se coloca donde está dibujada o alineada por los ejes o el marco sobre la planta de referencia; los esquemas y leyendas aparte no se modelan. Probado fuera de Revit con un plano real de 7 plantas apiladas y 20 esquemas (las 7 bien nombradas y alineadas) y con `ejemplos/varias_plantas/varias_plantas.dxf`; 574 pruebas superadas; **sin probar dentro de Revit**.
- 01-12-2026: **elegir el plano de una lista** de los CAD del proyecto y **modelar solo una zona** (rectángulo en la planta). Compila en 2023–2027 y pasan las pruebas fuera de Revit (566) y la comparación de planes; **sin probar dentro de Revit**: que la lista sale con todos los CAD, que el rectángulo recorta bien sobre un CAD movido y girado y que lo de fuera aparece en el informe. Detalle en `codigo/docs/ESPEC_PROYECTOS_INICIADOS_2026-12-01.md`, apartado 5.
- 02-12-2026: **Preparar proyecto** busca sola la plantilla Sistemas (configuración de Revit, cualquier unidad, versiones anteriores; si no, la pide una vez y la recuerda). Antes solo miraba en `C:\ProgramData\…` y fallaba en un PC con Revit en D:. Probado fuera de Revit (6 casos con carpetas de prueba y en este equipo para 2023–2027); **sin probar dentro de Revit en ese PC**.
- 01-12-2026: botón **Preparar proyecto** (panel Proyecto) y su oferta al empezar Tuberías, Conductos y Bandejas. Compila en 2023–2027 y **funciona dentro de Revit** (probado el 01-12-2026: copia de la plantilla Sistemas todas las familias que faltan). Falta probarlo en las demás versiones de Revit y en un modelo colaborativo. Detalle en `codigo/docs/ESPEC_PROYECTOS_INICIADOS_2026-12-01.md`.
- 28-11-2026: diagnóstico de codos en el informe (giro, tramos reales, riesgo y familias del tipo en cada unión no creada; uniones que Revit borra al confirmar, ya descontadas; resumen de motivos en «UNIONES»). Detalle en `codigo/docs/ESPEC_DIAGNOSTICO_CODOS_2026-11-28.md`.
- Alineación sobre un CAD vinculado movido y girado: **verificada en Revit 2027.4 el 28-11-2026** (vínculo «centro a centro» y girado 21°: 41 de 42 puntos encajan y todo queda encima). Falta en 2023–2026.
- Colocación de familias genéricas.
- Regla «sigue el techo»: subidas con dos codos, alineación de subidas rectangulares, falsos techos, forjados de modelos vinculados.

Revise `Posición`, `UNIONES`, «Pendiente antes y después», «Huecos cerrados», «ALTURA SEGÚN EL TECHO» y «ACCESORIOS, TERMINALES Y EQUIPOS DE RED» en `ultimo_informe.txt`.

## 7.3 Limitaciones conocidas

- Solo se lee el **espacio modelo**. Los arcos y las polilíneas curvas se aproximan por cuerdas. Las XREF sin cargar se avisan, no se leen. Lo pegado como bloque («A$C…») se lee por dentro; otros bloques con nombre que contengan el plano entero, no (salvo sus luminarias): descompóngalos en AutoCAD.
- Las uniones dependen de las preferencias de enrutamiento del tipo; Revit puede rechazar tramos más cortos que la pieza.
- Una reducción excéntrica (ejes paralelos desplazados como mucho la mitad de la diferencia de anchos) se une; otra transición descentrada (los ejes ni se cortan ni son paralelos) queda sin unir.
- Los encuentros de cuatro tuberías los resuelve el técnico (los tubos eléctricos sí llevan cruz desde el 27-11-2026).
- Las uniones necesitan familias en el proyecto: con la plantilla **Sistemas** de Revit ya están. En un proyecto sin uniones (plantilla de arquitectura, construcción o ninguna), si no hay biblioteca ni familias de reserva, no se crea ninguna y el informe dice cómo resolverlo (plantilla Sistemas o Gestionar › Transferir normas de proyecto). Ver [Instalación § 2.4](02-instalacion.md#24-uniones-plantilla-sistemas-y-familias-opcionales).
- Las reducciones de saneamiento son concéntricas (la excéntrica necesita una familia que no hay).
- Zonas de equipos dibujadas con mucho detalle (filtros, válvulas y bridas con líneas sueltas) pueden dar piezas de anchos raros: revíselas.
- Los marcadores 3D (`DirectShape`) no tienen conectores: no se conectan ni forman sistemas.
- Tuberías frigoríficas: un tubo por línea con el diámetro del mayor (gas); el de líquido no se modela.
- Los bloques en simetría se colocan girados, no reflejados: revíselos si su familia no es simétrica. Los bloques dinámicos se reconocen por su nombre original solo si el archivo conserva el enlace de AutoCAD (`AcDbBlockRepBTag`); si no, quedan como «*U…».
- Las familias basadas en cara o con anfitrión no se colocan directamente (las de techo se apoyan en un plano de referencia horizontal «CAD-REV · techo …»); si no, se crea un marcador y se informa.
- No se crean puertas, ventanas, suelos ni circuitos eléctricos.
- Las alturas que no da la planta son `SUPUESTO` y hay que revisarlas.
- Solo DWF 6 del espacio modelo (no DWFx).
- En zonas muy densas (baños, junto a aparatos) pueden quedar sin unir algunos encuentros de 5 o 6 tubos; el informe los lista.
- ISO-REV: solo isométricos a 30° y a una línea (los conductos a doble línea aún no) (no perspectiva caballera); no coloca aparatos sanitarios ni el bote sifónico; los puntos donde llegan 3 o más tubos (bote, dos colectores al mismo punto de la bajante) quedan sin unir; sin rejilla de coordenadas, una bajante sin unir a la principal queda donde la estima el dibujo. Electricidad: no modela tubos ni canalizaciones (no están en el isométrico); la cara del muro se busca a menos de 700 mm.

## 7.4 Posibles siguientes pasos

Según las notas de traspaso del proyecto (`codigo/TRASPASO_PROYECTO.txt`):

1. Hacer dentro de Revit todas las comprobaciones de 7.2 y corregir lo que indiquen los informes.
2. Importar varios planos a la vez (arquitectura + instalaciones) o resolver las XREF.
3. Conectar tramos a equipos con el conector desviado (tramo corto o codo en lugar de rechazar).
4. Circuitos eléctricos desde las tomas hasta un cuadro elegido.
5. Puertas y ventanas en los huecos de los muros.
6. Si se quiere, publicar el instalador como «Release» de GitHub cuando ya no lleve dentro familias de Autodesk.
