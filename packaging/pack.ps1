# Monta o pacote MSIX do Wattcher para a Microsoft Store.
#   .\packaging\pack.ps1            -> compila, monta packaging\out\Wattcher-<versao>.msix
#   .\packaging\pack.ps1 -Instalar  -> idem e registra o pacote neste PC para teste (precisa do Modo de Desenvolvedor)
# As ferramentas makeappx/makepri vem do pacote Microsoft.Windows.SDK.BuildTools em tools\sdk (fora do Git).
param([switch]$Instalar)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$sdk = Get-ChildItem (Join-Path $root 'tools\sdk') -Recurse -Filter makeappx.exe | Where-Object FullName -match '\\x64\\' | Select-Object -First 1
if (-not $sdk) { throw 'makeappx nao encontrado em tools\sdk (baixe Microsoft.Windows.SDK.BuildTools)' }
$bin = $sdk.DirectoryName
$makeappx = Join-Path $bin 'makeappx.exe'
$makepri = Join-Path $bin 'makepri.exe'

# versao do AssemblyInfo
$info = Get-Content (Join-Path $root 'src\AssemblyInfo.cs') -Raw
$version = [regex]::Match($info, 'AssemblyVersion\("([0-9.]+)"\)').Groups[1].Value
if (-not $version) { throw 'versao nao encontrada no AssemblyInfo.cs' }

# 1. compila
& (Join-Path $root 'build.ps1')

# 2. monta a pasta do pacote
$layout = Join-Path $PSScriptRoot 'layout'
# um pacote de teste registrado a partir desta pasta trava os arquivos: fecha e remove antes
Get-Process Wattcher -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$layout*" } | Stop-Process -Force
Get-AppxPackage RedHornStudio.Wattcher | Where-Object { $_.InstallLocation -eq $layout } | Remove-AppxPackage
Start-Sleep -Milliseconds 500
if (Test-Path $layout) { Remove-Item $layout -Recurse -Force }
New-Item -ItemType Directory -Force (Join-Path $layout 'Assets') | Out-Null
Copy-Item (Join-Path $root 'bin\Wattcher.exe') $layout
Get-ChildItem (Join-Path $root 'assets\brand\store') -Filter *.png |
    Where-Object { $_.Name -notlike 'StoreListing*' } |
    Copy-Item -Destination (Join-Path $layout 'Assets')
(Get-Content (Join-Path $PSScriptRoot 'AppxManifest.xml') -Raw -Encoding UTF8).Replace('$VERSION$', $version) |
    Set-Content (Join-Path $layout 'AppxManifest.xml') -Encoding UTF8

# 3. índice de recursos (escolhe o tamanho certo de cada ícone)
$priconfig = Join-Path $PSScriptRoot 'priconfig.xml'
& $makepri createconfig /cf $priconfig /dq pt-BR /pv 10.0.0 /o | Out-Null
& $makepri new /pr $layout /cf $priconfig /mn (Join-Path $layout 'AppxManifest.xml') /of (Join-Path $layout 'resources.pri') /o | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'makepri falhou' }
Remove-Item $priconfig

# 4. empacota
$outDir = Join-Path $PSScriptRoot 'out'
New-Item -ItemType Directory -Force $outDir | Out-Null
$msix = Join-Path $outDir "Wattcher-$version.msix"
& $makeappx pack /d $layout /p $msix /o | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'makeappx falhou' }
Write-Host "pacote: $msix"

# 5. teste local: registra a pasta do pacote (sem assinatura, so com o Modo de Desenvolvedor)
if ($Instalar) {
    Get-Process Wattcher -ErrorAction SilentlyContinue | Stop-Process -Force
    Get-AppxPackage RedHornStudio.Wattcher | Remove-AppxPackage
    Add-AppxPackage -Register (Join-Path $layout 'AppxManifest.xml')
    Write-Host 'instalado para teste: abra "Wattcher" pelo menu Iniciar'
}
