param([ValidateSet('app','test','preview','all')][string]$Target='all')
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc=Join-Path $fx 'csc.exe'
$out=Join-Path $PSScriptRoot 'build'
if (!(Test-Path -LiteralPath $csc -PathType Leaf)){throw 'Need 64-bit .NET Framework 4.8 and its C# compiler.'}
if (!(Test-Path -LiteralPath $out)){New-Item -ItemType Directory -Path $out |Out-Null}
$common=@('/nologo','/langversion:5','/platform:x64','/optimize+','/codepage:65001','/warn:4','/warnaserror+')
foreach ($asm in @('System.dll','System.Core.dll','System.IO.Compression.dll','System.IO.Compression.FileSystem.dll','System.Xaml.dll','System.Management.dll','System.Drawing.dll','System.Windows.Forms.dll','WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll')){
    $common+='/reference:'+(Join-Path $fx $asm)
}
$inputs=@(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -File -Filter '*.cs' |Sort-Object Name|ForEach-Object {$_.FullName})
$common+='/resource:'+(Join-Path $PSScriptRoot 'src\Main.xaml')+',main'
$common+='/win32icon:'+(Join-Path $PSScriptRoot 'assets\pack.ico')
$common+='/win32manifest:'+(Join-Path $PSScriptRoot 'src\app.manifest')
function Compile([string]$name,[string]$kind,[string]$main,[string]$extra){
    $exe=Join-Path $out ($name+'.exe')
    $opts=$common+@(('/target:'+$kind),('/main:SwitchPack.'+$main),('/out:'+$exe))+$inputs
    if($extra){$opts+=Join-Path $PSScriptRoot ('tests\'+$extra)}
    & $csc @opts | Out-Host
    if($LASTEXITCODE -ne 0){throw "Compilation failed: $name"}
    Write-Host "Built $name.exe"
    return $exe
}
if($Target -in 'app','all'){Compile 'SwitchPack' 'winexe' 'Shell' ''|Out-Host}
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

