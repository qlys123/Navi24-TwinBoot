param(
 [string]$Out=(Join-Path $PSScriptRoot '..\release'),
 [string]$Runtime='',
 [string]$AssetId='',
 [switch]$Test,
 [switch]$Pack
)
$ErrorActionPreference='Stop'
$root=$PSScriptRoot
$Out=[IO.Path]::GetFullPath($Out)
$version='1.9.0'
$name="Navi24-Runtime-$version.zip"
$gen=Join-Path $Out 'obj'
New-Item -ItemType Directory -Path $gen -Force | Out-Null
if($Runtime -eq ''){$Runtime=Join-Path $Out $name}
if($Pack){
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $p=[IO.File]::Open($Runtime,[IO.FileMode]::CreateNew)
    $z=[IO.Compression.ZipArchive]::new($p,[IO.Compression.ZipArchiveMode]::Create,$true,[Text.Encoding]::UTF8)
    $switchName="$([char]0x8FDB)$([char]0x5165)macos.exe"
    try{
        foreach($entry in @('TwinBoot.exe','Collect.exe',$switchName,'docs/Guide.txt')){
            if($entry -eq 'docs/Guide.txt'){$file=Join-Path $root $entry}else{$file=Join-Path $Out $entry}
            $item=$z.CreateEntry($entry,[IO.Compression.CompressionLevel]::Optimal)
            $item.LastWriteTime=[DateTimeOffset]::Parse('2026-12-29T00:00:00+00:00')
            $s=$item.Open()
            try{$bytes=[IO.File]::ReadAllBytes($file);$s.Write($bytes,0,$bytes.Length)}finally{$s.Dispose()}
        }
    }finally{$z.Dispose();$p.Dispose()}
    if($AssetId -eq ''){Get-FileHash -LiteralPath $Runtime;return}
}
if($AssetId -notmatch '^[1-9][0-9]{0,15}$'){throw 'Set -AssetId to the numeric GitHub Release runtime asset ID.'}
$len=(Get-Item -LiteralPath $Runtime).Length
if($len -gt 8000000 -or $len -lt 10000){throw 'Only the small public runtime is supported.'}
$sha=(Get-FileHash -LiteralPath $Runtime -Algorithm SHA256).Hash.ToLowerInvariant()
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$switchName="$([char]0x8FDB)$([char]0x5165)macos.exe"
$z=[IO.Compression.ZipFile]::OpenRead($Runtime)
try{
    $sw=$z.GetEntry($switchName)
    if(!$sw -or $sw.Length -le 4096 -or $sw.Length -gt 1048576){throw 'Invalid switcher member'}
    $stream=$sw.Open()
    try{$switchSha=(Get-FileHash -Algorithm SHA256 -InputStream $stream).Hash.ToLowerInvariant()}finally{$stream.Dispose()}
}finally{$z.Dispose()}
$pin='namespace TwinBoot { internal static class Pin { public const string Name="'+$name+'",Version="'+$version+'",Digest="'+$sha+'",Asset="'+$AssetId+'",SwitchDigest="'+$switchSha+'"; public const long Bytes='+$len+'L; } }'
[IO.File]::WriteAllText("$gen\Pin.cs",$pin)
$mac=(Resolve-Path -LiteralPath "$root\mac").Path
$mediaIndex=Join-Path $gen 'Stage.tsv'
$mediaList=@(Get-ChildItem -LiteralPath $mac -File -Recurse | Sort-Object FullName | ForEach-Object {
    $key=$_.FullName.Substring($mac.Length+1).Replace('\','/')
    (Get-FileHash -Algorithm SHA256 -LiteralPath $_.FullName).Hash.ToLowerInvariant()+'  '+$key
})
[IO.File]::WriteAllLines($mediaIndex,$mediaList,[Text.UTF8Encoding]::new($false))
$fw=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$compiler="$fw\csc.exe"
$files=@("$root\src\BootRead.cs","$root\src\Common.cs","$root\src\GitFetch.cs","$root\src\Hardware.cs","$root\src\InputPorts.cs","$root\src\RootPorts.cs","$root\src\BoardFit.cs","$root\src\ProfileXml.cs","$root\src\DriverRules.cs","$root\src\SataPlan.cs","$root\src\SataBind.cs","$root\src\SataReview.cs","$root\src\SataStorage.cs","$root\src\Apple.cs","$root\launcher\StorageContract.cs","$root\launcher\Sources.cs","$root\launcher\Portable.cs","$root\launcher\Bench.cs","$root\launcher\Support.cs","$root\launcher\SataDialog.cs","$root\launcher\LaunchSata.cs","$root\launcher\Launcher.cs","$gen\Pin.cs")
$options=@('/nologo','/define:N24_BOOTSTRAP','/reference:System.Xml.Linq.dll','/optimize+','/platform:x64','/codepage:65001','/utf8output','/warn:4',
    '/reference:System.Core.dll','/reference:System.Management.dll','/reference:System.Web.Extensions.dll','/reference:System.IO.Compression.dll','/reference:System.Windows.Forms.dll',
    "/reference:$fw\System.Xaml.dll","/reference:$fw\WPF\WindowsBase.dll","/reference:$fw\WPF\PresentationCore.dll","/reference:$fw\WPF\PresentationFramework.dll",
    "/resource:$mediaIndex,Stage19","/resource:$root\data\Stage18.tsv,Stage18","/resource:$root\data\Stage17.tsv,Stage17","/resource:$root\data\Stage16.tsv,Stage16","/resource:$root\data\Stage15.tsv,Stage15","/resource:$root\data\Stage14.tsv,Stage14","/resource:$root\data\Stage13.tsv,Stage13","/resource:$root\data\Stage12.tsv,Stage12","/resource:$root\data\Stage11.tsv,Stage11","/resource:$root\data\FullHashes.tsv,Hashes","/resource:$root\data\ApplePublicModulus.txt,PublicKey","/resource:$root\resources\Bench.xaml,BenchPage",
    "/resource:$root\resources\Sata.xaml,SataPage","/resource:$root\data\selector.efi,Selector","/resource:$root\data\Pinned.tsv,Pins","/resource:$root\resources\Launcher.xaml,LauncherPage","/win32icon:$root\resources\app.ico","/win32manifest:$root\resources\app.manifest")
& $compiler @options /target:winexe "/out:$Out\Navi24-Launcher.exe" /main:TwinBoot.Launcher @files
if($LASTEXITCODE){throw 'Launcher build failed'}
if($Test){
    & $compiler @options /target:exe "/out:$Out\LauncherTests.exe" /main:TwinBoot.LauncherTests @files "$root\launcher\Tests.cs" "$root\launcher\LabChecks.cs" "$root\launcher\BoardCases.cs" "$root\launcher\StorageCases.cs"
    if($LASTEXITCODE){throw 'Tests build failed'}
}
$launcher=Get-Item -LiteralPath "$Out\Navi24-Launcher.exe"
Write-Output ($launcher.Name+' '+$launcher.Length+' '+(Get-FileHash -LiteralPath $launcher.FullName -Algorithm SHA256).Hash)
