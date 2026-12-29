param([switch]$Check)
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$out = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Path $out -Force | Out-Null
Push-Location $PSScriptRoot
try {
    $sources = 'Desk.cs','Updates.cs','Simulation.cs','Scheduler.cs','Physics.cs','Lab.cs','Connections.cs','Instant.cs','Rods.cs','Intro.cs','Energy.cs'
    & $compiler /nologo /codepage:65001 /optimize+ /target:winexe /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /main:Desk "/out:$out\力学实验室.exe" @sources
    if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
    Copy-Item '使用说明.md' -Destination $out
    if ($Check) {
        & $compiler /nologo /codepage:65001 /optimize+ /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /main:Desk "/out:$out\verify.exe" @sources
        if ($LASTEXITCODE -ne 0) { throw 'Check build failed' }
        & $compiler /nologo /codepage:65001 /optimize+ /main:Check "/out:$out\track-check.exe" Check.cs Physics.cs Lab.cs
        if ($LASTEXITCODE -ne 0) { throw 'Track check build failed' }
        Set-Location $out
        & .\track-check.exe
        if ($LASTEXITCODE -ne 0) { throw 'Track checks failed' }
        & .\verify.exe --check
        if ($LASTEXITCODE -ne 0) { throw 'Sandbox checks failed' }
    }
    $launcher = Join-Path $PSScriptRoot '力学实验室-自由搭建版.exe'
    if (Test-Path -LiteralPath $launcher -PathType Leaf) {
        $program = Join-Path $out '力学实验室.exe'
        try {
            Copy-Item -LiteralPath $program -Destination $launcher -Force
        } catch [System.IO.IOException] {
            if (($_.Exception.HResult -band 0xffff) -ne 32) { throw }
            $backup = Join-Path $out ("previous-" + [Guid]::NewGuid() + ".exe")
            Move-Item -LiteralPath $launcher -Destination $backup
            try {
                Copy-Item -LiteralPath $program -Destination $launcher
            } catch {
                Move-Item -LiteralPath $backup -Destination $launcher
                throw
            }
        }
    }
} finally {
    Pop-Location
}
