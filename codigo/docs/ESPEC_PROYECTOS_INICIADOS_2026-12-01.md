# Proyectos ya iniciados: preparar el proyecto, elegir el CAD, convivir con lo modelado y revisiones (01-12-2026)

Estado: **fase 1 implementada** (`Revit/ProjectPreparer.cs`, `Commands/Proyecto/PrepararProyectoCommand.cs`, panel «Proyecto», oferta en `ModelFromCadCommand`); compila en 2023–2027, pasan las pruebas fuera de Revit y **funciona dentro de Revit** (probado por el usuario el 01-12-2026: copia de la plantilla Sistemas todas las familias que faltan). Falta probarlo en las demás versiones y en un modelo colaborativo. **Fase 2 implementada** (`Ui/CadPickerForm.cs`, `CadPlacement.ProjectCads`, `Core/DrawingZone.cs`, `ModelInventory.ReasonOutsideZone`): compila en 2023–2027, pasan las pruebas fuera de Revit (566, con `ZoneTests`) y la comparación de planes sin cambios; **sin probar dentro de Revit**. Fases 3 a 5 sin implementar.

## 1. Motivo

Hasta ahora RevitAutomation daba por hecho un proyecto nuevo creado con la plantilla «Sistemas» de Revit. En la práctica, muchos proyectos ya están iniciados:

- con otra plantilla (de arquitectura, de construcción, o la propia de la oficina), a la que le faltan tipos, sistemas o uniones;
- colaborativos (archivo central con subproyectos);
- con varias plantas y varios CAD vinculados, de los que solo se quiere modelar uno;
- con instalaciones ya modeladas a mano, que hay que respetar y a las que hay que conectarse;
- que reciben revisiones del plano a lo largo del proyecto.

Objetivo: que todas las herramientas se puedan usar en esos proyectos **trabajando con lo que el proyecto ya tiene y completando solo lo que le falta**.

## 2. Orden de trabajo recomendado (para el usuario)

Este orden se pondrá también en la documentación de usuario (`docs/es/03-guia-de-uso.md` y `docs/en/03-user-guide.md`):

1. **Preparar proyecto** (una vez por proyecto, y otra si alguien borra tipos): completa lo que falte desde la plantilla Sistemas.
2. **Vincular el CAD** (Insertar › Vincular CAD), si no lo está.
3. **Modelar** con los botones de CAD-REV, eligiendo el CAD de la lista y, si se quiere, una zona.
4. **Revisar el informe** (`ultimo_informe.txt`): uniones, duplicados evitados, conexiones con lo existente, correspondencias capa → tipo.
5. Con **cada revisión del plano**: volver a vincular el CAD nuevo y repetir el botón. Solo se sustituye lo que creó CAD-REV y nadie ha tocado.

## 3. Fases de desarrollo

Cada fase se prueba dentro de Revit antes de empezar la siguiente.

| Fase | Qué | Apartado |
|---|---|---|
| 1 | Botón «Preparar proyecto» | 4 |
| 2 | Elegir el CAD de una lista y, opcionalmente, una zona | 5 |
| 3 | Convivir con lo ya modelado y conectarse a ello | 6 |
| 4 | Correspondencias capa del CAD → tipo y sistema del proyecto | 7 |
| 5 | Revisiones del plano sin tocar el trabajo manual | 8 |

## 4. Fase 1. Botón «Preparar proyecto»

### 4.1 Dónde

Panel nuevo **«Proyecto»**, el **primero** de la pestaña RevitAutomation (a la izquierda de CAD-REV), con un botón grande **«Preparar proyecto»**. Sirve para todas las herramientas de la pestaña, no solo para CAD-REV.

### 4.2 Qué hace

Abre por debajo (sin mostrarla) la plantilla **Sistemas** instalada con Revit y copia al proyecto abierto **solo lo que le falte**:

| Grupo | Qué se copia | Lo usa |
|---|---|---|
| Tuberías | Tipos de tubería y de tubería flexible, tipos de sistema de tuberías, uniones de tubería (codos, tes, cruces, transiciones, reductores…) | CAD-REV › Tuberías, Instalaciones |
| Conductos | Tipos de conducto (rectangular, redondo, oval) y de conducto flexible, tipos de sistema de conductos, uniones y accesorios de conducto | CAD-REV › Conductos |
| Bandejas y tubos | Tipos de bandeja de cables y de tubo, sus uniones | CAD-REV › Bandejas |
| Familias de red | Luminarias, dispositivos de iluminación, eléctricos, de datos y telefónicos, equipos eléctricos y mecánicos, terminales de aire, aparatos sanitarios, rociadores | CAD-REV › Luminarias, Equipos y PCI |
| Etiquetas | Familias de etiqueta de tubería, conducto, bandeja, tubo, luminaria y equipos | Etiquetado |
| Planos | Cajetines (bloques de título) y plantillas de vista | Documentación › Planos |
| Aislamientos | Tipos de aislamiento de tubería y de conducto | Instalaciones › Aislamiento RITE |

Se copia todo aunque todavía no se vaya a usar, para que el proyecto quede listo.

### 4.3 Reglas

1. **Nunca se sobrescribe nada del proyecto.** Si ya existe un tipo, una familia o un cajetín con el mismo nombre, se conserva el del proyecto y no se copia el de Sistemas.
2. **Tipos del proyecto sin uniones:** si un tipo de tubería, conducto, bandeja o tubo del proyecto no tiene codo, te, cruz o transición, se le **añaden las uniones de Sistemas** en sus preferencias de enrutamiento (o en sus parámetros de unión, en bandejas y tubos). No se cambia nada más del tipo.
3. **Un solo Ctrl+Z** deshace todo lo que hizo el botón (`TransactionGroup` asimilado).
4. **Informe** al terminar: qué se copió, qué ya existía y se conservó, a qué tipos se les añadieron uniones y qué no se pudo hacer y por qué. Se guarda como los demás informes.
5. **Plantilla** (cambiado el 02-12-2026: en otro PC con Revit en D: daba «No se encuentra la plantilla»): se busca sola, esté donde esté (`Core/TemplateFinder.cs`), en este orden: la de la última vez (`%APPDATA%\CadMepRevit\plantilla_sistemas_<año>.txt`); las configuradas en Revit (Opciones › Ubicaciones de archivos, del `Revit.ini` de esa versión, en C:, D:, red…) y la plantilla por defecto de Revit; `<unidad>:\ProgramData\Autodesk\RVT <año>\Templates` en cada unidad; las de versiones anteriores (nunca posteriores, que no se abren); y una búsqueda acotada por las unidades (carpetas Autodesk, Revit, plantillas…, máximo 6 s). Nombres `Systems…`, `Sistemas…` y equivalentes en otros idiomas; primero en español, luego métrica/inglés. Se prueba cada candidata hasta que una se abre y se recuerda. Si no hay ninguna, se pide el archivo una vez (y se recuerda); si se cancela, el mensaje dice dónde se ha buscado y no se cambia nada.
6. **Modelo colaborativo:** lo copiado queda en el subproyecto que Revit asigne a los tipos (los tipos no van en subproyectos de usuario). Si algún elemento necesario está prestado a otro usuario, se informa y se sigue con el resto.

### 4.4 Desde los demás botones

Cada botón de CAD-REV (y las herramientas que dependen de tipos, familias o cajetines) comprueba al empezar si falta algo de lo que necesita. Si falta, pregunta: «Al proyecto le faltan … ¿Preparar el proyecto ahora?» (**Sí** ejecuta lo mismo que el botón y sigue; **No** sigue como hasta ahora, con los avisos de siempre).

### 4.5 Puntos técnicos a comprobar

- Copiar tipos entre documentos con `ElementTransformUtils.CopyElements(origen, ids, destino, Transform.Identity, CopyPasteOptions)`, con un `IDuplicateTypeNamesHandler` que devuelva `UseDestinationTypes` (regla 1). Comprobar que arrastra las familias de unión y las preferencias de enrutamiento de los tipos copiados.
- Abrir la plantilla con `Application.OpenDocumentFile` sin transacción abierta en el proyecto; cerrarla sin guardar.
- Familias que no van ligadas a un tipo (luminarias, etiquetas, cajetines): `EditFamily` en la plantilla y `LoadFamily` en el proyecto, con `IFamilyLoadOptions` que no sobrescriba.
- Compatibilidad con la API de 2023 (`RevitIds`), y probar en 2023–2027.
- Sustituye a la tarea propuesta «copiar uniones de la plantilla Sistemas».

## 5. Fase 2. Elegir el CAD y la zona

1. Al pulsar un botón de CAD-REV sale un **cuadro con la lista de todos los CAD del proyecto**, vinculados e importados: nombre del archivo, nivel o vista donde está, si es «solo vista actual» y si está visible en la vista activa. Viene preseleccionado el que esté seleccionado en la vista o, si no, el visible en la vista activa.
2. **Zona (opcional):** casilla «Modelar solo una zona»: al aceptar, se dibuja un rectángulo en la vista y solo se modela lo del CAD que cae dentro.
3. Se lee el archivo del CAD elegido. El cuadro de abrir archivo solo aparece si el CAD no está vinculado ni importado (o su archivo no se encuentra).
4. **Varias plantas en el mismo CAD** (añadido el 01-12-2026, `Core/DrawingFloors.cs`, `Ui/FloorPickerForm.cs`): después de elegir el nivel, el dibujo se separa en grupos por el espacio vacío (rejilla de 1 m, se unen los que están a menos de 3 m y los que se solapan). Son **plantas** los grupos de al menos 8 m de lado y 1/3 del mayor; los demás (esquemas de principio, leyendas, cuadros) **nunca se modelan**. Nombre: el título dentro o junto a la planta («Baja», «Primera», «Planta 2», «Sótano», «Cubierta», «N01»…), las etiquetas de sala con «PLANTA_Nxx» o la posición. Orden: sótano −1, baja 0, primera 1…, cubierta 1000; se propone la planta cuyo nombre u orden coincide con el nivel. Con 2 o más plantas se pregunta cuál (o «Todas», si son partes de la misma planta) y dónde: *donde está dibujada* o *encima de la planta de referencia*, alineada por las etiquetas de los ejes (al menos 3 iguales) o por el marco del mismo tamaño; la colocación se recuerda por plano durante la sesión. Con una sola planta de al menos 20 m de lado, los dibujos aparte también se quitan. En un plano de casos pequeños (menos de 8 m) no se toca nada. Probado con un plano real de 7 plantas apiladas y 20 esquemas: 7 plantas bien nombradas, alineación por 83 etiquetas de ejes y, en el sótano sin ejes, por el marco.
5. Implementación: los tramos se recortan en el borde (Liang–Barsky en las coordenadas de la vista, con la posición del CAD de `CadPlacement.Find`); círculos, bloques y dibujo de luminarias entran por su centro; textos, cotas, flechas y directrices de todo el plano se conservan para leer medidas. Lo que queda entero fuera va al informe como «Fuera de la zona elegida». Si el plano no se puede situar sobre un CAD del proyecto, o en la zona no hay nada, se avisa y no se modela.

## 6. Fase 3. Convivir con lo ya modelado y conectarse

1. **Duplicados:** antes de crear un tramo, se busca en el proyecto un tubo, conducto, bandeja o tubo eléctrico con el mismo recorrido (ejes a menos de 50 mm en toda su longitud). Si existe, **no se crea** el nuevo y el informe lo lista («ya modelado»). Igual con familias (misma categoría a menos de 50 mm).
2. **Conexión:** si un extremo de un tramo nuevo queda a **50 mm o menos** del extremo libre (conector sin conectar) de un elemento existente **del mismo sistema**, se conectan con el codo, la te o la reducción que corresponda. Si son de sistemas distintos, no se conectan y se avisa.
3. **Nunca se modifica ni se borra un elemento existente** para conseguir la conexión. Si la conexión exige moverlo, no se hace y se avisa.
4. **Modelo colaborativo, subproyecto (se adapta):** si existe un subproyecto cuyo nombre encaja con la instalación (fontanería, saneamiento, clima/climatización/HVAC, electricidad, iluminación, PCI/incendios o MEP), los elementos nuevos van a ese; si no, al subproyecto activo. El informe dice cuál se ha usado. Los elementos prestados a otro usuario no se tocan y se informa.

## 7. Fase 4. Correspondencias capa del CAD → tipo y sistema del proyecto

1. Cuando CAD-REV no está seguro de qué tipo y sistema del proyecto corresponden a una capa (los nombres de la oficina no se parecen a los que espera), muestra una tabla: capa → tipo propuesto → sistema propuesto, para corregir.
2. **«La primera vez»** = la primera vez que se usa un botón de CAD-REV **en ese proyecto** y aparece esa capa. No depende de abrir el proyecto ni de instalar RevitAutomation.
3. La respuesta se guarda **dentro del archivo del proyecto** (almacenamiento extensible de Revit): no se vuelve a preguntar en ese proyecto, tampoco a otros usuarios del modelo colaborativo.
4. También se guarda en el PC como **sugerencia de la oficina** (junto a `reglas_reconocimiento.json`) para proponerla en otros proyectos con los mismos nombres.

## 8. Fase 5. Revisiones del plano

1. Todo lo que crea CAD-REV lleva una **marca interna** (almacenamiento extensible): botón, archivo del CAD, fecha y una huella de su geometría y su tipo al crearlo.
2. Al volver a pulsar el botón con el plano revisado:
   - **Sin marca** (modelado a mano): **nunca se toca**.
   - **Con marca y sin cambios** desde que se creó: se sustituye por lo del plano nuevo.
   - **Con marca y modificado** por un técnico (otra geometría, otro tipo, otro tamaño): **se respeta** y el informe lo lista para revisar.
   - **Con marca, sin cambios y que ya no está en el plano**: se borra y se lista en el informe (se deshace con Ctrl+Z).
3. Todo en un solo Ctrl+Z.

## 9. Verificación

Cada fase se verifica por separado, distinguiendo: compilación (5 años), pruebas fuera de Revit, comparación de planes si cambia el motor y prueba dentro de Revit. Casos de prueba dentro de Revit:

- Fase 1: proyecto sin plantilla; proyecto de Fontanería (le faltan las uniones de conducto); proyecto con un tipo propio sin uniones; proyecto colaborativo. Comprobar que no se sobrescribe nada y que un Ctrl+Z lo deshace todo.
- Fase 2: proyecto con tres CAD vinculados en plantas distintas; zona dibujada sobre medio plano.
- Fase 3: modelar dos veces el mismo plano (la segunda no debe crear nada); tramo nuevo que termina en un tubo modelado a mano.
- Fase 4: proyecto con tipos de nombres propios.
- Fase 5: plano revisado con un tramo movido, uno borrado y uno nuevo, y un tramo retocado a mano.
