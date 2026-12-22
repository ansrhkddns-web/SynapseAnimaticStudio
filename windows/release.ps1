# 배포용 zip 만들기: release\SynapseAnimaticStudio-<버전>-win-x64.zip
# 개인 시작 목록(기본_프로젝트.json)은 넣지 않는다. node.exe는 지금 PC에 설치된 것을 함께 넣는다.
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot; $v=(Get-Content "$root\plugin\.claude-plugin\plugin.json" -Raw -Encoding UTF8 | ConvertFrom-Json).version
$rel="$root\release"; $out="$rel\SynapseAnimaticStudio"; if(Test-Path $rel){Remove-Item $rel -Recurse -Force}
& "$PSScriptRoot\engine\build.cmd" ..\..\release\SynapseAnimaticStudio; if($LASTEXITCODE){throw 'engine build failed'}
dotnet build "$PSScriptRoot\app\SynapseAnimaticStudio.csproj" -c Release -nologo -v q "-p:OutputPath=../../release/SynapseAnimaticStudio/" "-p:Version=$v"
if($LASTEXITCODE){throw 'build failed'}
Get-ChildItem $out -File -Filter '*.json' | Remove-Item
$node=(Get-Command node).Source; Copy-Item $node "$out\node.exe"
$lic=Join-Path (Split-Path $node) 'LICENSE'; if(Test-Path $lic){Copy-Item $lic "$out\node-LICENSE.txt"} else {Invoke-WebRequest "https://raw.githubusercontent.com/nodejs/node/$(node -v)/LICENSE" -OutFile "$out\node-LICENSE.txt" -UseBasicParsing}
Copy-Item "$root\README.md","$root\README.ko.md","$root\THIRD_PARTY.md" $out
$zip="$rel\SynapseAnimaticStudio-$v-win-x64.zip"; Compress-Archive $out $zip; "{0}  {1:N1} MB" -f $zip,((Get-Item $zip).Length/1MB)
