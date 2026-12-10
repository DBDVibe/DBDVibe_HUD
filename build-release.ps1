# Сборка релиза: две версии DBDVibeHud для передачи пользователю.
#   1) dist        — рабочая папка, из которой пользователь запускает DBDVibeHud.exe
#                    (framework-dependent): всегда пересобирается первой.
#   2) dist-fd     — маленькая (framework-dependent, ~1 МБ): работает на машине с установленным
#                    .NET Desktop Runtime (win-x64). Если runtime нет — Windows сама предложит
#                    скачать его одним кликом.
#   3) dist-publish — большая (self-contained, ~75 МБ): runtime уже внутри, работает на любой
#                    машине без установки .NET.
# Итог: DBDVibeHud-small-win-x64.zip и DBDVibeHud-portable-win-x64.zip
#
# Запуск: powershell -ExecutionPolicy Bypass -File build-release.ps1
# Требует: dotnet SDK (см. $DOTNET_ROOT ниже, в этом проекте SDK лежит в Y:\Client\MultiTool_Project\DBD_OVERLAY\.dotnet)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csproj = Join-Path $root "DBDPerkHud\src\DBDVibeHud.App\DBDVibeHud.App.csproj"
$dotnet = Join-Path $root "..\DBD_OVERLAY\.dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) { $dotnet = "dotnet" }

$work  = Join-Path $root "dist"
$small = Join-Path $root "dist-fd"
$big   = Join-Path $root "dist-publish"
$zipS  = Join-Path $root "DBDVibeHud-small-win-x64.zip"
$zipB  = Join-Path $root "DBDVibeHud-portable-win-x64.zip"

# 0. Рабочая папка (то, что пользователь запускает): framework-dependent, всегда свежая.
if (Test-Path $work) { Remove-Item -LiteralPath $work -Recurse -Force }
& $dotnet publish $csproj -c Release -o $work --nologo
if ($LASTEXITCODE -ne 0) { throw "publish (work) failed" }
Get-ChildItem -LiteralPath $work -Filter "*.pdb" | Remove-Item -Force

# 1. Маленькая (framework-dependent)
if (Test-Path $small) { Remove-Item -LiteralPath $small -Recurse -Force }
& $dotnet publish $csproj -c Release -o $small --nologo
if ($LASTEXITCODE -ne 0) { throw "publish (small) failed" }
# ВАЖНО: убираем отладочные .pdb (Path, а не LiteralPath — нужен wildcard)
Get-ChildItem -LiteralPath $small -Filter "*.pdb" | Remove-Item -Force

# 2. Большая (self-contained)
if (Test-Path $big) { Remove-Item -LiteralPath $big -Recurse -Force }
& $dotnet publish $csproj -c Release -r win-x64 --self-contained true -o $big --nologo
if ($LASTEXITCODE -ne 0) { throw "publish (big) failed" }
# Убираем .pdb и из большой
Get-ChildItem -LiteralPath $big -Filter "*.pdb" | Remove-Item -Force

# 3. ZIP
if (Test-Path $zipS) { Remove-Item -LiteralPath $zipS -Force }
if (Test-Path $zipB) { Remove-Item -LiteralPath $zipB -Force }
Compress-Archive -Path (Join-Path $small "*") -DestinationPath $zipS -CompressionLevel Optimal
Compress-Archive -Path (Join-Path $big "*")   -DestinationPath $zipB -CompressionLevel Optimal

"OK:"
"  work  {0:N1} МБ -> {1}" -f ((Get-Item (Join-Path $work 'DBDVibeHud.exe')).Length / 1MB), $work
"  small  {0:N1} МБ -> {1}" -f ((Get-Item $zipS).Length / 1MB), $zipS
"  big    {0:N1} МБ -> {1}" -f ((Get-Item $zipB).Length / 1MB), $zipB