param(
    # Plano DWG o DXF que se quiere analizar (o una carpeta: se analizan todos los DWG/DXF que contenga).
    [Parameter(Mandatory)][string]$Plano,
    # Cuántos codos con riesgo se listan con su posición (los recuentos son siempre de todos).
    [int]$Mostrar = 40
)

# Analiza FUERA DE REVIT los codos que el botón «Tuberías» intentará crear en un plano: su giro, la longitud de sus dos
# tramos y su diámetro, y marca los que tienen riesgo de fallar en Revit (casi rectos, de más de 90°, tramos cortos para
# la pieza). También lista las esquinas sin cerrar (codos perdidos) y los encuentros que no se pueden unir.
# Usa el planificador real (AutoPlanner) con el catálogo simulado de la comparación de planes: no necesita Revit.
# No guarda nada del plano: solo escribe en la consola.

$ErrorActionPreference = 'Stop'
$codigo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$plano = (Resolve-Path $Plano).Path
$obj = Join-Path $PSScriptRoot 'obj'
$proyecto = Join-Path $PSScriptRoot 'CadMepRevit.PlanComparison.csproj'
New-Item -ItemType Directory -Force -Path $obj | Out-Null

$cmd = Get-Command dotnet -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
$dotnet = if ($env:DOTNET_ROOT -and (Test-Path (Join-Path $env:DOTNET_ROOT 'dotnet.exe'))) { Join-Path $env:DOTNET_ROOT 'dotnet.exe' }
          elseif ($cmd) { $cmd.Source }
          elseif (Test-Path (Join-Path $env:USERPROFILE '.dotnet\dotnet.exe')) { Join-Path $env:USERPROFILE '.dotnet\dotnet.exe' }
          else { throw 'No se encuentra dotnet. Instale el SDK de .NET 10 (PREPARAR_PC.cmd) y repita.' }
$env:NuGetAudit = 'false'

function Extract-Text([string]$text, [string]$begin, [string]$end) {
    $start = $text.IndexOf($begin, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "No se encuentra $begin" }
    $stop = $text.IndexOf($end, $start, [StringComparison]::Ordinal)
    if ($stop -lt 0) { throw "No se encuentra $end" }
    $text.Substring($start, $stop - $start)
}

# Igual que Compare-Plans.ps1: el plan se compila con AutoPlanner y las clases de datos de MepBuilder e ImportForm.
$builder = Get-Content -Raw -Encoding UTF8 (Join-Path $codigo 'src\CadMepRevit\Revit\MepBuilder.cs')
$plan = Extract-Text $builder 'public sealed class LayerPlan' 'public sealed class BuildReport'
"using Autodesk.Revit.DB; using CadMepRevit.Core; namespace CadMepRevit.Revit;`n$plan" |
    Set-Content -Encoding UTF8 (Join-Path $obj 'ComparisonPlan.cs')
$form = Get-Content -Raw -Encoding UTF8 (Join-Path $codigo 'src\CadMepRevit\Ui\ImportForm.cs')
$systems = Extract-Text $form 'internal static string? SuggestSystem' 'private void ApplyDefaultDiameter'
$blocks = Extract-Text $form 'internal static readonly (string Label, BuiltInCategory Cat)[] MarkerCategories' 'private void FillBlockGrid'
"using Autodesk.Revit.DB; using CadMepRevit.Core; namespace CadMepRevit.Ui; internal static class ImportForm {`n$systems`n$blocks`n}" |
    Set-Content -Encoding UTF8 (Join-Path $obj 'ComparisonImportForm.cs')

& $dotnet build $proyecto -c Release "-p:ComparisonSource=$codigo" '-p:CurrentFittings=true' '-p:ElbowAnalysis=true' -v quiet -nologo | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'No se pudo compilar el analizador de codos.' }
$exe = Join-Path $PSScriptRoot 'bin\Release\net10.0\CadMepRevit.PlanComparison.dll'

$planos = if (Test-Path $plano -PathType Container) {
    Get-ChildItem $plano -Recurse -File | Where-Object { $_.Extension -match '^\.(dwg|dxf)$' } | ForEach-Object FullName
} else { @($plano) }
foreach ($p in $planos) {
    & $dotnet $exe codos $p $Mostrar
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
