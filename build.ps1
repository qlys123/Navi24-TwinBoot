param([string]$Out = (Join-Path $PSScriptRoot '..\build'), [switch]$TestOnly, [switch]$Dev,[switch]$PublicBuild,[string]$IndexSha="")
$ErrorActionPreference='Stop'
$root=$PSScriptRoot
& "$root\build-seals.ps1" -Verify
if(-not (Test-Path -LiteralPath "$root\data\AMD.plist")){$PublicBuild=$true}
$Out=[IO.Path]::GetFullPath($Out)
if(-not [Environment]::Is64BitOperatingSystem){ throw 'Windows x64 required' }
$compiler=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$framework=Split-Path -Parent $compiler
$refs=@('System.Core','System.Management','System.Xml','System.Xml.Linq','System.Drawing','System.Windows.Forms','System.Web.Extensions','System.IO.Compression','System.IO.Compression.FileSystem','System.Net.Http') | ForEach-Object { "/reference:$_.dll" }
$refs+=@("WindowsBase","PresentationCore","PresentationFramework") | ForEach-Object { "/reference:$framework\WPF\$_.dll" }
$refs+="/reference:$framework\System.Xaml.dll"
$common=@('/nologo','/optimize+','/platform:x64','/codepage:65001','/utf8output','/warn:4')+$refs
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$gen=Join-Path $Out 'obj'
New-Item -ItemType Directory -Force -Path $gen | Out-Null
if(Test-Path -LiteralPath "$root\resources\app.manifest"){$common+="/win32manifest:$root\resources\app.manifest"}
$base=@("$root\src\Common.cs","$root\src\Hardware.cs","$root\src\InputPorts.cs")
if(Test-Path -LiteralPath "$root\src\Switcher.cs"){
  $switchArgs=$common+@('/target:winexe',"/out:$Out\$([char]0x8FDB)$([char]0x5165)macos.exe",'/main:TwinBoot.Switcher')+$base+@("$root\src\BootRead.cs","$root\src\Switcher.cs","$root\src\SataPlan.cs","$root\src\SataBind.cs","$root\src\SataReview.cs","$root\src\ProfileXml.cs","$root\src\DriverRules.cs")
  if(Test-Path -LiteralPath "$root\resources\app.ico"){$switchArgs+="/win32icon:$root\resources\app.ico"}
  & $compiler @switchArgs
  if($LASTEXITCODE){throw 'Switcher build failed'}
}
if(Test-Path -LiteralPath "$root\src\Collector.cs"){
  $common+="/resource:$root\resources\Collector.xaml,CollectorPage"
  $collectorArgs=$common+@('/target:winexe',"/out:$Out\Collect.exe",'/main:TwinBoot.Collector')+$base+@("$root\src\Collector.cs")
  if(Test-Path -LiteralPath "$root\resources\app.ico"){$collectorArgs+="/win32icon:$root\resources\app.ico"}
  & $compiler @collectorArgs
  if($LASTEXITCODE){throw 'Collector build failed'}
}
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive=Join-Path $gen 'Bundle.zip'
$file=[IO.File]::Open($archive,[IO.FileMode]::Create)
$zip=New-Object System.IO.Compression.ZipArchive($file,[IO.Compression.ZipArchiveMode]::Update)
try{
  foreach($sub in @('data','mac','notices','docs')){
    $dir=Join-Path $root $sub
    if(-not (Test-Path -LiteralPath $dir)){continue}
    foreach($f in (Get-ChildItem -LiteralPath $dir -Recurse -File | Sort-Object FullName)){
      $rel=$f.FullName.Substring($dir.Length+1).Replace('\','/')
      if($PublicBuild -and $sub -eq 'data' -and $rel -notin @('selector.efi','Pinned.tsv','Assistant.exe','N24Air.template','N24Air.plist','N24BT.plist','N24BT.template','N24Radeon.template','N24Radeon.plist','N24Ether.template','N24Ether.plist','N24ALC.driver','N24ALC.plist','N24Zen.driver','N24Zen.plist')){continue}
      if($PublicBuild -and $sub -eq 'notices' -and $rel -in @('AMD_Vanilla.md','Dortania-README.md')){continue}
      if($sub -ne 'data'){$rel="$sub/$rel"}
      if($rel -eq 'FullHashes.tsv' -or $rel -eq 'ApplePublicModulus.txt'){continue}
      $entry=[IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$f.FullName,$rel,[IO.Compression.CompressionLevel]::Optimal)
      $entry.LastWriteTime=[DateTimeOffset]::Parse('2026-12-29T00:00:00+00:00')
    }
  }
  $entry=[IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,"$root\dependencies.json",'dependencies.json')
  $entry.LastWriteTime=[DateTimeOffset]::Parse('2026-12-29T00:00:00+00:00')
}finally{$zip.Dispose();$file.Dispose()}
if($IndexSha -ne '' -and ($PublicBuild -or $IndexSha -cnotmatch '^[0-9a-f]{64}$')){throw 'Bad local index hash'}
$hash=(Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
$collectHash=(Get-FileHash -LiteralPath "$Out\Collect.exe" -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText("$gen\Version.cs",'namespace TwinBoot { static class BuildInfo { public const string Collector="'+$collectHash+'"; public const string Sha="'+$hash+'"; public const string Media="'+$IndexSha+'"; }}')
$common+=@("/resource:$archive,Components","/resource:$root\data\ApplePublicModulus.txt,PublicKey","/resource:$root\data\FullHashes.tsv,Hashes")
if (Test-Path -LiteralPath "$root\resources\app.ico"){$common+="/win32icon:$root\resources\app.ico"}

if (Test-Path -LiteralPath "$root\resources\Main.xaml"){$common+="/resource:$root\resources\Main.xaml,MainPage"}
$files=@(Get-ChildItem -LiteralPath "$root\src" -File -Filter '*.cs' | Where-Object { $_.Name -ne 'SataStorage.cs' } | Sort-Object Name | ForEach-Object { $_.FullName })+@("$gen\Version.cs")
if(-not $TestOnly) {
  $mainArgs=$common+@('/target:winexe',"/out:$Out\TwinBoot.exe",'/main:TwinBoot.Program')+$files
  & $compiler @mainArgs
  if($LASTEXITCODE){throw 'Main build failed'}
}
if($TestOnly -or $Dev) {
  $testArgs=$common+@('/define:N24_TESTS','/target:exe',"/out:$Out\Tests.exe",'/main:TwinBoot.Tests')+$files+@(Get-ChildItem -LiteralPath "$root\tests" -File -Filter '*.cs' | Sort-Object Name | ForEach-Object { $_.FullName })
  & $compiler @testArgs
  if($LASTEXITCODE){throw 'Test build failed'}
}
Get-ChildItem -LiteralPath $Out -File -Filter '*.exe' | ForEach-Object {Write-Output ($_.Name+'  '+$_.Length+'  '+(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash)}
