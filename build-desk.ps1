param([string]$Zig='zig',[string]$Out=(Join-Path $PSScriptRoot '..\build\desk'))
$ErrorActionPreference='Stop'
New-Item -ItemType Directory -Force -Path $Out | Out-Null
& $Zig cc -target x86_64-macos.12.0 -std=c11 -D_DARWIN_C_SOURCE -Wall -Wextra -Werror -Os -fno-ident '-Wl,-dead_strip' "$PSScriptRoot\native\DeskAudio.c" -o "$Out\Audio"
if ($LASTEXITCODE){throw 'Core Audio routing tool failed'}
Copy-Item -LiteralPath "$Out\Audio" -Destination "$PSScriptRoot\mac\N24\Desk\Audio"
Get-FileHash -LiteralPath "$Out\Audio" | Select-Object -ExpandProperty Hash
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
