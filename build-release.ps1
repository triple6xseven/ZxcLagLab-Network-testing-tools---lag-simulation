param([switch]$Light,[switch]$FrameworkDependent)
$ErrorActionPreference='Stop'
$root=$PSScriptRoot
Set-Location -LiteralPath $root
$env:DOTNET_CLI_HOME=Join-Path $root '.tools\cli'
$env:MSBuildEnableWorkloadResolver='false'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$sdk=Join-Path $root '.tools\dotnet\dotnet.exe'
if(!(Test-Path -LiteralPath $sdk)){$sdk=(Get-Command dotnet -ErrorAction Stop).Source}
$name=if($Light){'portable-light'}else{'portable'}
if($FrameworkDependent){$name+='-framework'}
[xml]$project=Get-Content -LiteralPath (Join-Path $root 'zxcLagLab.csproj')
$version=[string]$project.Project.PropertyGroup[0].Version
if($version -notmatch '^[0-9][A-Za-z0-9.\-]+$'){throw 'Invalid version'}
$output=[IO.Path]::GetFullPath((Join-Path $root (Join-Path (Join-Path 'artifacts' $version) $name)))
$allowed=[IO.Path]::GetFullPath((Join-Path $root 'artifacts'))+[IO.Path]::DirectorySeparatorChar
if(!$output.StartsWith($allowed,[StringComparison]::OrdinalIgnoreCase)){throw 'Invalid output path'}
if(Test-Path -LiteralPath $output){Remove-Item -LiteralPath $output -Recurse -Force}
$selfContained=if($FrameworkDependent){'false'}else{'true'}
$buildArgs=@('publish','zxcLagLab.csproj','-c','Release','-r','win-x64','--self-contained',$selfContained,'-o',$output,'-p:MSBuildEnableWorkloadResolver=false')
if($Light){$buildArgs+='-p:Light=1'}
& $sdk @buildArgs
if($LASTEXITCODE -ne 0){throw 'Publish failed'}
foreach($file in @('zxcLagLab.exe','zxcLagLab.pdb','WinDivert.dll','WinDivert64.sys','LICENSE','THIRD-PARTY-NOTICES.txt','licenses\WinDivert-LICENSE.txt','licenses\WinDivert-2.2.2-source.zip','assets\dark-forged.png','assets\alien-alloy.png')){if(!(Test-Path -LiteralPath (Join-Path $output $file))){throw ('Missing release file: '+$file)}}
foreach($doc in 'README.md','RELEASE-NOTES.md','CONTRIBUTING.md','MONITORING-MVP.md'){
    Copy-Item -LiteralPath (Join-Path $root $doc) -Destination $output
}
Copy-Item -LiteralPath (Join-Path $root 'examples') -Destination $output -Recurse
$sha=[Security.Cryptography.SHA256]::Create()
try {
    $manifest=Get-ChildItem -LiteralPath $output -Recurse -File | ForEach-Object {
        $file=[IO.File]::OpenRead($_.FullName)
        try { $hash=[BitConverter]::ToString($sha.ComputeHash($file)).Replace('-','') } finally {$file.Dispose()}
        $hash+'  '+$_.FullName.Substring($output.Length+1)
    }
} finally {$sha.Dispose()}
[IO.File]::WriteAllLines((Join-Path $output 'SHA256SUMS.txt'),$manifest,[Text.UTF8Encoding]::new($false))
$archive=Join-Path $root ('artifacts\zxcLagLab-'+$version+'-'+$name+'.zip')
if(Test-Path -LiteralPath $archive){Remove-Item -LiteralPath $archive -Force}
Add-Type -AssemblyName System.IO.Compression,System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($output,$archive,[IO.Compression.CompressionLevel]::Optimal,$false)
if(!$Light -and !$FrameworkDependent){
    [IO.File]::WriteAllText((Join-Path $root 'artifacts\latest.txt'),$version+[Environment]::NewLine)
}
Write-Output ('Ready: '+$archive)
Write-Output ('Run: '+(Join-Path $output 'zxcLagLab.exe'))
