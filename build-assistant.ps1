param([string]$Zig='zig',[string]$Out=(Join-Path $PSScriptRoot '..\build\native'))
$ErrorActionPreference='Stop'
New-Item -ItemType Directory -Path $Out -Force | Out-Null
& $Zig build-exe "$PSScriptRoot\native\Assistant.zig" -target x86_64-windows -O ReleaseSafe -fstrip "-femit-bin=$Out\Assistant.exe"
if ($LASTEXITCODE){throw 'Assistant build failed'}
Copy-Item -LiteralPath "$Out\Assistant.exe" -Destination "$PSScriptRoot\data\Assistant.exe"
Get-FileHash -LiteralPath "$Out\Assistant.exe"
