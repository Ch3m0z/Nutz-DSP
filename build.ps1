# Compila Nutz DSP usando solo herramientas incluidas en Windows (.NET Framework 4.x)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$csc = "$fw\csc.exe"; $ilasm = "$fw\ilasm.exe"
New-Item -ItemType Directory -Force plugin | Out-Null

# 1) Núcleo del plugin (DSP + interfaz VST) — 64 bits, igual que el motor de audio de Windows
& $csc /nologo /target:library /unsafe /optimize+ /platform:x64 /out:plugin\NutzCore.dll `
    /r:System.Core.dll src\Common\*.cs src\Plugin\*.cs
if ($LASTEXITCODE) { throw "Error compilando NutzCore.dll" }

# 2) Shim nativo con la exportación VSTPluginMain
$stamp = (Get-Date).ToString('yyyyMMddHHmmss')
$il = Join-Path $env:TEMP "NutzVST_$stamp.il"
(Get-Content src\Plugin\VstShim.il -Raw).Replace('{STAMP}', $stamp) | Set-Content $il -Encoding ASCII
& $ilasm /nologo /quiet /dll /x64 /pe64 /output=plugin\NutzVST.dll $il
if ($LASTEXITCODE) { throw "Error compilando NutzVST.dll" }
Remove-Item $il

# 3) Aplicación (interfaz), con el icono de la nuez si existe
$icon = @(); if (Test-Path 'assets\nutz.ico') { $icon += '/win32icon:assets\nutz.ico' }
& $csc /nologo /target:winexe /unsafe /optimize+ /platform:anycpu /out:NutzDSP.exe @icon `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll src\Common\*.cs src\App\*.cs
if ($LASTEXITCODE) { throw "Error compilando NutzDSP.exe" }
Write-Host "OK: NutzDSP.exe + plugin\NutzVST.dll + plugin\NutzCore.dll"
