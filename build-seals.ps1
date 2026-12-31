param([switch]$Verify)
$ErrorActionPreference='Stop'
$mac=Join-Path $PSScriptRoot mac
$utf8=[Text.UTF8Encoding]::new($false)
$raw=[IO.File]::ReadAllText("$PSScriptRoot\native\MediaEntry.in").Replace([string][char]13,'').TrimEnd()+[char]10
$intro=@('START.command','N24/guard.sh','N24/sata.sh','N24/assemble.sh')
$desktop=@('Desktop.command','Verify.command','Independent.command','N24/guard.sh','N24/profile.sh',
    'N24/N24Input.app/Contents/Info.plist','N24/N24Input.app/Contents/MacOS/InputDesk',
    'N24/N24Air.app/Contents/Info.plist','N24/N24Air.app/Contents/MacOS/AirDesk',
    'N24/Windows.app/Contents/Info.plist','N24/Windows.app/Contents/MacOS/ToWindows',
    'N24/Checklist.txt','N24/N24Probe','N24/Summary.awk','N24/Devices.awk','N24/devices.sh','N24/Player.command',
    'N24/Desk/Install.command','N24/Desk/Panel.command','N24/Desk/Audio','N24/Desk/Observe.awk','N24/Desk/Report.awk')
foreach($part in @('GO','POST')){
    if($part -eq 'GO'){
        $paths=$intro
        $run='exec /bin/bash ./START.command "$@"'
    }else{
        $paths=$desktop
        $run='[ "$#" = 0 ] || exit 1' + [char]10 + 'exec /bin/bash ./Desktop.command'
    }
    $lines=@(foreach($file in $paths){
        $p=Join-Path $mac $file
        if((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Refusing a media link'}
        (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLowerInvariant()+'  '+$file
    })
    $data=$raw.Replace('__N24_FILES__',[string]::Join([string][char]10,[string[]]$lines)).Replace('__N24_COMMAND__',$run)
    $dest=Join-Path $mac $part
    if((Test-Path -LiteralPath $dest) -and ((Get-Item -LiteralPath $dest -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unexpected destination'}
    if($Verify){
        if([IO.File]::ReadAllText($dest) -cne $data){throw "Changed Mac helper. Regenerate $part with build-seals.ps1 before building."}
    }else{[IO.File]::WriteAllText($dest,$data,$utf8)}
    Write-Verbose "$part $($paths.Count) checked files"
}
