# Accesibilidad · Accessibility

**Español** · [English](#english)

## Español

### Compromiso

Queremos que RevitAutomation pueda usarlo cualquier técnico, también quien trabaja solo con teclado, con lector de pantalla, con aumento de pantalla o con alto contraste. Esta declaración explica, con honestidad, qué se cumple hoy, qué no y cómo avisar de una barrera.

### Entorno con soporte

- Complemento de **Autodesk Revit 2023, 2024, 2025, 2026 y 2027** en Windows 10/11. La cinta, las ventanas propias de Revit y su accesibilidad dependen de Revit.
- Las ventanas del complemento son **Windows Forms** y los avisos son **TaskDialog** de Revit o cuadros de mensaje de Windows.
- La documentación está en Markdown, en español e inglés, y se lee en GitHub o en cualquier editor de texto.

### Lo que ya funciona

- **Botones con texto.** Cada botón de la cinta tiene su nombre escrito, no solo un icono, y algunos tienen descripción emergente.
- **Teclado.** La mayoría de las ventanas aceptan **Intro** para aceptar y **Esc** para cancelar, y todo lo que hace un botón se deshace con un solo **Ctrl+Z**.
- **Escalado de pantalla.** Las ventanas se adaptan a la escala de Windows (125 %, 150 %…).
- **Informes en texto plano.** Cada operación termina con un informe `.txt` (`%LOCALAPPDATA%\CadMepRevit\ultimo_informe.txt`) que se puede leer con cualquier lector de pantalla, aumentar o copiar.
- **Mensajes de error explicativos.** Dicen qué ha fallado y cómo corregirlo, sin depender de colores ni iconos.

### Limitaciones conocidas

- **Solo en español.** La interfaz, los avisos y los informes del complemento están en español; la documentación también está en inglés.
- **No se ha probado con lectores de pantalla** (Narrador, NVDA, JAWS). Casi ningún control tiene nombre accesible propio, así que el lector lee lo que Windows deduce del control.
- **Orden de tabulación** no definido a mano: sigue el orden en que se crearon los controles y puede no ser el lógico.
- **Colores fijos.** Algunas ventanas usan colores propios que no siguen el modo de **alto contraste** de Windows.
- **Iconos generados** sin variante de alto contraste.
- **La propia tarea es visual.** Revisar el modelo 3D y su posición sobre el CAD exige ver la vista de Revit; el informe ayuda, pero no lo sustituye.

### Cómo avisar de una barrera

Abre una [issue](https://github.com/VictorHipp/RevitAutomation/issues/new/choose) con la plantilla **«Fallo»**, elige la herramienta afectada y empieza el título con **[Accesibilidad]**. Indica qué tecnología de apoyo usas (lector de pantalla, aumento, solo teclado, alto contraste…), la versión de Revit y qué te impide hacer. Como en cualquier issue, **no adjuntes planos ni datos de clientes**.

Intentaremos responder en un plazo de 14 días y, si no se puede corregir pronto, propondremos una forma alternativa de hacer la tarea.

---

## English

### Commitment

We want RevitAutomation to be usable by every technician, including people who work keyboard-only, with a screen reader, with screen magnification or in high contrast. This statement honestly explains what works today, what does not, and how to report a barrier.

### Supported environment

- Add-in for **Autodesk Revit 2023, 2024, 2025, 2026 and 2027** on Windows 10/11. The ribbon, Revit's own windows and their accessibility depend on Revit.
- The add-in's windows are **Windows Forms**; messages are Revit **TaskDialogs** or Windows message boxes.
- The documentation is Markdown, in Spanish and English, readable on GitHub or in any text editor.

### What already works

- **Text-labelled buttons.** Every ribbon button shows its name, not just an icon, and some have tooltips.
- **Keyboard.** Most windows accept **Enter** to confirm and **Esc** to cancel, and everything one button does is undone with a single **Ctrl+Z**.
- **Display scaling.** Windows follow the Windows scale setting (125 %, 150 %…).
- **Plain-text reports.** Every run ends with a `.txt` report (`%LOCALAPPDATA%\CadMepRevit\ultimo_informe.txt`) that any screen reader can read, and that can be enlarged or copied.
- **Explanatory error messages.** They say what failed and how to fix it, without relying on colour or icons.

### Known limitations

- **Spanish only.** The add-in's interface, messages and reports are in Spanish; the documentation is also in English.
- **Not tested with screen readers** (Narrator, NVDA, JAWS). Almost no control has its own accessible name, so the reader announces whatever Windows infers from the control.
- **Tab order** is not set explicitly: it follows the order in which controls were created and may not be logical.
- **Fixed colours.** Some windows use their own colours, which do not follow Windows **high-contrast** mode.
- **Generated icons** have no high-contrast variant.
- **The task itself is visual.** Reviewing the 3D model and its position over the CAD requires seeing the Revit view; the report helps but does not replace it.

### Reporting a barrier

Open an [issue](https://github.com/VictorHipp/RevitAutomation/issues/new/choose) with the **«Fallo · Bug report»** template, choose the affected tool and start the title with **[Accesibilidad]**. Say which assistive technology you use (screen reader, magnifier, keyboard only, high contrast…), your Revit version and what it stops you from doing. As with any issue, **do not attach drawings or client data**.

We aim to reply within 14 days and, if a fix cannot be made soon, to suggest another way to complete the task.
