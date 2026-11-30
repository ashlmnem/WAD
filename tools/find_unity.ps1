Get-ChildItem 'C:\Program Files\Unity\Hub\Editor' -Directory -ErrorAction SilentlyContinue | ForEach-Object { $_.FullName }
Get-ChildItem 'C:\Program Files' -Directory -Filter 'Unity*' -ErrorAction SilentlyContinue | ForEach-Object { $_.FullName }
$hub = 'C:\Program Files\Unity\Hub\Editor\data\com.unity.editor'
if (Test-Path $hub) { Get-ChildItem $hub -Directory | ForEach-Object { $_.FullName } }
Get-Content 'projectVersion.txt' -ErrorAction SilentlyContinue
Get-Command unity -ErrorAction SilentlyContinue | ForEach-Object { $_.Source }
Get-ChildItem "$env:USERPROFILE\.unity" -Directory -ErrorAction SilentlyContinue | Select-Object -First 5 | ForEach-Object { $_.FullName }
