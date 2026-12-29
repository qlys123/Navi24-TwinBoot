param([string]$Zig='zig',[string]$Out=(Join-Path $PSScriptRoot '..\build\native'))
$ErrorActionPreference='Stop'
New-Item -ItemType Directory -Path $Out -Force | Out-Null
& $Zig cc -target x86_64-windows-gnu -nostdlib -fno-asynchronous-unwind-tables -Os -ffreestanding -fshort-wchar -mno-red-zone -fno-stack-protector -fno-builtin -Wall -Werror -c "$PSScriptRoot\native\selector.c" -o "$Out\menu.obj"
if ($LASTEXITCODE){throw 'UEFI compile failed'}
& $Zig lld-link /subsystem:efi_application /entry:efi_main /nodefaultlib /machine:x64 /dynamicbase /fixed:no /timestamp:0 "/out:$Out\selector.efi" "$Out\menu.obj"
if ($LASTEXITCODE){throw 'UEFI link failed'}
Copy-Item -LiteralPath "$Out\selector.efi" -Destination "$PSScriptRoot\data\selector.efi"
Get-FileHash -LiteralPath "$Out\selector.efi"
