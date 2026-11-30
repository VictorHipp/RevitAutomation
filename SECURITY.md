# Política de seguridad · Security policy

**Español** · [English](#english)

## Español

### Versiones con soporte

Solo se corrige la última versión de la rama `main`. El complemento se usa en Revit 2023, 2024, 2025, 2026 y 2027.

### Cómo avisar de una vulnerabilidad

**No abras una issue pública.** Usa el aviso privado de GitHub:

1. Ve a la pestaña **Security** del repositorio.
2. Pulsa **Report a vulnerability**.
3. Describe el problema, cómo reproducirlo y qué versión de Revit y del complemento usas.

Si esa opción no aparece, escribe en privado al responsable a través de su [perfil de GitHub](https://github.com/VictorHipp).

**No adjuntes planos, informes ni datos de clientes.** Si hace falta un plano para reproducirlo, prepara uno sintético con nombres genéricos.

### Qué cuenta como problema de seguridad

- Ejecución de código o de comandos al abrir un DWG, DXF o DWF preparado a propósito.
- Lectura o escritura de archivos fuera de las carpetas previstas (`Documents\RevitAutomation`, `%APPDATA%\CadMepRevit`, `%LOCALAPPDATA%\CadMepRevit`).
- El instalador o los scripts (`crear_instalador.ps1`, `preparar_pc.ps1`) descargan o ejecutan algo sin comprobar su firma.
- Datos de un proyecto que acaban en informes, registros o archivos compartidos sin que el usuario lo sepa.

Un fallo de modelado (un codo mal puesto, una medida equivocada) no es de seguridad: abre una issue normal.

### Qué puedes esperar

- Acuse de recibo en un plazo de 7 días.
- Una valoración y, si procede, un plan de corrección en un plazo de 30 días.
- Mención en el aviso de la corrección, si quieres.

---

## English

### Supported versions

Only the latest version of the `main` branch receives fixes. The add-in runs on Revit 2023, 2024, 2025, 2026 and 2027.

### Reporting a vulnerability

**Do not open a public issue.** Use GitHub's private reporting:

1. Open the repository's **Security** tab.
2. Click **Report a vulnerability**.
3. Describe the problem, how to reproduce it, and your Revit and add-in versions.

If that option is not available, contact the maintainer privately through their [GitHub profile](https://github.com/VictorHipp).

**Do not attach drawings, reports or client data.** If a drawing is needed to reproduce the problem, prepare a synthetic one with generic names.

### What counts as a security problem

- Code or command execution when opening a crafted DWG, DXF or DWF.
- Reading or writing files outside the expected folders (`Documents\RevitAutomation`, `%APPDATA%\CadMepRevit`, `%LOCALAPPDATA%\CadMepRevit`).
- The installer or the scripts (`crear_instalador.ps1`, `preparar_pc.ps1`) downloading or running something without checking its signature.
- Project data ending up in reports, logs or shared files without the user knowing.

A modelling bug (a misplaced elbow, a wrong size) is not a security problem: open a normal issue.

### What to expect

- Acknowledgement within 7 days.
- An assessment and, where needed, a fix plan within 30 days.
- Credit in the fix announcement, if you wish.
