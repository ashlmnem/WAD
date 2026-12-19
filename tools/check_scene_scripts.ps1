# Build a GUID -> script class map for Assets/Scripts/WAD, then report which
# scripts are referenced (m_Script:) in the given scene file(s), and which are not.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot\..

# 1) GUID -> (file path, class name)
$guidMap = @{}
Get-ChildItem -Path Assets\Scripts -Recurse -Filter *.cs.meta | ForEach-Object {
    $meta = Get-Content $_.FullName -Raw
    if ($meta -match 'guid: ([a-f0-9]{32})') {
        $guid = $Matches[1]
        $csFile = Get-Content ($_.FullName -replace '\.meta$', '') -Raw
        $cls = 'UNKNOWN'
        if ($csFile -match '(?:class|enum|struct)\s+(\w+)') { $cls = $Matches[1] }
        $rel = ($_.FullName -replace '.*Assets\\Scripts\\', '') -replace '\.cs\.meta$', '.cs'
        $guidMap[$guid] = "$rel :: $cls"
    }
}
Write-Output ("Total WAD scripts: {0}" -f $guidMap.Count)

# 2) For each scene: which of our WAD scripts are referenced (m_Script: {fileID: 11500000, guid: ...)
$scenes = @()
if ($args.Count -gt 0) { $scenes = @($args) }
else { $scenes = @(Get-ChildItem Assets\Scenes\*.unity | ForEach-Object { $_.FullName }) }

foreach ($scene in $scenes) {
    $content = Get-Content $scene -Raw
    $referenced = @{}
    foreach ($m in [regex]::Matches($content, 'm_Script:\s*\{fileID:\s*\d+,\s*guid:\s*([a-f0-9]{32})')) {
        $referenced[$m.Groups[1].Value] = $true
    }
    $used = $guidMap.Keys | Where-Object { $referenced.ContainsKey($_) }
    $unused = $guidMap.Keys | Where-Object { -not $referenced.ContainsKey($_) }
    Write-Output ""
    Write-Output ("=== SCENE: {0} ===" -f (Split-Path $scene -Leaf))
    Write-Output ("USED in scene ({0}):" -f $used.Count)
    $used | Sort-Object | ForEach-Object { Write-Output ("  " + $guidMap[$_]) }
    Write-Output ("NOT REFERENCED in scene ({0}):" -f $unused.Count)
    $unused | Sort-Object | ForEach-Object { Write-Output ("  " + $guidMap[$_]) }
}
