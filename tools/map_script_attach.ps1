# Maps every WAD script to the assets (prefabs/scenes/assets) that reference it,
# so we know which scripts are attached somewhere vs. referenced only from C# code.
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
        $guidMap[$guid] = "$cls  [$rel]"
    }
}

# 2) For every asset that could reference scripts: collect referenced guids -> where
$targets = @()
$targets += Get-ChildItem Assets -Recurse -Include *.prefab,*.unity,*.asset
$usage = @{}
foreach ($t in $targets) {
    $content = Get-Content $t.FullName -Raw
    foreach ($m in [regex]::Matches($content, 'guid:\s*([a-f0-9]{32})')) {
        $g = $m.Groups[1].Value
        if ($guidMap.ContainsKey($g)) {
            if (-not $usage.ContainsKey($g)) { $usage[$g] = New-Object System.Collections.Generic.List[string] }
            $usage[$g].Add(($t.FullName -replace '.*\\Assets\\',''))
        }
    }
}

Write-Output "=== WAD SCRIPTS NOT REFERENCED BY ANY PREFAB/SCENE/ASSET ==="
Write-Output "(these are only reachable via AddComponent/serialization elsewhere, or genuinely unattached)"
foreach ($g in ($guidMap.Keys | Sort-Object)) {
    if (-not $usage.ContainsKey($g)) {
        Write-Output ("  " + $guidMap[$g])
    }
}
Write-Output ""
Write-Output "=== WAD SCRIPTS AND WHERE THEY ARE ATTACHED ==="
foreach ($g in ($usage.Keys | Sort-Object { $guidMap[$_] })) {
    Write-Output ("  " + $guidMap[$g])
    foreach ($loc in $usage[$g]) { Write-Output ("        -> " + $loc) }
}
