param([switch]$Test)
$ErrorActionPreference='Stop'
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) {throw 'Requires the Windows .NET Framework 4.x compiler.'}
Push-Location $PSScriptRoot
try {
    New-Item -ItemType Directory -Force -Path build | Out-Null
    $opts=@('/nologo','/optimize+','/platform:x64','/codepage:65001','/r:System.Web.Extensions.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll')
    $opts+='/win32manifest:KalaVRAM.manifest'
    $opts+='/r:Microsoft.CSharp.dll'
    $src=@('Engine.cs','DpiForm.cs','AppPicker.cs','Dashboard.cs')
    & $compiler @opts /target:winexe /out:build\KalaVRAM-0.2.exe @src
    if ($LASTEXITCODE -ne 0) {throw 'Build failed'}
    Write-Output 'Built build\KalaVRAM-0.2.exe'
    if ($Test) {
        & $compiler @opts /main:Checks /out:build\Checks.exe @src Checks.cs
        if($LASTEXITCODE -ne 0){throw 'Test build failed'}
        & .\build\Checks.exe
        if($LASTEXITCODE -ne 0){throw 'Checks failed'}
    }
} finally {Pop-Location}
