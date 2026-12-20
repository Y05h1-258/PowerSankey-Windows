#requires -Version 7.0
[CmdletBinding()]
param(
    [ValidateSet('x64','x86','arm64')][string]$Arch='x64',
    [switch]$FrameworkDependent,
    [switch]$SkipTests,
    [switch]$Zip
)
$ErrorActionPreference='Stop'
$ProgressPreference='SilentlyContinue'
$src=Join-Path $PSScriptRoot 'src'
$out=Join-Path $PSScriptRoot 'out'
$mode=if($FrameworkDependent){'compact'}else{'portable'}
$base="PowerSankey-v2.1.0-win-$Arch-$mode"
$stage=Join-Path $out $base
$native=Join-Path $out "obj-$Arch"
function Invoke-PowerBuild([string]$task,[string]$path){
    $opts=@('-NoLogo','-NoProfile','-File',(Join-Path $src 'build.ps1'),'-Target',$task,'-Arch',$Arch,'-Out',$path)
    if(!$FrameworkDependent){$opts+='-Bundle'}
    & pwsh @opts
    if($LASTEXITCODE){throw "Build failed ($task / $Arch)"}
}
if(!$SkipTests){
    Invoke-PowerBuild tests $native
    $hostArch=[System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString()
    if($Arch -eq $hostArch -or ($Arch -eq 'x86' -and $hostArch -eq 'X64')){
        & "$native\tests.exe"
        if($LASTEXITCODE){throw 'Meter tests failed'}
    }else{"Cross-compiled $Arch tests. Run them on matching hardware."}
}
Invoke-PowerBuild native $native
Invoke-PowerBuild ui (Join-Path $stage 'panel')
Copy-Item -LiteralPath "$native\PowerSankey.exe" -Destination $stage -Force
Copy-Item -LiteralPath "$PSScriptRoot\docs\使用说明.txt","$PSScriptRoot\scripts\install.ps1","$PSScriptRoot\NOTICE.md","$PSScriptRoot\LICENSE" -Destination $stage -Force
if(!$FrameworkDependent){
    # Keep the runtime notices with the binaries. Resolve the exact restored packages from the SDK assets.
    $assets=Get-Content "$src\obj\project.assets.json" -Raw|ConvertFrom-Json -AsHashtable
    $pkg=$assets.packageFolders.Keys|Select-Object -First 1
    $tfm=$assets.project.frameworks.Values|Select-Object -First 1
    foreach($type in 'netcore','windowsdesktop'){
        $runtime="microsoft.$type.app.runtime.win-$Arch"
        $p=$tfm.downloadDependencies|Where-Object name -eq $runtime|Select-Object -First 1
        if($p){$version=($p.version -split '[\[\], ]+' | Where-Object {$_})[0];$folder=Join-Path $pkg "$runtime\$version"}
        else{$folder=(Get-ChildItem -LiteralPath (Join-Path $pkg $runtime) -Directory|Sort-Object { [version]$_.Name } -Descending|Select-Object -First 1).FullName}
        if (!(Test-Path -LiteralPath $folder)){throw "Missing runtime package: $runtime"}
        Get-ChildItem $folder -File|Where-Object Name -Match '^LICENSE|^THIRD-PARTY'|ForEach-Object {
            Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $stage "$type-$($_.Name)") -Force
        }
    }
}
if($Zip){
    if(Test-Path "$stage\lab"){throw 'The release directory contains test data. Build in a clean checkout.'}
    if(Get-ChildItem $stage -Recurse -File|Where-Object Name -Match '\.sqlite|\.ini$|\.log$|\.csv$|^window\.txt$'){throw 'Unexpected private data in package'}
    $archive=Join-Path $out "$base.zip"
    Compress-Archive -LiteralPath $stage -DestinationPath $archive -CompressionLevel Optimal -Force
    $hash=(Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $base.zip" | Set-Content -Encoding ascii -Path "$archive.sha256"
}
$stage
