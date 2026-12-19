# tools/log_grep.ps1 <pattern> [logfile] [count]
$ErrorActionPreference = 'Stop'
$pattern = $args[0]
$file = if ($args.Count -gt 1) { $args[1] } else { 'tools\scene_validation.log' }
$count = if ($args.Count -gt 2) { [int]$args[2] } else { 40 }
Set-Location $PSScriptRoot\..
Select-String -Path $file -Pattern $pattern | Select-Object -First $count | ForEach-Object {
    Write-Output ("{0,6}: {1}" -f $_.LineNumber, $_.Line.Trim())
}
