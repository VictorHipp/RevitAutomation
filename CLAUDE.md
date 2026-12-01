# CLAUDE.md (repository root)

The project lives in `codigo/`. Its rules, build commands, tests and architecture are in `codigo/CLAUDE.md`:

@codigo/CLAUDE.md

## Repository notes

- This is a **public** GitHub repository under the PolyForm Noncommercial License 1.0.0 since 2026-12-01 (MIT before; © 2026 Víctor Hipp Murcia, Santiago Pablo Fragio Moreno and Andrés Calero Panadero, co-owners — Víctor lead author, the other two co-authors; Required Notice in `LICENSE` names all three; commercial licences and contribution assignments: victor.hipp@proton.me). Never commit client drawings, reports, project or client names, names of people from client projects, `Pruebas/` or `FIRMAS_*.json`. The only people named are the authors and contributors in the README section «Autores y colaboradores» / «Authors and contributors», each with their consent; commits that credit them use the email of their GitHub account.
- `codigo/familias_uniones/*.rfa` are Autodesk library families and are ignored by Git. On a fresh clone, `codigo/preparar_pc.ps1` and `codigo/crear_instalador.ps1` (shared `codigo/buscar_familias.ps1`) look for the missing ones (`-Familias <folder>`, `REVITAUTOMATION_FAMILIAS`, then `C:\ProgramData\Autodesk\RVT <year>\Libraries`), copy what they find into `familias_uniones`, and if any are still missing warn; the installer is built without them (see `codigo/familias_uniones/README.md`). `crear_instalador.ps1`'s check for this PC's data in the package skips generic account names such as «Administrador», which appear in the installer's own texts.
- `Instalar_RevitAutomation.exe` is generated at the repository root and ignored by Git. Do not publish it while it embeds Autodesk families.
- User documentation lives in `docs/en/` and `docs/es/`. When behaviour changes, update both languages together; specifications stay in `codigo/docs/ESPEC_*.md` (Spanish).
- Committing a clean state before editing code gives a restorable point in Git history, in addition to the backup step described in `codigo/CLAUDE.md`.
