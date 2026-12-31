param([string]$Zig='zig',[string]$Out=(Join-Path $PSScriptRoot '..\build\desk'))
$ErrorActionPreference='Stop'
New-Item -ItemType Directory -Force -Path $Out | Out-Null
& $Zig cc -target x86_64-macos.12.0 -std=c11 -D_DARWIN_C_SOURCE -Wall -Wextra -Werror -Os -fno-ident '-Wl,-dead_strip' "$PSScriptRoot\native\DeskAudio.c" -o "$Out\Audio"
if ($LASTEXITCODE){throw 'Core Audio routing tool failed'}
Copy-Item -LiteralPath "$Out\Audio" -Destination "$PSScriptRoot\mac\N24\Desk\Audio"
Get-FileHash -LiteralPath "$Out\Audio" | Select-Object -ExpandProperty Hash
& $Zig cc -target x86_64-macos.12.0 -std=c11 -D_DARWIN_C_SOURCE -Wall -Wextra -Werror -Os -fno-ident '-Wl,-dead_strip' "$PSScriptRoot\input\InputDesk.c" -o "$Out\InputDesk"
if($LASTEXITCODE){throw 'N24Input build failed'}
$dest=Join-Path $PSScriptRoot 'mac\N24\N24Input.app\Contents'
$exeHash=(Get-FileHash -LiteralPath "$Out\InputDesk").Hash.ToLowerInvariant()
$infoHash=(Get-FileHash -LiteralPath "$dest\Info.plist").Hash.ToLowerInvariant()
foreach($check in @("mac\Desktop.command","mac\N24\Desk\Panel.command")){
    $script=[IO.File]::ReadAllText((Join-Path $PSScriptRoot $check))
    if(!$script.Contains("$exeHash  MacOS/InputDesk") -or !$script.Contains("$infoHash  Info.plist")){throw "Check N24Input build and refresh exact hashes in $check"}
}
Copy-Item -LiteralPath "$Out\InputDesk" -Destination "$dest\MacOS\InputDesk"
Write-Output "N24Input $exeHash"
& $Zig cc -target x86_64-macos.12.0 -std=c11 -D_DARWIN_C_SOURCE -Wall -Wextra -Werror -Os -fno-ident '-Wl,-dead_strip' "$PSScriptRoot\wireless\app\AirDesk.c" -o "$Out\AirDesk"
if($LASTEXITCODE){throw 'N24Air build failed'}
$dest=Join-Path $PSScriptRoot 'mac\N24\N24Air.app\Contents'
$exeHash=(Get-FileHash -LiteralPath "$Out\AirDesk").Hash.ToLowerInvariant()
$infoHash=(Get-FileHash -LiteralPath "$dest\Info.plist").Hash.ToLowerInvariant()
foreach($check in @("mac\Desktop.command","mac\N24\Desk\Panel.command")){
    $script=[IO.File]::ReadAllText((Join-Path $PSScriptRoot $check))
    if(!$script.Contains("$exeHash  MacOS/AirDesk") -or !$script.Contains("$infoHash  Info.plist")){throw "Check N24Air build and refresh exact hashes in $check"}
}
Copy-Item -LiteralPath "$Out\AirDesk" -Destination "$dest\MacOS\AirDesk"
Write-Output "N24Air $exeHash"
$desk=Join-Path $PSScriptRoot 'mac\N24\Desk'
$parts=@('Panel.command','Audio','Observe.awk','Report.awk')
$shared=@('N24Probe','Player.command')
$lines=@(foreach($file in ($parts+$shared)){
    $p=if($shared -contains $file){Join-Path (Split-Path -Parent $desk) $file}else{Join-Path $desk $file}
    if((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Unexpected link'}
    (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLowerInvariant()+'  '+$file
})
$raw=[IO.File]::ReadAllText("$PSScriptRoot\native\DeskInstall.in").Replace([string][char]13,'')
if([regex]::Matches($raw,'__NAVI24_DESK__').Count -ne 2){throw 'Desk template is incomplete'}
$content=$raw.Replace('__NAVI24_DESK__',[string]::Join([string][char]10,[string[]]$lines))
[IO.File]::WriteAllText("$desk\Install.command",$content,[Text.UTF8Encoding]::new($false))
Get-FileHash -LiteralPath "$desk\Install.command" | Select-Object -ExpandProperty Hash
