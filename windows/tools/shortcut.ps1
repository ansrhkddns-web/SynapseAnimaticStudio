# 바탕화면과 시작 메뉴에 바로가기를 만든다
$exe = Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'dist\SynapseAnimaticStudio.exe'
$ws = New-Object -ComObject WScript.Shell
foreach ($dir in [Environment]::GetFolderPath('Desktop'), [Environment]::GetFolderPath('Programs')) {
  $f = Join-Path $dir '시냅스 애니메틱 스튜디오.lnk'
  $l = $ws.CreateShortcut($f); $l.TargetPath = $exe; $l.WorkingDirectory = Split-Path $exe; $l.Description = '애니메틱을 불러와 함께 편집'; $l.Save()
  "$(Test-Path -LiteralPath $f) $f"
}
