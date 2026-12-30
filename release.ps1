# Build from an explicit source inventory. Never recurse into a user's package or backup folder.
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$release='SwitchPack-Community-3.0.0-rc.5'
$dist=Join-Path $PSScriptRoot 'dist'
$sourceFiles=@(
    '.editorconfig','.gitattributes','.gitignore',
    '.github/workflows/windows.yml','.github/ISSUE_TEMPLATE/bug_report.yml','.github/PULL_REQUEST_TEMPLATE.md',
    'README.md','LICENSE','SECURITY.md','CONTRIBUTING.md','CHANGELOG.md','build.ps1','release.ps1','docs/QuickStart.md',
    'docs/Fonts.md','docs/Maintenance.md','docs/Companion.md','docs/toolbox.png','docs/game-check.png','docs/Themes.md','docs/Compatibility.md','docs/English.md','docs/Recovery.md','docs/Release.md','docs/NextPhase.md','docs/Workbench.md','docs/health.png','docs/compare.png','docs/overview.png',
    'assets/pack.ico','assets/icon.py','assets/TerminalWide.ttf','assets/TerminalDisplay.ttf',
    'src/ErrorBook.cs','src/GameCheck.cs','src/GamePage.cs','src/GameScan.cs','src/Maintenance.cs','src/StationArt.cs','src/Kinetics.cs','src/InputMotion.cs','src/FieldMotion.cs','src/MouseDepth.cs','src/RelayScene.cs','src/FrameMeter.cs',
    'src/CompanionProfile.cs','src/Companion.cs','src/AudioSpectrum.cs','src/MusicDeck.cs','src/Player.cs','tests/AudioFixture.cs',
    'src/ThemeLibrary.cs','src/ThemeStudio.cs','src/WallpaperEdit.cs',
    'src/ThemeProfile.cs','src/ThemeArt.cs','src/ThemeMotion.cs','src/Themes.cs','src/BackupAudit.cs','src/Comparison.cs','src/Diagnostics.cs','src/Tools.cs','src/ToolPages.cs',
    'src/Backup.cs','src/Card.cs','src/Dialogs.cs','src/DialogPanels.cs','src/Main.xaml','src/Package.cs','src/Rules.cs',
    'src/Shell.cs','src/Store.cs','src/app.manifest','tests/Tests.cs','tests/Preview.cs','tests/MotionPreview.cs'
)
$portableFiles=@('build/SwitchPack.exe','docs/QuickStart.md','README.md','LICENSE','SECURITY.md','CONTRIBUTING.md','CHANGELOG.md',
    'docs/Fonts.md','docs/Maintenance.md','docs/Companion.md','docs/toolbox.png','docs/game-check.png','docs/Themes.md','docs/Compatibility.md','docs/English.md','docs/Recovery.md','docs/Release.md','docs/NextPhase.md','docs/Workbench.md','docs/health.png','docs/compare.png','docs/overview.png')
foreach($path in @($PSScriptRoot,(Join-Path $PSScriptRoot 'build'),$dist)){
    if((Test-Path -LiteralPath $path) -and ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Unexpected link: $path"}
}
foreach($item in $sourceFiles){
    $file=Get-Item -LiteralPath (Join-Path $PSScriptRoot $item) -Force
    if($file.Attributes -band [IO.FileAttributes]::ReparsePoint -or $file.Length -gt 2MB){throw "Unexpected source $item"}
    if ($file.Extension -notin '.ico','.png','.ttf') {
        $text=Get-Content -LiteralPath $file.FullName -Encoding UTF8 -Raw
        if($text -match '(?i)([a-z]:[\\/]users[\\/]|-----BEGIN (?:RSA |EC |OPENSSH )?PRIVATE KEY-----|github_pat_[a-z0-9_]{30,}|gh[pousr]_[a-z0-9]{20,})'){
            throw "Possible personal data in $item. Review before publishing."
        }
    }
}
& (Join-Path $PSScriptRoot 'build.ps1') all
if(!(Test-Path -LiteralPath $dist)){New-Item -ItemType Directory -Path $dist|Out-Null}
Add-Type -AssemblyName System.IO.Compression.FileSystem
function MakeArchive([string]$name,[string]$prefix,[string[]]$items,[bool]$portable){
    $final=Join-Path $dist $name
    $work=Join-Path $dist ('.pack-'+[Guid]::NewGuid().ToString('N')+'.partial')
    $expected=@{}
    $writer=[IO.Compression.ZipFile]::Open($work,[IO.Compression.ZipArchiveMode]::Create)
    try{
        foreach($file in $items){
            $p=Join-Path $PSScriptRoot $file
            $entry=$prefix+'/'+$file
            if($portable -and $file -eq 'build/SwitchPack.exe'){$entry=$prefix+'/SwitchPack.exe'}
            if($portable -and $file -eq 'docs/QuickStart.md'){$entry=$prefix+'/先读我.txt'}
            $expected[$entry]=(Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash
            $null=[IO.Compression.ZipFileExtensions]::CreateEntryFromFile($writer,$p,$entry,[IO.Compression.CompressionLevel]::Optimal)
        }
        if($portable){$null=$writer.CreateEntry($prefix+'/packages/')}
    }finally{$writer.Dispose()}
    $reader=[IO.Compression.ZipFile]::OpenRead($work)
    try{
        foreach($entry in $reader.Entries){
            if($entry.FullName -eq ($prefix+'/packages/')){continue}
            $stream=$entry.Open()
            try{$actual=(Get-FileHash -InputStream $stream -Algorithm SHA256).Hash}finally{$stream.Dispose()}
            if(!$expected.ContainsKey($entry.FullName) -or $expected[$entry.FullName] -ne $actual){throw 'Archive verification failed'}
            $expected.Remove($entry.FullName)
        }
        if($expected.Count -ne 0){throw 'Missing release files'}
    }finally{$reader.Dispose()}
    if(Test-Path -LiteralPath $final){
        if((Get-Item -LiteralPath $final -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Unexpected output link'}
        [IO.File]::Copy($work,$final,$true)
        if((Get-FileHash -LiteralPath $final).Hash -ne (Get-FileHash -LiteralPath $work).Hash){throw 'Final copy verification failed'}
        Remove-Item -LiteralPath $work
    }else{Move-Item -LiteralPath $work -Destination $final}
    Write-Host "Verified: $name"
    return (Get-FileHash -LiteralPath $final -Algorithm SHA256).Hash.ToLowerInvariant()+'  '+$name
}
$hashes=@(
    MakeArchive ($release+'-win-x64.zip') 'SwitchPack' $portableFiles $true
    MakeArchive ($release+'-source.zip') 'SwitchPack-Community' $sourceFiles $false
)
$hashPath=Join-Path $dist 'SHA256SUMS.txt'
if((Test-Path -LiteralPath $hashPath) -and ((Get-Item -LiteralPath $hashPath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unexpected output link'}
$hashes|Set-Content -LiteralPath $hashPath -Encoding ascii
