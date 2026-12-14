# Сборка версий DBDVibeHud для раздачи в папку ..\version (вне git).
# Собирает две версии с их архивами:
#   1) Full_library — framework-dependent: работает на машине с установленным
#      .NET Desktop Runtime (win-x64). Если runtime нет — Windows сама предложит
#      скачать его одним кликом.
#   2) Portative — self-contained: runtime уже внутри, работает на любой машине
#      без установки .NET.
# Итог в ..\version:
#   Full_library\          (собранные файлы)
#   Portative\             (собранные файлы)
#   DBDVibeHud-full-library.zip
#   DBDVibeHud-portative.zip
#
# Рабочую папку dist\ (для запуска с этого ПК) агент собирает отдельно
# через dotnet publish; этот скрипт её не трогает.
#
# Запуск: powershell -ExecutionPolicy Bypass -File src\build-release.ps1
# Требует: dotnet SDK (в этом проекте SDK лежит в Y:\Client\MultiTool_Project\DBD_OVERLAY\.dotnet)

$ErrorActionPreference = "Stop"

$src  = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent $src
$csproj = Join-Path $src "DBDVibeHud.App\DBDVibeHud.App.csproj"
$dotnet = Join-Path $root "..\DBD_OVERLAY\.dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) { $dotnet = "dotnet" }

$ver    = Join-Path $root "version"
$full   = Join-Path $ver "Full_library"
$port   = Join-Path $ver "Portative"
$zipF   = Join-Path $ver "DBDVibeHud-full-library.zip"
$zipP   = Join-Path $ver "DBDVibeHud-portative.zip"

# 1. Full_library (framework-dependent)
if (Test-Path $full) { Remove-Item -LiteralPath $full -Recurse -Force }
& $dotnet publish $csproj -c Release -o $full --nologo
if ($LASTEXITCODE -ne 0) { throw "publish (Full_library) failed" }
Get-ChildItem -LiteralPath $full -Filter "*.pdb" | Remove-Item -Force

# 2. Portative (self-contained)
if (Test-Path $port) { Remove-Item -LiteralPath $port -Recurse -Force }
& $dotnet publish $csproj -c Release -r win-x64 --self-contained true -o $port --nologo
if ($LASTEXITCODE -ne 0) { throw "publish (Portative) failed" }
Get-ChildItem -LiteralPath $port -Filter "*.pdb" | Remove-Item -Force

# 3. ZIP
if (Test-Path $zipF) { Remove-Item -LiteralPath $zipF -Force }
if (Test-Path $zipP) { Remove-Item -LiteralPath $zipP -Force }
Compress-Archive -Path (Join-Path $full "*") -DestinationPath $zipF -CompressionLevel Optimal
Compress-Archive -Path (Join-Path $port "*") -DestinationPath $zipP -CompressionLevel Optimal

"OK:"
"  Full_library {0:N1} МБ -> {1}" -f ((Get-Item $zipF).Length / 1MB), $zipF
"  Portative    {0:N1} МБ -> {1}" -f ((Get-Item $zipP).Length / 1MB), $zipP