# Cómo colaborar · Contributing

**Español** · [English](#english)

## Español

Gracias por querer mejorar RevitAutomation. Antes de empezar, lee el [código de conducta](CODE_OF_CONDUCT.md).

### ⚠ Confidencialidad, lo primero

Los planos con los que se trabaja suelen ser de proyectos de clientes. En issues, pull requests, commits, código, pruebas y documentación **nunca**:

- adjuntes ni subas planos reales (DWG, DXF, DWF, PDF), informes de CAD-REV ni capturas con datos del proyecto;
- escribas nombres de proyectos, códigos de proyecto, nombres de clientes ni de personas de los proyectos;
- subas `Pruebas/`, `FIRMAS_*.json` ni las familias de Autodesk (`codigo/familias_uniones/*.rfa`).

Si un fallo solo se ve en un plano real, reprodúcelo con un **plano sintético** con capas y nombres genéricos (ver `codigo/ejemplos/` y las pruebas `*CaseTests`), o describe la geometría con palabras.

### Avisar de un fallo o proponer una mejora

Abre una [issue](https://github.com/VictorHipp/RevitAutomation/issues/new/choose) con la plantilla correspondiente. Indica la versión de Revit, el botón, qué esperabas y qué ha pasado, y copia del informe (`%LOCALAPPDATA%\CadMepRevit\ultimo_informe.txt`) solo las líneas útiles, sin nombres del proyecto.

Para problemas de seguridad, sigue [SECURITY.md](SECURITY.md).

### Cambiar el código

1. Prepara el PC y compila como se explica en [Desarrollo](docs/es/04-desarrollo.md). Las reglas del código están en [`codigo/CLAUDE.md`](codigo/CLAUDE.md).
2. Crea una rama desde `main` (`git switch -c mejora/descripcion-corta`).
3. Haz el cambio:
   - Textos de la cinta, cuadros de diálogo, informes y comentarios en **español**. Los mensajes de error dicen qué ha fallado y cómo corregirlo.
   - Las reglas de reconocimiento sirven para planos de cualquier oficina: nunca se ajustan a un nombre de archivo, una capa concreta o un solo plano.
   - Todo lo que hace un botón cabe en un solo Ctrl+Z (`TransactionGroup`).
   - Los valores supuestos se marcan `SUPUESTO` en el informe.
   - El código compila con las cinco versiones de Revit (2023–2027).
4. Comprueba:
   - Compilación de los cinco años sin errores ni avisos.
   - `tests/CadMepRevit.Tests`: todas las pruebas superadas.
   - Si cambia CAD-REV, la comparación de planes (`Compare-Plans.ps1`) con todos los planos y los cinco botones. Ver [Pruebas](docs/es/06-pruebas.md).
5. Si cambia el comportamiento, actualiza la documentación **en los dos idiomas** (`docs/es/` y `docs/en/`) y, si hace falta, una especificación `codigo/docs/ESPEC_*.md`.
6. Abre una pull request contra `main` y rellena la plantilla.

### Commits

- Un commit por cambio, con mensaje en español: `tipo(ámbito): qué cambia`. Tipos: `feat`, `fix`, `docs`, `test`, `refactor`. Ejemplos: `fix(cad-rev): te de una bajante en mitad de un tubo`, `docs: guía de uso de luminarias`.
- El autor del commit es la persona que hace el cambio, con el correo de su cuenta de GitHub (o el `…@users.noreply.github.com` que GitHub le da). Si has usado un asistente de IA, déjalo indicado con una línea final `Asistido-por: <herramienta>`.

### Reconocimiento

Las personas que colaboran aparecen, con su consentimiento, en «Autores y colaboradores» del [README](README.es.md). El proyecto se publica con la [licencia PolyForm Noncommercial 1.0.0](LICENSE) y su titular puede licenciarlo también comercialmente. Por eso, **antes de enviar una contribución** hay que ceder por escrito al titular los derechos de explotación sobre lo que se aporta: escribe a **victor.hipp@proton.me**.

---

## English

Thank you for wanting to improve RevitAutomation. Before you start, read the [code of conduct](CODE_OF_CONDUCT.md).

### ⚠ Confidentiality first

The drawings this project works with usually come from client projects. In issues, pull requests, commits, code, tests and documentation, **never**:

- attach or upload real drawings (DWG, DXF, DWF, PDF), CAD-REV reports or screenshots with project data;
- write project names, project codes, client names or names of people from projects;
- commit `Pruebas/`, `FIRMAS_*.json` or the Autodesk families (`codigo/familias_uniones/*.rfa`).

If a bug only shows up in a real drawing, reproduce it with a **synthetic drawing** using generic layers and names (see `codigo/ejemplos/` and the `*CaseTests` tests), or describe the geometry in words.

### Reporting a bug or suggesting an improvement

Open an [issue](https://github.com/VictorHipp/RevitAutomation/issues/new/choose) using the matching template. Give the Revit version, the button, what you expected and what happened, and copy only the useful lines of the report (`%LOCALAPPDATA%\CadMepRevit\ultimo_informe.txt`), without project names.

For security problems, follow [SECURITY.md](SECURITY.md).

### Changing the code

1. Set up the PC and build as described in [Development](docs/en/04-development.md). The coding rules are in [`codigo/CLAUDE.md`](codigo/CLAUDE.md).
2. Create a branch from `main` (`git switch -c mejora/short-description`).
3. Make the change:
   - Ribbon labels, dialogs, reports and source comments are in **Spanish**. Error messages say what failed and how to fix it.
   - Recognition rules must work for drawings from any office: never tailor them to a file name, a specific layer or a single drawing.
   - Everything one button does fits in one Ctrl+Z (`TransactionGroup`).
   - Assumed values are marked `SUPUESTO` in the report.
   - The code builds for all five Revit versions (2023–2027).
4. Check:
   - All five years build with no errors or warnings.
   - `tests/CadMepRevit.Tests`: all checks pass.
   - If CAD-REV changes, the plan comparison (`Compare-Plans.ps1`) across all drawings and all five buttons. See [Testing](docs/en/06-testing.md).
5. If behaviour changes, update the documentation **in both languages** (`docs/es/` and `docs/en/`) and, where needed, a `codigo/docs/ESPEC_*.md` specification.
6. Open a pull request against `main` and fill in the template.

### Commits

- One commit per change, with a Spanish message: `type(scope): what changes`. Types: `feat`, `fix`, `docs`, `test`, `refactor`. Examples: `fix(cad-rev): te de una bajante en mitad de un tubo`, `docs: guía de uso de luminarias`.
- The commit author is the person making the change, with their GitHub account email (or the `…@users.noreply.github.com` address GitHub provides). If you used an AI assistant, say so with a final line `Asistido-por: <tool>`.

### Credit

Contributors are listed, with their consent, under «Authors and contributors» in the [README](README.md). The project is released under the [PolyForm Noncommercial License 1.0.0](LICENSE) and its copyright holder may also license it commercially. Therefore, **before submitting a contribution** you must assign to the copyright holder, in writing, the exploitation rights to what you contribute: write to **victor.hipp@proton.me**.
