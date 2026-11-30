$log = Get-Content 'tools/pose_dump.log'
$lines = $log | Select-String 'error CS'
$lines | ForEach-Object { $_.Line }
if (-not $lines) { 'no error CS; tail:'; $log | Select-Object -Last 15 | ForEach-Object { $_ } }
