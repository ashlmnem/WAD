$log = 'tools/unity_verify2.log'
if (-not (Test-Path $log)) { 'NO LOG'; exit }
$lines = Get-Content $log
"Total lines: $($lines.Count)"
$err = $lines | Select-String 'error CS|CompilerError|Exception|FAILURE|Failed to'
"---- error-ish lines ----"
$err | ForEach-Object { $_.Line }
$ok = $lines | Select-String 'Exiting batchmode|Successfully|reimport|Refresh'
"---- progress lines (last 5) ----"
$ok | Select-Object -Last 5 | ForEach-Object { $_.Line }
