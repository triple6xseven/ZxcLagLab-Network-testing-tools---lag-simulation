$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath($PSScriptRoot)
[xml]$project=Get-Content -LiteralPath (Join-Path $root 'zxcLagLab.csproj')
$version=[string]$project.Project.PropertyGroup[0].Version
if($version -notmatch '^[A-Za-z0-9.\-]+$'){throw 'Invalid version'}
$output=Join-Path $root ('artifacts\zxcLagLab-'+$version+'-source.zip')
New-Item -ItemType Directory -Path (Join-Path $root 'artifacts') -Force | Out-Null
Add-Type -AssemblyName System.IO.Compression,System.IO.Compression.FileSystem
$stream=[IO.File]::Open($output,[IO.FileMode]::Create)
try {
    $zip=[IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Create)
    try {
        $files=@(Get-ChildItem -LiteralPath $root -File -Force | Where-Object {
            $_.Extension -in '.cs','.csproj','.bat','.ps1','.manifest','.ico','.bmp','.iss','.md','.png' -or
            $_.Name -in '.gitignore','.gitattributes','global.json','LICENSE','THIRD-PARTY-NOTICES.txt','WinDivert.dll','WinDivert64.sys'
        })
        foreach($folder in @('assets','examples','licenses')){
            $files+=Get-ChildItem -LiteralPath (Join-Path $root $folder) -File -Recurse | Where-Object {
                $_.Extension -in '.md','.ttf','.txt','.png','.zxcscenario' -or $_.Name -eq 'WinDivert-2.2.2-source.zip'
            }
        }
        foreach($file in $files){
            if($file.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Source links are unsupported.'}
            $relative=$file.FullName.Substring($root.Length+1).Replace('\','/')
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$file.FullName,$relative,[IO.Compression.CompressionLevel]::Optimal)|Out-Null
        }
    } finally {$zip.Dispose()}
} finally {$stream.Dispose()}
Write-Output ('Source: '+$output)
