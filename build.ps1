# Compila Nutz DSP usando solo herramientas incluidas en Windows (.NET Framework 4.x)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
if (-not (Test-Path "$fw\csc.exe")) { $fw = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319" }   # Windows de 32 bits
$csc = "$fw\csc.exe"; $ilasm = "$fw\ilasm.exe"
New-Item -ItemType Directory -Force plugin | Out-Null

# 1) Núcleo del plugin (DSP + interfaz VST). AnyCPU: el mismo núcleo sirve en Windows de 64 y de 32 bits.
& $csc /nologo /target:library /unsafe /optimize+ /platform:anycpu /out:plugin\NutzCore.dll `
    /r:System.Core.dll src\Common\*.cs src\Plugin\*.cs
if ($LASTEXITCODE) { throw "Error compilando NutzCore.dll" }

# 2) Shim nativo con la exportación VSTPluginMain, uno por arquitectura:
#    NutzVST.dll (x64, Windows de 64 bits) y NutzVST32.dll (x86, Windows de 32 bits)
$stamp = (Get-Date).ToString('yyyyMMddHHmmss')
$shim = Get-Content src\Plugin\VstShim.il -Raw
$archs = @(
    @{ Out = 'plugin\NutzVST.dll';   Flags = '0x00000000'; VT = 'int64'; Args = @('/x64', '/pe64') },
    @{ Out = 'plugin\NutzVST32.dll'; Flags = '0x00000002'; VT = 'int32'; Args = @() }
)
foreach ($arch in $archs) {
    $il = Join-Path $env:TEMP "NutzVST_$stamp.il"
    $shim.Replace('{STAMP}', $stamp).Replace('{CORFLAGS}', $arch.Flags).Replace('{VT}', $arch.VT) | Set-Content $il -Encoding ASCII
    $extra = $arch.Args
    & $ilasm /nologo /quiet /dll @extra "/output=$($arch.Out)" $il
    if ($LASTEXITCODE) { throw "Error compilando $($arch.Out)" }
    Remove-Item $il
}

# 3) Aplicación (interfaz), con el icono de la nuez si existe
$icon = @(); if (Test-Path 'assets\nutz.ico') { $icon += '/win32icon:assets\nutz.ico' }
& $csc /nologo /target:winexe /unsafe /optimize+ /platform:anycpu /out:NutzDSP.exe @icon `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll src\Common\*.cs src\App\*.cs
if ($LASTEXITCODE) { throw "Error compilando NutzDSP.exe" }
Write-Host "OK: NutzDSP.exe + plugin\NutzVST.dll (64 bits) + plugin\NutzVST32.dll (32 bits) + plugin\NutzCore.dll"
