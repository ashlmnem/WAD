# Reports, per asset class (scenes, prefabs, all Assets), which WAD scripts are
# referenced where. A script referenced by a prefab is fine even if the scene
# doesn't reference it directly.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot\..

# 1) GUID -> label for WAD scripts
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

function Get-ReferencedGuids($path) {
    $content = Get-Content $path -Raw
    $set = @{}
    foreach ($m in [regex]::Matches($content, 'guid:\s*([a-f0-9]{32})')) { $set[$m.Groups[1].Value] = $true }
    return $set
}

# 2) Collect per bucket
$sceneRefs = @{}; $prefabRefs = @{}; $otherRefs = @{}
Get-ChildItem Assets\Scenes\*.unity | ForEach-Object {
    (Get-ReferencedGuids $_.FullName).Keys | ForEach-Object { $sceneRefs[$_] = $true }
}
Get-ChildItem Assets\Prefabs\* -Recurse -Filter *.prefab | ForEach-Object {
    (Get-ReferencedGuids $_.FullName).Keys | ForEach-Object { $prefabRefs[$_] = $true }
}
Get-ChildItem Assets -Recurse -Include *.asset,*.unity,*.prefab | Where-Object {
    $_.FullName -notlike '*\Scenes\*' -and $_.FullName -notlike '*\Prefabs\*'
} | ForEach-Object {
    (Get-ReferencedGuids $_.FullName).Keys | ForEach-Object { $otherRefs[$_] = $true }
}

Write-Output ("=== WAD scripts NOT referenced ANYWHERE (scene, prefab or other assets) ===")
foreach ($g in ($guidMap.Keys | Sort-Object)) {
    if (-not $sceneRefs.ContainsKey($g) -and -not $prefabRefs.ContainsKey($g) -and -not $otherRefs.ContainsKey($g)) {
        Write-Output ("  " + $guidMap[$g])
    }
}
Write-Output ""
Write-Output "=== Referenced only by prefabs (attached via prefab, OK) ==="
foreach ($g in ($guidMap.Keys | Sort-Object)) {
    if (-not $sceneRefs.ContainsKey($g) -and $prefabRefs.ContainsKey($g)) {
        Write-Output ("  " + $guidMap[$g])
    }
}
