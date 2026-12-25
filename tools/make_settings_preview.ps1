param([string]$Out = "", [int]$Page = 2, [switch]$OpenTheme)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$obj = Join-Path $root 'obj'
New-Item -ItemType Directory -Force -Path $obj | Out-Null
if ([string]::IsNullOrEmpty($Out)) { $Out = Join-Path $root 'preview-settings.png' }
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' |
    Where-Object { $_.Name -ne 'Program.cs' } | ForEach-Object FullName
$tool = Join-Path $obj 'make_settings_preview.exe'
& $csc /nologo /target:exe /platform:x64 /optimize+ '/main:FrameBar.SettingsPreviewTool' "/out:$tool" `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Security.dll `
    (Join-Path $root 'tools\make_settings_preview.cs') @sources
if ($LASTEXITCODE -ne 0) { throw 'settings preview tool build failed' }
if ($OpenTheme) { & $tool $Out $Page open } else { & $tool $Out $Page }
if ($LASTEXITCODE -ne 0) { throw 'settings preview render failed' }
