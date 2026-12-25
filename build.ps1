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

$assemblyInfo = Get-Content -LiteralPath (Join-Path $src 'AssemblyInfo.cs') -Raw
$versionMatch = [regex]::Match($assemblyInfo, 'AssemblyFileVersion\("([0-9]+\.[0-9]+\.[0-9]+)\.[0-9]+"\)')
if (-not $versionMatch.Success) { throw 'Could not read AssemblyFileVersion from AssemblyInfo.cs.' }
$displayVersion = $versionMatch.Groups[1].Value
$zipName = "FrameBar-v$displayVersion.zip"
$outZip = Join-Path $dist $zipName
Get-ChildItem -LiteralPath $dist -Filter 'FrameBar-v*.zip' -File | ForEach-Object {
    Remove-Item -LiteralPath $_.FullName -Force
}
$packageDir = Join-Path $obj 'package'
if (Test-Path -LiteralPath $packageDir) { Remove-Item -LiteralPath $packageDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $packageDir | Out-Null
Copy-Item -LiteralPath $outExe -Destination (Join-Path $packageDir 'FrameBar.exe')
Copy-Item -LiteralPath (Join-Path $root 'README.md') -Destination (Join-Path $packageDir 'README.md')
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination (Join-Path $packageDir 'LICENSE')
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($packageDir, $outZip,
    [System.IO.Compression.CompressionLevel]::Optimal, $false)

$exeHash = (Get-FileHash -LiteralPath $outExe -Algorithm SHA256).Hash.ToLowerInvariant()
$zipHash = (Get-FileHash -LiteralPath $outZip -Algorithm SHA256).Hash.ToLowerInvariant()
$sumLines = @("$exeHash  FrameBar.exe", "$zipHash  $zipName")
[System.IO.File]::WriteAllText((Join-Path $root 'SHA256SUMS.txt'),
    (($sumLines -join "`n") + "`n"), (New-Object System.Text.UTF8Encoding($false)))
"Packed $outZip ($((Get-Item -LiteralPath $outZip).Length) bytes)"
$sumLines
