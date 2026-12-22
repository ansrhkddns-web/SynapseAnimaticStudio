# 화면 밖에서 켜서 검수한다(창이 보이지 않고 소리도 나지 않는다). 시험 자료는 .scratch 안에만 둔다. 로그인 화면은 시험하지 않는다.
param([string]$Open='',[int]$Port=9377,[string]$Exe="dist\SynapseAnimaticStudio.exe")
$dir=Split-Path (Split-Path $PSScriptRoot); $work=if($env:SAS_SCRATCH){$env:SAS_SCRATCH}else{"$dir\.scratch"}; $t="$work\win"; New-Item -ItemType Directory -Force $t | Out-Null
$env:SAS_HOME="$work\home_win"
$env:WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS="--remote-debugging-port=$Port --mute-audio"
$a=@('--hidden','--data',"`"$t`""); if($Open){$a+="`"$Open`""}
$pr=Start-Process "$dir\$Exe" -ArgumentList $a -PassThru; $pr.Id | Set-Content "$t\pid.txt"; $pr.Id
