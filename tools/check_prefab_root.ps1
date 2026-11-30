$p = Get-Content 'Assets/Prefabs/Weapons/WAD_AKM (1).prefab' -Raw
$lines = $p -split "`n"
# Find all Transform docs and their m_Father / m_LocalPosition
$inTransform = $false
$docName = ''
$pendingName = ''
for ($i = 0; $i -lt $lines.Count; $i++) {
  $l = $lines[$i]
  if ($l -match '^--- ') {
    if ($inTransform -and $father -eq '') {
      Write-Output "ROOT: Name=[$pendingName] Pos=[$pos] Rot=[$rot]"
    }
    $inTransform = $false; $father = 'x'; $pos=''; $rot=''
    continue
  }
  if ($l -match '^Transform:') { $inTransform = $true; continue }
  if ($inTransform -and $l -match 'm_Father: \{fileID: (\d+)\}') { $father = $Matches[1] }
  if ($inTransform -and $l -match 'm_GameObject: \{fileID: (\d+)\}') { $goId = $Matches[1] }
  if ($inTransform -and $l -match 'm_LocalPosition: (.*)') { $pos = $Matches[1] }
  if ($inTransform -and $l -match 'm_LocalRotation: (.*)') { $rot = $Matches[1] }
  if ($l -match '^GameObject:') { $inGo = $true }
  if ($inGo -and $l -match 'm_Name: (.*)') { $pendingName = $Matches[1]; $inGo = $false }
}
if ($inTransform -and $father -eq '') {
  Write-Output "ROOT: Name=[$pendingName] Pos=[$pos] Rot=[$rot]"
}
