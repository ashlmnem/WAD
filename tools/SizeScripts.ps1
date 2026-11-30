Get-ChildItem 'Assets/Scripts' -Recurse -Filter *.cs |
  Sort-Object Length -Descending |
  Select-Object -First 40 |
  ForEach-Object {
    '{0,6:N0}  {1}' -f $_.Length, $_.FullName.Replace('Assets/Scripts/WAD/', '')
  }
Write-Host ('TOTAL FILES: ' + (Get-ChildItem 'Assets/Scripts' -Recurse -Filter *.cs).Count)
