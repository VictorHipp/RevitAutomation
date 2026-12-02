# Agua fría y caliente sin solaparse, bajadas a los aparatos y llaves de corte (02-12-2026)

Estado: **implementado** (`Core/WaterInlets.cs`, `CadReader.CaptureSanitary`, `Revit/MepBuilder.Drops.cs`, `ModelFromCadCommand.SeparateHotWater`, `BuildPlan.Drops/SegmentServices/HotLiftMm`); compila en 2023–2027, pasan 582 pruebas (`WaterInletTests`) y, con un plano real de 3 viviendas, se detectan 12 aparatos, 21 bajadas y 15 llaves; **sin probar dentro de Revit**.

## 1. Motivo

En los planos de fontanería de viviendas (agua fría AF y caliente ACS):

- Las dos redes van juntas y se cruzan en planta. Modeladas a la misma altura se solapan.
- Las tuberías van por el techo y **bajan** a las tomas de los aparatos. En los planos exportados de Revit, cada aparato sanitario (lavabo, inodoro, ducha, fregadero…) es un bloque dentro de la arquitectura que trae dibujadas sus tomas: un **lazo** (dos triángulos unidos por la punta, la llave del aparato), una **flecha** que indica que baja y, a veces, un círculo. La tubería termina junto a la toma o pasa por al lado.
- Sobre la propia tubería hay **llaves de corte** dibujadas como dos triángulos rellenos (SOLID) unidos por la punta, en la capa de la tubería.

## 2. Decisiones del usuario

| Tema | Decisión |
|---|---|
| Separación AF / ACS | Toda la red de **ACS (y su retorno) 100 mm por encima** de la de AF, en cualquier modo de altura. |
| Altura de la toma | La que diga el plano junto a la toma; si no, una **altura estándar SUPUESTA** por aparato, para que el técnico la ajuste. |
| Alturas estándar (eje de la toma sobre el nivel) | Lavabo 550 · fregadero 550 · bidé 250 · inodoro 200 · ducha 1000 · bañera 700 · lavadora 800 · lavavajillas 500 · otros 600 mm. |
| Tubería que termina junto a la toma | Bajada vertical en el extremo, con codo. |
| Tubería que pasa junto a la toma | **Te** en el punto de la tubería más cercano a la toma y bajada vertical ahí. La planta no cambia. |
| Símbolo dudoso | **No se pone bajada**; se lista en el informe. |
| Llaves de corte | **Familia de válvula** si la hay (proyecto o biblioteca), cortando el tramo; si no, la tubería sigue entera y el informe dice dónde iba. |

## 3. Comportamiento

1. **Lectura** (`CadReader`): los bloques de aparatos sanitarios, también dentro de otros bloques (arquitectura exportada de Revit), se guardan con su nombre, su posición y sus líneas (`CadDrawing.SanitaryFixtures`). Los SOLID del espacio modelo se guardan como triángulos (`CadDrawing.SolidTriangles`).
2. **Lazos** (`Core/WaterInlets.cs`): un lazo es un punto donde acaban cuatro líneas, dos a cada lado, y las de cada lado están unidas por su base (dos triángulos opuestos por el vértice). Se buscan en las líneas de cada aparato (tomas) y en los triángulos SOLID de las capas de tubería (llaves de corte).
3. **Bajadas**: por cada aparato con tomas, cada toma se asigna a la tubería de agua más cercana (a menos de 600 mm), sin repetir servicio en el mismo aparato; el inodoro, la lavadora y el lavavajillas solo llevan agua fría. Si la tubería termina a menos de 200 mm de su punto más cercano a la toma, la bajada va en el extremo; si no, con te. La altura es la del texto «h=…» / «cota …» a menos de 600 mm de la toma o la estándar del aparato (SUPUESTA).
4. **Separación**: las redes de ACS y retorno con altura supuesta suben 100 mm (con sus bajantes). Con la regla «sigue el techo», el agua fría queda 100 mm más abajo que la caliente bajo el forjado.
5. **Llaves**: cada lazo relleno sobre una tubería se convierte en un bloque equivalente «VÁLVULA DE CORTE» en el sitio y la dirección del tramo; lo coloca la lógica de accesorios en línea que ya existe.
6. **Revit** (`MepBuilder.Drops.cs`): después de los tramos, el techo, las uniones y los accesorios, cada bajada se crea como tubería vertical del mismo tipo, sistema y diámetro, con codo o te. Si Revit no puede crear la pieza, se deshace solo esa bajada y se informa.
7. **Informe**: apartado «BAJADAS A APARATOS» (aparato, servicio, altura y si es SUPUESTA, creadas y no creadas con el motivo) y la separación usada.

## 3b. Ajustes tras la prueba en Revit (02-12-2026)

Prueba del usuario en Revit 2027 con el plano real: separación correcta y 20 de 21 bajadas. Fallaban 2 tes y 2 codos y una te de bajada, todos junto a las bombas de calor, donde el CAD dibuja dos tuberías de la misma agua a 41–57 mm unidas por trocitos de ese tamaño (dos piezas pegadas, donde no caben).

- `NetworkBuilder.StraightenJogs` (solo Tuberías, `PlanDefaults.MaxPipeJogMm` = 75): un escalón en Z (tramo corto entre dos paralelos que siguen en sentidos opuestos) se quita y el lado más corto, si acaba libre o sigue en la dirección del movimiento, se alinea con el otro y se une a él.
- `NetworkBuilder.RemoveShortLinks`: un tramo de hasta 75 mm unido por sus dos extremos a otros de la misma capa (U pequeña, dos tes o dos codos pegados) se quita; los trocitos que quedan sueltos también. El usuario confirmó que esas U son errores del CAD.
- `MepBuilder.BuildDrops`: si la te no cabe, se prueba a 120 y 240 mm a cada lado y, si la tubería acaba a menos de 400 mm, en su extremo con codo.
- Resultado fuera de Revit con el plano real: 53 codos sin riesgo de 53 (antes 11 con riesgo).

## 4. Verificación

- Fuera de Revit: pruebas con un plano sintético (aparatos con tomas dentro de un bloque de arquitectura, AF y ACS que se cruzan, una tubería que termina y otra que pasa, llaves rellenas) y con el plano real del usuario (sin guardar nada de él).
- Dentro de Revit: que AF y ACS no se toquen, que las bajadas llegan a la altura de la toma con su codo o te, y que las llaves cortan el tramo si hay familia.
