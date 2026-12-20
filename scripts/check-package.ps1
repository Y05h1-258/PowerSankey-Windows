#requires -Version 7.0
param([ValidateSet('x64','x86','arm64')][string]$Arch='x64',[switch]$FrameworkDependent)
$ErrorActionPreference='Stop'
$mode=if($FrameworkDependent){'compact'}else{'portable'}
$dir=Join-Path $PSScriptRoot '..\out'
$base="PowerSankey-v2.1.0-win-$Arch-$mode"
$zip=Join-Path $dir "$base.zip"
$expected=((Get-Content -LiteralPath "$zip.sha256" -Raw) -split '\s+')[0]
if((Get-FileHash $zip).Hash -ne $expected){throw 'SHA256 mismatch'}
$pkg=[IO.Compression.ZipFile]::OpenRead($zip)
try{
    $index=@{}
    foreach($f in $pkg.Entries){
        $n=$f.FullName.Replace('\','/')
        if(!$n.StartsWith("$base/") -or $n.Contains('../') -or $n -match '(^|/)lab/|\.sqlite|\.csv|\.ini$|\.log$|window\.txt|wall-watts\.txt'){throw "Unexpected file: $n"}
        $index[$n.Substring($base.Length+1)]=$f
    }
    $required=@('PowerSankey.exe','panel/PowerSankey.Panel.exe','panel/PowerSankey.Panel.dll','panel/PowerSankey.Panel.runtimeconfig.json','install.ps1','NOTICE.md','LICENSE','使用说明.txt')
    if(!$FrameworkDependent){$required+=@('panel/coreclr.dll','panel/PresentationFramework.dll','netcore-LICENSE.TXT','windowsdesktop-LICENSE')}
    foreach($f in $required){if(!$index.ContainsKey($f)){throw "Missing $f"}}
    foreach($f in 'PowerSankey.exe','panel/PowerSankey.Panel.exe'){
        $stream=$index[$f].Open()
        $bytes=[IO.MemoryStream]::new()
        try{
            $stream.CopyTo($bytes)
            $raw=$bytes.ToArray()
            $pe=[BitConverter]::ToInt32($raw,0x3c)
            $machine=[BitConverter]::ToUInt16($raw,$pe+4)
            $type=@{x64=0x8664;x86=0x014c;arm64=0xAA64}[$Arch]
            if($machine -ne $type){throw "Unexpected PE architecture in $f"}
        }finally{$stream.Dispose();$bytes.Dispose()}
    }
    "PASS $base ($($pkg.Entries.Count) files; hash, architecture, structure, privacy)"
}finally{$pkg.Dispose()}
