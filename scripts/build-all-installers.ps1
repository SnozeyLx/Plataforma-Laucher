param(
    # Versionamento Semântico (MAJOR.MINOR.PATCH):
    # - 1º número (MAJOR): atualizações pesadas / grandes mudanças estruturais
    # - 2º número (MINOR): atualizações importantes / novas funcionalidades
    # - 3º número (PATCH): ajustes leves / correções pontuais
    [string]$Version = "",
    [string]$OutputRoot = "C:\Users\Richard\OnFire-Installers"
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$projectPath = Join-Path $repoRoot "src\Plataforma.Launcher\Plataforma.Launcher.csproj"
if ([string]::IsNullOrWhiteSpace($Version)) {
    [xml]$csprojXml = Get-Content $projectPath
    $Version = ($csprojXml.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1)
    if ([string]::IsNullOrWhiteSpace($Version)) {
        throw "A versão não foi encontrada em '$projectPath'."
    }
}
if ($Version -notmatch '^\d+\.\d+\.\d+$') {
    throw "A versão deve estar no formato estável MAJOR.MINOR.PATCH; valor recebido: '$Version'."
}
$assetDir = Join-Path $repoRoot "src\Plataforma.Launcher\Assets"
$icoPath = Join-Path $assetDir "on-fire-logo.ico"
$pngPath = Join-Path $assetDir "on-fire-logo.png"
$icnsPath = Join-Path $assetDir "on-fire-logo.icns"

$vpkCmd = Get-Command vpk -ErrorAction SilentlyContinue
$vpk = $null
if ($vpkCmd) {
    $vpk = $vpkCmd.Source
}
if (-not $vpk) {
    $fallbackVpk = Join-Path $env:USERPROFILE ".dotnet\tools\vpk.exe"
    if (Test-Path $fallbackVpk) {
        $vpk = $fallbackVpk
    }
    else {
        throw "Velopack CLI (vpk) não encontrado. Instale com: dotnet tool install --global vpk --version 1.2.161"
    }
}

$publishRoot = Join-Path $OutputRoot "_publish"
$velopackRoot = Join-Path $OutputRoot "velopack"
$s3Root = Join-Path $OutputRoot "s3-upload"

New-Item -ItemType Directory -Force -Path $publishRoot, $velopackRoot, $s3Root | Out-Null

function Reset-OutputDir([string]$Dir) {
    if (Test-Path $Dir) {
        Remove-Item -Recurse -Force $Dir
    }
    New-Item -ItemType Directory -Force -Path $Dir | Out-Null
}

function Publish-Launcher([string]$Runtime) {
    $dir = Join-Path $publishRoot $Runtime
    if (Test-Path $dir) {
        Remove-Item -Recurse -Force $dir
    }

    dotnet publish $projectPath `
        --configuration Release `
        --runtime $Runtime `
        --self-contained true `
        "-p:Version=$Version" `
        --output $dir | Out-Host

    if ($LASTEXITCODE -ne 0) {
        throw "Falha no dotnet publish para $Runtime."
    }

    return $dir
}

# 1. Windows x64 Setup (.exe)
Write-Host "==> [1/4] Publicando e empacotando Windows x64..."
$winPub = Publish-Launcher "win-x64"
$winOut = Join-Path $velopackRoot "win-x64"
Reset-OutputDir $winOut
& $vpk pack `
    --packId Playlab.Launcher `
    --packTitle "ON FIRE Launcher" `
    --packVersion $Version `
    --packDir $winPub `
    --mainExe "Plataforma.Launcher.exe" `
    --icon $icoPath `
    --splashImage $pngPath `
    --splashProgressColor "#F97316" `
    --runtime win-x64 `
    --channel win-x64 `
    --outputDir $winOut
if ($LASTEXITCODE -ne 0) { throw "Falha ao empacotar win-x64 com Velopack." }
Copy-Item (Join-Path $winOut "Playlab.Launcher-win-x64-Setup.exe") (Join-Path $s3Root "Plataforma_laucher.exe") -Force

# 2. Linux x64 (.AppImage)
Write-Host "==> [2/4] Publicando e empacotando Linux x64 (.AppImage)..."
$linPub = Publish-Launcher "linux-x64"
$linOut = Join-Path $velopackRoot "linux-x64"
Reset-OutputDir $linOut
& $vpk "[linux]" pack `
    --packId Playlab.Launcher `
    --packTitle "ON FIRE Launcher" `
    --packVersion $Version `
    --packDir $linPub `
    --mainExe "Plataforma.Launcher" `
    --icon $pngPath `
    --runtime linux-x64 `
    --channel linux-x64 `
    --categories "Game" `
    --outputDir $linOut
if ($LASTEXITCODE -ne 0) { throw "Falha ao empacotar linux-x64 (.AppImage) com Velopack." }
$appImage = Get-ChildItem $linOut -Filter "*.AppImage" | Select-Object -First 1
if (-not $appImage) { throw "Arquivo .AppImage não foi gerado em $linOut." }
Copy-Item $appImage.FullName (Join-Path $s3Root "Plataforma_laucher_linux_x64.AppImage") -Force

# 3. macOS x64 (.app bundle -> zip)
Write-Host "==> [3/4] Publicando e empacotando macOS x64 (.app.zip)..."
$osx64Pub = Publish-Launcher "osx-x64"
$osx64Out = Join-Path $velopackRoot "osx-x64"
Reset-OutputDir $osx64Out
& $vpk "[osx]" bundle `
    --packId Playlab.Launcher `
    --packTitle "ON FIRE Launcher" `
    --packVersion $Version `
    --packDir $osx64Pub `
    --mainExe "Plataforma.Launcher" `
    --icon $icnsPath `
    --runtime osx-x64 `
    --channel osx-x64 `
    --bundleId "br.com.crefeed.onfire.launcher" `
    --outputDir $osx64Out
if ($LASTEXITCODE -ne 0) { throw "Falha ao empacotar osx-x64 (.app)." }
$app64 = Get-ChildItem $osx64Out -Directory -Filter "*.app" | Select-Object -First 1
if (-not $app64) { throw "Bundle .app osx-x64 não foi gerado em $osx64Out." }
$zip64 = Join-Path $s3Root "Plataforma_laucher_macos_x64.app.zip"
if (Test-Path $zip64) { Remove-Item $zip64 -Force }
Compress-Archive -Path $app64.FullName -DestinationPath $zip64

# 4. macOS Apple Silicon arm64 (.app bundle -> zip)
Write-Host "==> [4/4] Publicando e empacotando macOS ARM64 (.app.zip)..."
$osxArmPub = Publish-Launcher "osx-arm64"
$osxArmOut = Join-Path $velopackRoot "osx-arm64"
Reset-OutputDir $osxArmOut
& $vpk "[osx]" bundle `
    --packId Playlab.Launcher `
    --packTitle "ON FIRE Launcher" `
    --packVersion $Version `
    --packDir $osxArmPub `
    --mainExe "Plataforma.Launcher" `
    --icon $icnsPath `
    --runtime osx-arm64 `
    --channel osx-arm64 `
    --bundleId "br.com.crefeed.onfire.launcher" `
    --outputDir $osxArmOut
if ($LASTEXITCODE -ne 0) { throw "Falha ao empacotar osx-arm64 (.app)." }
$appArm = Get-ChildItem $osxArmOut -Directory -Filter "*.app" | Select-Object -First 1
if (-not $appArm) { throw "Bundle .app osx-arm64 não foi gerado em $osxArmOut." }
$zipArm = Join-Path $s3Root "Plataforma_laucher_macos_arm64.app.zip"
if (Test-Path $zipArm) { Remove-Item $zipArm -Force }
Compress-Archive -Path $appArm.FullName -DestinationPath $zipArm

Write-Host "`nArquivos prontos para upload S3 em: $s3Root"
Get-ChildItem $s3Root | Select-Object Name, Length, LastWriteTime
