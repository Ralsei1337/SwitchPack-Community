param([ValidateSet('app','test','preview','all')][string]$Target='all')
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc=Join-Path $fx 'csc.exe'
$out=Join-Path $PSScriptRoot 'build'
if (!(Test-Path -LiteralPath $csc -PathType Leaf)){throw 'Need 64-bit .NET Framework 4.8 and its C# compiler.'}
if (!(Test-Path -LiteralPath $out)){New-Item -ItemType Directory -Path $out |Out-Null}
# Optional local illustrations live outside the code/release inventory. Never copy an entire personal directory.
$art=Join-Path $PSScriptRoot 'local-art'
$themes=Join-Path $out 'themes'
if (Test-Path -LiteralPath $art -PathType Container){
    foreach ($dir in @($art,$out,$themes)){
        if ((Test-Path -LiteralPath $dir) -and ((Get-Item -LiteralPath $dir -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unexpected link in theme path'}
    }
    [IO.Directory]::CreateDirectory($themes) | Out-Null
    foreach ($name in @('deepseek.png','gpt.png','gemini.png','claude.png','miku.png','tianyi.png','CREDITS.md')){
        $from=Join-Path $art $name
        $to=Join-Path $themes $name
        if (!(Test-Path -LiteralPath $from -PathType Leaf)){continue}
        $item=Get-Item -LiteralPath $from -Force
        if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $item.Length -gt 2MB){throw "Unexpected art file: $name"}
        if (Test-Path -LiteralPath $to){
            if (((Get-Item -LiteralPath $to -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-FileHash -LiteralPath $to).Hash -ne (Get-FileHash -LiteralPath $from).Hash){throw "Review existing build/themes/$name before replacing it"}
        }else{ [IO.File]::Copy($from,$to,$false) }
    }
}
# Static operator backgrounds are optional, offline, and never part of the release inventory.
$operators=Join-Path $art 'operators'
if (Test-Path -LiteralPath $operators -PathType Container){
    $gallery=Join-Path $themes 'operators'
    foreach($dir in $operators,$gallery){
        if ((Test-Path -LiteralPath $dir) -and ((Get-Item -LiteralPath $dir -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unexpected operator folder link'}
    }
    [IO.Directory]::CreateDirectory($gallery) | Out-Null
    $ids='chen perlica laevatain yvonne zhuangfy tangtang rossi gilberta ardelia lastrite lifeng wulfgard ember arclight avywenna pogranichnik snowshine warfarin endministrator1 endministrator2 xaihi liino sweetpie dapan'.Split(' ')
    # The optional, locally supplied animation atlas is not part of the static catalog.
    $names=@('CREDITS.md','chen-live.png')+@($ids | ForEach-Object { "$_.png"; "$_-card.png" })
    foreach($name in $names){
        $from=Join-Path $operators $name
        $to=Join-Path $gallery $name
        if (!(Test-Path -LiteralPath $from -PathType Leaf)){continue}
        $item=Get-Item -LiteralPath $from -Force
        if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $item.Length -gt 5MB){throw "Unexpected local illustration: $name"}
        if(Test-Path -LiteralPath $to){
            if (((Get-Item -LiteralPath $to -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-FileHash -LiteralPath $to).Hash -ne (Get-FileHash -LiteralPath $from).Hash){throw "Review build/themes/operators/$name before replacing it"}
        }else{ [IO.File]::Copy($from,$to,$false) }
    }
}
$common=@('/nologo','/langversion:5','/platform:x64','/optimize+','/codepage:65001','/warn:4','/warnaserror+')
foreach ($asm in @('System.dll','System.Core.dll','System.IO.Compression.dll','System.IO.Compression.FileSystem.dll','System.Xaml.dll','System.Management.dll','System.Drawing.dll','System.Windows.Forms.dll','WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll')){
    $common+='/reference:'+(Join-Path $fx $asm)
}
$inputs=@(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -File -Filter '*.cs' |Sort-Object Name|ForEach-Object {$_.FullName})
$common+='/resource:'+(Join-Path $PSScriptRoot 'src\Main.xaml')+',main'
$common+='/win32icon:'+(Join-Path $PSScriptRoot 'assets\pack.ico')
$common+='/win32manifest:'+(Join-Path $PSScriptRoot 'src\app.manifest')
# WPF pack resources keep the two static OFL faces private to each executable.
$fonts=Join-Path $out 'terminal.g.resources'
if ((Test-Path -LiteralPath $fonts) -and (Get-Item -LiteralPath $fonts -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Unexpected font resource link'}
$writer=[Resources.ResourceWriter]::new($fonts)
try{
    foreach($face in 'TerminalWide','TerminalDisplay'){
        $font=Get-Item -LiteralPath (Join-Path $PSScriptRoot ('assets/'+$face+'.ttf')) -Force
        if($font.Attributes -band [IO.FileAttributes]::ReparsePoint -or $font.Length -gt 128KB){throw 'Unexpected font'}
        $writer.AddResource(('assets/'+$face.ToLowerInvariant()+'.ttf'),[IO.File]::OpenRead($font.FullName),$true)
    }
}finally{$writer.Dispose()}
function Compile([string]$name,[string]$kind,[string]$main,[string]$extra){
    $exe=Join-Path $out ($name+'.exe')
    $opts=$common+@(('/resource:'+$fonts+','+$name+'.g.resources'),('/target:'+$kind),('/main:SwitchPack.'+$main),('/out:'+$exe))+$inputs
    if($extra){
        $opts+=Join-Path $PSScriptRoot ('tests\'+$extra)
        $opts+=Join-Path $PSScriptRoot 'tests\AudioFixture.cs'
        if($main -eq 'Preview'){$opts+=Join-Path $PSScriptRoot 'tests\MotionPreview.cs'}
    }
    & $csc @opts | Out-Host
    if($LASTEXITCODE -ne 0){throw "Compilation failed: $name"}
    Write-Host "Built $name.exe"
    return $exe
}
if($Target -in 'app','all'){
    $app=Compile 'SwitchPack' 'winexe' 'Shell' ''
    Write-Host $app
    if($Target -eq 'all'){
        # A pipeline waits for a WinExe, just like the test runners below.
        & $app --startup-check | Out-Host
        if($LASTEXITCODE -ne 0){throw "SwitchPack startup check failed ($LASTEXITCODE)"}
        Write-Host 'PASS WinExe cold startup: home layout and embedded fonts (no preferences or devices)'
    }
}
if($Target -in 'test','all'){
    $tests=Compile 'SwitchPack.Tests' 'exe' 'Tests' 'Tests.cs'
    & $tests
    if($LASTEXITCODE -ne 0){throw 'Tests failed'}
}
if($Target -eq 'preview'){
    $ui=Compile 'SwitchPack.Preview' 'exe' 'Preview' 'Preview.cs'
    & $ui
    if($LASTEXITCODE -ne 0){throw 'Preview failed'}
}
