# Compila o app com o compilador C# que ja vem no Windows (.NET Framework 4.x). Nada para instalar.
param([switch]$Teste)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$wm = 'C:\Windows\System32\WinMetadata'
$out = Join-Path $root 'bin'
New-Item -ItemType Directory -Force $out | Out-Null

$refs = @(
    "$fw\System.Runtime.dll", "$fw\System.Runtime.InteropServices.WindowsRuntime.dll",
    "$fw\System.Threading.Tasks.dll", "$fw\System.Management.dll", "$fw\System.Windows.Forms.dll", "$fw\System.Drawing.dll",
    "$wm\Windows.Foundation.winmd", "$wm\Windows.Devices.winmd", "$wm\Windows.Storage.winmd", "$wm\Windows.Gaming.winmd", "$wm\Windows.System.winmd", "$wm\Windows.ApplicationModel.winmd", "$fw\System.Core.dll"
) | ForEach-Object { "/r:$_" }

$common = @('Native.cs', 'Logitech.cs', 'Bluetooth.cs', 'Apple.cs', 'WinRt.cs', 'Dispositivos.cs', 'AssemblyInfo.cs') | ForEach-Object { Join-Path $root "src\$_" }

if ($Teste) {
    & "$fw\csc.exe" /nologo /target:exe /platform:x64 /optimize "/out:$out\WattcherTeste.exe" @refs @common (Join-Path $root 'src\Teste.cs')
} else {
    $ui = @('Icons.cs', 'Painel.cs', 'Config.cs', 'Menu.cs', 'Widget.cs', 'App.cs') | ForEach-Object { Join-Path $root "src\$_" }
    & "$fw\csc.exe" /nologo /target:winexe /platform:x64 /optimize "/win32manifest:$root\src\app.manifest" "/win32icon:$root\assets\brand\wattcher.ico" "/out:$out\Wattcher.exe" @refs @common @ui
}
if ($LASTEXITCODE -ne 0) { throw "falhou a compilacao" }



