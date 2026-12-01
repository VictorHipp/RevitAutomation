# 8. Propiedad intelectual

[← Índice](../../README.es.md) · [English](../en/08-intellectual-property.md)

## 8.1 Derechos de autor y licencia

**Copyright © 2026 Víctor Hipp Murcia, Santiago Pablo Fragio Moreno y Andrés Calero Panadero, cotitulares.** Todo el código fuente, los scripts y la documentación de este repositorio, salvo los elementos de terceros indicados más abajo, son obra del autor principal, Víctor Hipp Murcia, y de los coautores Santiago Pablo Fragio Moreno y Andrés Calero Panadero, que son cotitulares de los derechos, y se publican con la **licencia PolyForm Noncommercial 1.0.0** ([`LICENSE`](../../LICENSE)).

En resumen:

- **Uso no comercial permitido:** cualquiera puede usar, copiar y modificar el software para fines no comerciales: uso personal, estudio, investigación, aficiones y organizaciones sin ánimo de lucro (centros educativos, entidades benéficas, administraciones públicas…), conservando el aviso de copyright («Required Notice») y el texto de la licencia.
- **Uso comercial no permitido sin licencia:** usarlo en el trabajo de una empresa u oficina técnica (proyectos, servicios o productos con ánimo de lucro), venderlo o integrarlo en un producto comercial requiere una **licencia comercial** de los cotitulares. Contacto: **victor.hipp@proton.me**.
- El software se ofrece «tal cual», sin garantía de ningún tipo; los autores no responden de los daños derivados de su uso.

Hasta el 01-12-2026 el repositorio se publicaba con la licencia MIT. Las versiones descargadas antes de ese cambio conservan la licencia MIT con la que se obtuvieron; todas las posteriores se rigen por PolyForm Noncommercial 1.0.0.

> Este resumen es informativo y no es asesoramiento legal. El texto con validez legal es el original en inglés del archivo `LICENSE`.

Los cotitulares de los derechos y la licencia figuran también en los metadatos de las DLL compiladas y del instalador (`Directory.Build.props`).

## 8.2 Componentes de terceros

Estos componentes **no** están cubiertos por la licencia de este proyecto; cada uno conserva la suya.

| Componente | Uso | Licencia | ¿Se distribuye? |
|---|---|---|---|
| [ACadSharp](https://github.com/DomCR/ACadSharp) 3.8.35 | Lectura de DWG/DXF | MIT | Sí, dentro del instalador |
| [PolySharp](https://github.com/Sergio0694/PolySharp) 1.15.0 | Atributos del lenguaje C# para .NET Framework 4.8 | MIT | No (generador de código en compilación) |
| [System.Text.Json](https://github.com/dotnet/runtime) 8.0.5 | JSON en .NET Framework 4.8 | MIT | Sí, en las versiones 2023/2024 |
| API de Revit (`RevitAPI.dll`, `RevitAPIUI.dll`), del Revit instalado o de los paquetes NuGet `Nice3point.Revit.Api.*` | Referencia para compilar | © Autodesk, Inc. (vea la licencia de cada paquete) | **No**: `crear_instalador.ps1` las quita del paquete |
| Familias de la biblioteca de Revit en `codigo/familias_uniones/*.rfa` | Uniones de reserva | © Autodesk, Inc. | **No están en el repositorio.** Van dentro del instalador que usted genera en su equipo |

## 8.3 Familias de Autodesk y el instalador

Las 12 familias de uniones de reserva proceden de la biblioteca de contenido de Autodesk Revit. Están excluidas de este repositorio público (`.gitignore`) y, para que vayan dentro del instalador, hay que ponerlas en su equipo o dejar que `CREAR_INSTALADOR.cmd` las encuentre en las bibliotecas de Revit instaladas (vea [`codigo/familias_uniones/LEEME.md`](../../codigo/familias_uniones/LEEME.md)).

Como el `Instalar_RevitAutomation.exe` generado en su equipo lleva esas familias dentro, no lo publique (por ejemplo, como «Release» de GitHub) salvo que tenga derecho a redistribuirlas, o sustitúyalas antes por familias propias.

## 8.4 Marcas

Autodesk, Revit, AutoCAD, DWG y DWF son marcas registradas o marcas comerciales de Autodesk, Inc. o de sus filiales en EE. UU. y otros países. Aquí se citan solo para indicar compatibilidad. **Este proyecto no está afiliado, respaldado ni patrocinado por Autodesk, Inc.** Otros nombres pueden ser marcas de sus respectivos titulares.

## 8.5 Datos confidenciales de proyectos

El repositorio no contiene planos, informes ni nombres de proyectos de clientes. Los planos de ejemplo de `codigo/ejemplos` y `codigo/samples` son sintéticos. Quien contribuya debe mantenerlo así (vea [Pruebas § 6.5](06-pruebas.md#65-planos-reales-confidenciales)).

## 8.6 Contribuciones

Solo se aceptan contribuciones de personas que hayan cedido por escrito a los cotitulares los derechos de explotación sobre lo que aportan, para que el proyecto pueda licenciarse también comercialmente. Antes de enviar un cambio, escriba a **victor.hipp@proton.me**.

Los autores y colaboradores, con lo que aportó cada uno, están en la portada del repositorio ([README](../../README.es.md#autores-y-colaboradores)). Solo aparecen quienes han dado su permiso. Para que una persona salga en la lista «Contributors» de GitHub, el commit debe llevar el correo de su cuenta de GitHub; lo más sencillo es que proponga su cambio con un *pull request* (no necesita permiso de escritura).
