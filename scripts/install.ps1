# Optional per-user install. Works with Windows PowerShell 5.1 and PowerShell 7.
# Copy only from an extracted official distribution directory.
[CmdletBinding()]
param([switch]$NoStartup,[switch]$NoLaunch)
$ErrorActionPreference='Stop'
$local=[Environment]::GetFolderPath('LocalApplicationData')
$root=Join-Path $local 'Programs\PowerSankey'
$source=[IO.Path]::GetFullPath($PSScriptRoot)
$dest=Join-Path $root 'v2'
$main=Join-Path $dest 'PowerSankey.exe'
$old=Join-Path $root 'PowerSankey.exe'
$link=Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'PowerSankey.lnk'
$run='HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if($source -eq $dest){throw 'Use the extracted distribution, not the installed directory.'}
foreach($item in 'PowerSankey.exe','panel\PowerSankey.Panel.exe','panel\PowerSankey.Panel.dll','panel\PowerSankey.Panel.runtimeconfig.json'){
    if(!(Test-Path -LiteralPath (Join-Path $source $item) -PathType Leaf)){throw "Missing $item. Extract the entire ZIP first."}
}
if(Get-Process -Name PowerSankey,PowerSankey.Panel -ErrorAction SilentlyContinue){throw 'Exit PowerSankey from its notification area menu before updating.'}
foreach($folder in $root,$dest){
    if((Test-Path -LiteralPath $folder) -and ((Get-Item -LiteralPath $folder).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Refusing redirected installation directory.'}
}
if((Test-Path -LiteralPath $dest) -and !(Test-Path -LiteralPath $main)){throw 'The destination already contains unrelated files.'}
$ws=New-Object -ComObject WScript.Shell
if((Test-Path -LiteralPath $link) -and ($ws.CreateShortcut($link).TargetPath -notin @($old,$main))){throw 'A different application owns this desktop shortcut.'}
if(!(Test-Path -LiteralPath $run)){New-Item -Path $run -Force|Out-Null}
$was=(Get-Item -LiteralPath $run).GetValue('PowerSankey')
if($was -and $was -notin @(('"' + $old + '" --background'),('"' + $main + '" --background'))){throw 'Another startup entry already uses this name.'}
$files=Get-ChildItem -LiteralPath $source -Force -File|Where-Object { $_.Name -in @('PowerSankey.exe','NOTICE.md','LICENSE','windowsdesktop-LICENSE') -or $_.Extension -eq '.txt' }
if($files.Name -contains 'window.txt' -or $files.Name -contains 'wall-watts.txt'){throw 'Extract to a clean directory first.'}
New-Item -ItemType Directory -Force -Path $dest | Out-Null
foreach($f in $files){
    $out=Join-Path $dest $f.Name
    Copy-Item -LiteralPath $f.FullName -Destination $out -Force
    if((Get-FileHash -LiteralPath $out).Hash -ne (Get-FileHash -LiteralPath $f.FullName).Hash){throw "Copy verification failed: $($f.Name)"}
}
foreach($culture in 'panel','panel\zh-Hans','panel\en'){
    $child=Join-Path $source $culture
    if(Test-Path -LiteralPath $child -PathType Container){
        $localized=Join-Path $dest $culture
        New-Item -ItemType Directory -Force -Path $localized|Out-Null
        Get-ChildItem -LiteralPath $child -File|Where-Object Extension -in @('.exe','.json','.dll','.dat','.bin')|ForEach-Object {
            $file=Join-Path $localized $_.Name
            Copy-Item -LiteralPath $_.FullName -Destination $file -Force
            if((Get-FileHash -LiteralPath $_.FullName).Hash -ne (Get-FileHash -LiteralPath $file).Hash){throw 'Runtime copy verification failed.'}
        }
    }
}
$sc=$ws.CreateShortcut($link)
$sc.TargetPath=$main
$sc.Arguments=''
$sc.WorkingDirectory=$dest
$sc.Description='PowerSankey for Windows'
$sc.WindowStyle=1
$sc.IconLocation=$main+',0'
$sc.Save()
if(!$NoStartup){
    New-ItemProperty -Path $run -Name 'PowerSankey' -Value ('"'+$main+'" --background') -PropertyType String -Force|Out-Null
}elseif($was){Remove-ItemProperty -LiteralPath $run -Name PowerSankey}
if(!$NoLaunch){
    $proc=Start-Process -FilePath $main -ArgumentList '--background' -WorkingDirectory $dest -WindowStyle Hidden -PassThru
    if($proc.WaitForExit(2500)){throw "Meter exited with code $($proc.ExitCode)."}
}
"Installed $main"
