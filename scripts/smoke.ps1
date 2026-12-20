#requires -Version 7.0
param([ValidateSet('x64','x86','arm64')][string]$Arch='x64')
$ErrorActionPreference='Stop'
$oldFlag=$env:PSK_LAB
$meter=$null
$dir=Join-Path $PSScriptRoot '..\out'
$name="PowerSankey-v2.1.0-win-$Arch-portable"
$unique=Join-Path $dir ('smoke-'+[guid]::NewGuid().ToString('N'))
$folder=Join-Path $unique $name
& "$PSScriptRoot\check-package.ps1" -Arch $Arch
[IO.Compression.ZipFile]::ExtractToDirectory((Join-Path $dir "$name.zip"),$unique)
$exe=Join-Path $folder PowerSankey.exe
$panel=Join-Path $folder 'panel\PowerSankey.Panel.exe'
try{
    $env:PSK_LAB='1'
    $meter=Start-Process -FilePath $exe -ArgumentList '--background' -WindowStyle Hidden -PassThru
    if($meter.WaitForExit(5000)){throw 'Lab instance already running or failed to start'}
    foreach($check in 'render verify','livecheck'){
        $ui=Start-Process -FilePath $panel -ArgumentList "1 $check" -WindowStyle Hidden -PassThru
        if(!$ui.WaitForExit(90000)){throw 'UI test timed out'}
        $report=if($check -eq 'livecheck'){'lab\livecheck.txt'}else{'lab\shots\report.txt'}
        $details=Get-Content (Join-Path $folder $report) -Raw
        $details
        if($ui.ExitCode -ne 0 -or $details -notmatch 'PASS' -or $details -match 'FAIL'){throw "UI test failed; inspect $folder\lab"}
    }
}finally{
    if($meter -and !$meter.HasExited){
        Start-Process -FilePath $exe -ArgumentList '--quit' -WindowStyle Hidden -Wait
        [void]$meter.WaitForExit(10000)
    }
    $env:PSK_LAB=$oldFlag
}
