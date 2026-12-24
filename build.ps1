param([switch]$SkipHelperGzip)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $root 'src'
$assets = Join-Path $root 'assets'
$vendor = Join-Path $root 'vendor'
$obj = Join-Path $root 'obj'
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $obj,$dist | Out-Null

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw 'The .NET Framework 4.x C# compiler was not found.' }
$helper = Join-Path $vendor 'PresentMon-2.6.1-x64.exe'
$gz = Join-Path $obj 'presentmon.exe.gz'
if (-not $SkipHelperGzip) {
    $in = [IO.File]::OpenRead($helper)
    $out = [IO.File]::Create($gz)
    $gzip = New-Object IO.Compression.GZipStream($out, [IO.Compression.CompressionLevel]::Optimal)
    try { $in.CopyTo($gzip) } finally { $gzip.Dispose(); $in.Dispose(); $out.Dispose() }
}
$sources = Get-ChildItem -LiteralPath $src -Filter '*.cs' | ForEach-Object { $_.FullName }
$outExe = Join-Path $dist 'FrameBar.exe'
$stageExe = Join-Path $obj 'FrameBar.exe'
$args2 = @(
    '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/debug-', '/warn:4',
    ('/win32icon:' + (Join-Path $assets 'FrameBar.ico')),
    ('/win32manifest:' + (Join-Path $src 'app.manifest')),
    ('/resource:' + $gz + ',FrameBar.Resources.presentmon.exe.gz'),
    ('/resource:' + (Join-Path $vendor 'PresentMon-LICENSE.txt') + ',FrameBar.Resources.PresentMon-LICENSE.txt'),
    ('/out:' + $stageExe),
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/r:System.Security.dll'
) + $sources
& $csc @args2
if ($LASTEXITCODE -ne 0) { throw "csc failed with exit code $LASTEXITCODE" }
Copy-Item -LiteralPath $stageExe -Destination $outExe -Force
$file = Get-Item $outExe
"Built $($file.FullName) ($($file.Length) bytes)"
Get-FileHash $outExe -Algorithm SHA256 | Select-Object Hash
