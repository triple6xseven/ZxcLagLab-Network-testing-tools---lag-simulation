param([switch]$ResolveOnly)

$ErrorActionPreference = 'Stop'
$artifacts = Join-Path $PSScriptRoot 'artifacts'
$pointer = Join-Path $artifacts 'latest.txt'

function Find-Portable([string]$version) {
    if ($version -notmatch '^[0-9][A-Za-z0-9.-]+$') { return }
    $folder = Join-Path (Join-Path $artifacts $version) 'portable'
    $file = Join-Path $folder 'zxcLagLab.exe'
    if (Test-Path -LiteralPath $file -PathType Leaf) { return $file }
}

$exe = $null
if (Test-Path -LiteralPath $pointer -PathType Leaf) {
    $exe = Find-Portable ([IO.File]::ReadAllText($pointer).Trim())
}

if (!$exe) {
    $projectPath = Join-Path $PSScriptRoot 'zxcLagLab.csproj'
    if (Test-Path -LiteralPath $projectPath -PathType Leaf) {
        [xml]$project = Get-Content -LiteralPath $projectPath -Raw
        $exe = Find-Portable ([string]$project.Project.PropertyGroup[0].Version)
    }
}

if (!$exe) {
    [Console]::Error.WriteLine("Portable zxcLagLab.exe not found under $artifacts. Run build.bat and check its output.")
    exit 1
}

if ($ResolveOnly) { Write-Output $exe; exit 0 }
Start-Process -FilePath $exe -WorkingDirectory (Split-Path -LiteralPath $exe)
