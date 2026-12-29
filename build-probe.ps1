param([string]$Zig='zig',[string]$Out=(Join-Path $PSScriptRoot '..\build\native'))
$ErrorActionPreference='Stop'
New-Item -ItemType Directory -Force -Path $Out,(Join-Path $PSScriptRoot 'mac\N24') | Out-Null
& $Zig cc -target x86_64-macos.12.0 -std=c11 -D_DARWIN_C_SOURCE -Wall -Wextra -Werror -Os -fno-ident '-Wl,-dead_strip' "$PSScriptRoot\native\Probe.c" -o "$Out\N24Probe"
if ($LASTEXITCODE){throw 'macOS x86_64 probe build failed'}
Copy-Item -LiteralPath "$Out\N24Probe" -Destination "$PSScriptRoot\mac\N24\N24Probe"
Get-FileHash -LiteralPath "$Out\N24Probe"
$win=Join-Path $PSScriptRoot 'mac\N24\Windows.app\Contents\MacOS'
New-Item -ItemType Directory -Force -Path $win | Out-Null
& $Zig cc -target x86_64-macos.12.0 -std=c11 -D_DARWIN_C_SOURCE -Wall -Wextra -Werror -Os -fno-ident '-Wl,-dead_strip' "$PSScriptRoot\native\ToWindows.c" -o "$Out\ToWindows"
if ($LASTEXITCODE){throw 'Windows app build failed'}
Copy-Item -LiteralPath "$Out\ToWindows" -Destination "$win\ToWindows"
Get-FileHash -LiteralPath "$Out\ToWindows"
