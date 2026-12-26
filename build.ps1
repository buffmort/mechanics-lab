param([switch]$Check)
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$out = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Path $out -Force | Out-Null
Push-Location $PSScriptRoot
try {
    $sources = 'Desk.cs','Physics.cs','Lab.cs','Connections.cs'
    & $compiler /nologo /codepage:65001 /optimize+ /target:winexe /main:Desk "/out:$out\力学实验室.exe" @sources
    if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
    Copy-Item '使用说明.md' -Destination $out
    if ($Check) {
        & $compiler /nologo /codepage:65001 /main:Desk "/out:$out\verify.exe" @sources
        if ($LASTEXITCODE -ne 0) { throw 'Check build failed' }
        Set-Location $out
        & .\verify.exe --check
        if ($LASTEXITCODE -ne 0) { throw 'Sandbox checks failed' }
    }
} finally {
    Pop-Location
}
