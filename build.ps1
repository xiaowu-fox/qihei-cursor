# Build script for Qihei Cursor (single-file WPF, csc)
$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$src  = Join-Path $root 'Program.cs'
if (-not (Test-Path $src)) { throw 'Program.cs not found' }

$exeName = -join ([char]0x67D2, [char]0x563F, [char]0x6307, [char]0x9488) + '.exe'

$build = Join-Path $env:TEMP 'qihei_cursor_build'
if (Test-Path $build) { Remove-Item -LiteralPath $build -Recurse -Force }
New-Item -ItemType Directory -Path $build | Out-Null
Copy-Item -LiteralPath $src -Destination (Join-Path $build 'Program.cs') -Force

$gac = 'C:\Windows\Microsoft.NET\assembly'
function Find-Dll($folder, $name) {
  $hit = Get-ChildItem -Path (Join-Path $gac $folder) -Recurse -Filter ($name + '.dll') -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -match 'v4.0_' } | Select-Object -First 1
  if (-not $hit) { throw "assembly missing: $name" }
  return $hit.FullName
}

$refs = @(
  (Find-Dll 'GAC_64'     'PresentationCore'),
  (Find-Dll 'GAC_MSIL'   'PresentationFramework'),
  (Find-Dll 'GAC_MSIL'   'WindowsBase'),
  (Find-Dll 'GAC_MSIL'   'System.Xaml')
)

$csc    = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$outExe = Join-Path $build $exeName
$argList = @('/nologo', '/target:winexe', '/platform:x64', '/unsafe-', ('/out:"' + $outExe + '"'))
foreach ($r in $refs) { $argList += ('/reference:"' + $r + '"') }
$icoPath = Join-Path $root ($exeName -replace '\.exe$', '.ico')
if (Test-Path $icoPath) { $argList += ('/win32icon:"' + $icoPath + '"') }
$argList += ('"' + (Join-Path $build 'Program.cs') + '"')

Write-Host 'Compiling...'
& $csc $argList
if ($LASTEXITCODE -ne 0) { throw 'csc failed' }

$dest = Join-Path $root $exeName
Copy-Item -LiteralPath $outExe -Destination $dest -Force
Write-Host ('Built: ' + $dest)
Write-Host ('Size: ' + (Get-Item -LiteralPath $dest).Length)
