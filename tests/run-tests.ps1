param([string]$Filter = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$obj = Join-Path $root 'obj'
New-Item -ItemType Directory -Force -Path $obj | Out-Null
$env:FRAMEBAR_LOG = Join-Path $obj 'test-diagnostics.log'
$gz = Join-Path $obj 'presentmon.exe.gz'
$exe = Join-Path $root 'dist\FrameBar.exe'

if (-not (Test-Path $gz) -or -not (Test-Path $exe)) {
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'build.ps1')
    if ($LASTEXITCODE -ne 0) { throw 'build failed' }
}

$parserOut = Join-Path $obj 'ParserTests.exe'
& $csc /nologo "/out:$parserOut" /r:System.dll /r:System.Core.dll `
    (Join-Path $root 'tests\ParserTests.cs') `
    (Join-Path $root 'src\FrameStore.cs') `
    (Join-Path $root 'src\PresentMonCapture.cs') `
    (Join-Path $root 'src\DiagnosticLog.cs')
if ($LASTEXITCODE -ne 0) { throw 'parser test build failed' }
& $parserOut
if ($LASTEXITCODE -ne 0) { throw 'parser tests failed' }

$sources = Get-ChildItem (Join-Path $root 'src') -Filter '*.cs' | ForEach-Object FullName
$resources = @(
    "/resource:$gz,FrameBar.Resources.presentmon.exe.gz",
    "/resource:$(Join-Path $root 'vendor\PresentMon-LICENSE.txt'),FrameBar.Resources.PresentMon-LICENSE.txt"
)
$miniOut = Join-Path $obj 'MiniStateTests.exe'
& $csc /nologo /target:exe /platform:x64 /main:MiniStateTests "/out:$miniOut" `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Security.dll `
    @resources (Join-Path $root 'tests\MiniStateTests.cs') @sources
if ($LASTEXITCODE -ne 0) { throw 'mini state test build failed' }
if ($Filter.Length -gt 0) { & $miniOut $Filter } else { & $miniOut }
if ($LASTEXITCODE -ne 0) { throw 'mini state tests failed' }

'All FrameBar regression tests passed.'
