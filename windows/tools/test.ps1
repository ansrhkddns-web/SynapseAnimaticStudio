# Starts the program off-screen: no window is seen, no sound, no real menus. Work it with drive.mjs. Test data stays in .scratch (or SAS_SCRATCH).
param([string]$Open='',[string]$Exe='dist\SynapseAnimaticStudio.exe',[switch]$Software)
$dir=Split-Path (Split-Path $PSScriptRoot); $work=if($env:SAS_SCRATCH){$env:SAS_SCRATCH}else{"$dir\.scratch"}; $t="$work\win"; New-Item -ItemType Directory -Force $t | Out-Null
$env:SAS_TEST='1'; $env:SAS_HOME="$work\home_win"; if($Software){$env:SAS_SOFTWARE='1'}
$a=@('--data',"`"$t`""); if($Open){$a+="`"$Open`""}
$pr=Start-Process "$dir\$Exe" -ArgumentList $a -PassThru; $pr.Id | Set-Content "$t\pid.txt"; $pr.Id
