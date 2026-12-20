param([string]$Target="all",[string]$Out="$PSScriptRoot\..\out\dev",[ValidateSet('x64','x86','arm64')][string]$Arch='x64',[switch]$Bundle)
$ErrorActionPreference='Stop'
$Out=(New-Item -ItemType Directory -Force $Out).FullName
$env:DOTNET_CLI_TELEMETRY_OPTOUT=1
$env:DOTNET_NOLOGO=1
if ($Target -eq "all"){
    # Isolate the MSVC developer shell. Some installations round-trip
    # Unicode environment variables through the legacy console code page.
    & pwsh -NoLogo -NoProfile -File $PSCommandPath -Target native -Out $Out -Arch $Arch
    if ($LASTEXITCODE) {throw 'native build failed'}
} elseif ($Target -ne "ui"){
    $vs=& "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    Import-Module "$vs\Common7\Tools\Microsoft.VisualStudio.DevShell.dll"
    $compilerArch=if($Arch -eq 'x64'){'amd64'}else{$Arch}
    Enter-VsDevShell -VsInstallPath $vs -Arch $compilerArch -HostArch amd64 -SkipAutomaticLocation -DevCmdArguments "-no_logo"
    Push-Location $Out
    $tempA=$env:TMP
    $tempB=$env:TEMP
    $env:TMP=$env:TEMP='.'
    try {
        $flags=@('/nologo','/std:c++20','/permissive-','/O2','/W4','/EHsc','/MT','/utf-8','/DUNICODE','/D_UNICODE','/DNOMINMAX','/D_WIN32_WINNT=0x0A00','/guard:cf')
        if ($Target -in "probe","tests"){
            & cl.exe @flags /c "$PSScriptRoot\$Target.cpp"
            if ($LASTEXITCODE) {throw 'compile failed'}
            & link.exe /nologo "$Target.obj" "/out:$Target.exe" wbemuuid.lib oleaut32.lib cfgmgr32.lib user32.lib winsqlite3.lib ole32.lib shell32.lib advapi32.lib
        } else {
            & rc.exe /nologo "/i$PSScriptRoot" /fo app.res "$PSScriptRoot\app.rc"
            if ($LASTEXITCODE) {throw 'rc failed'}
            & cl.exe @flags /c "$PSScriptRoot\main.cpp"
            if ($LASTEXITCODE) {throw 'compile failed'}
            & link.exe /nologo main.obj app.res /out:PowerSankey.exe /subsystem:windows /guard:cf /DYNAMICBASE /NXCOMPAT wbemuuid.lib oleaut32.lib cfgmgr32.lib user32.lib advapi32.lib shell32.lib ole32.lib winsqlite3.lib gdi32.lib
        }
        if ($LASTEXITCODE) {throw 'native build failed'}

    } finally {$env:TMP=$tempA; $env:TEMP=$tempB; Pop-Location}
}
if ($Target -in "all","ui"){
    $self=$Bundle.IsPresent.ToString().ToLowerInvariant()
    & dotnet publish "$PSScriptRoot\Panel.csproj" -c Release -o $Out -r "win-$Arch" "-p:SelfContained=$self" -p:DebugType=None -p:PublishReadyToRun=false
    if ($LASTEXITCODE) {throw 'UI build failed'}
}
